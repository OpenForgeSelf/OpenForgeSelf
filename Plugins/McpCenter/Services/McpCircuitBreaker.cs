namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>
/// 外部 MCP 调用熔断配置（v2.10.0，面板 #104）：连续失败阈值 + 冷却秒数。
/// 挂在 McpGatewayConfig.Breaker（config.json 可覆盖，缺省内置默认）。
/// </summary>
public sealed class McpBreakerOptions
{
    /// <summary>默认连续失败阈值：5 次（业界惯例小值起步，防止误调用连打拖垮外部服务器）。</summary>
    public const int DefaultFailureThreshold = 5;

    /// <summary>默认冷却时长：30 秒（冷却结束放行一次探测，成功即恢复）。</summary>
    public const int DefaultCooldownSeconds = 30;

    public const int MinFailureThreshold = 1;
    public const int MinCooldownSeconds = 1;

    /// <summary>连续失败多少次后打开熔断（1~∞）。</summary>
    public int FailureThreshold { get; set; } = DefaultFailureThreshold;

    /// <summary>熔断打开后的冷却秒数（冷却结束后进入半开，放行一次探测调用）。</summary>
    public int CooldownSeconds { get; set; } = DefaultCooldownSeconds;

    /// <summary>归一化：null → 默认；越界值回落默认（与 ExecutionTimeoutMs 的 Load 容错风格一致，不抛）。</summary>
    public static McpBreakerOptions Normalize(McpBreakerOptions? options)
    {
        if (options == null) return new McpBreakerOptions();
        var normalized = new McpBreakerOptions
        {
            FailureThreshold = Math.Max(MinFailureThreshold, options.FailureThreshold),
            CooldownSeconds = Math.Max(MinCooldownSeconds, options.CooldownSeconds)
        };
        if (options.FailureThreshold < MinFailureThreshold || options.CooldownSeconds < MinCooldownSeconds)
        {
            NewLife.Log.XTrace.Log.Warn(
                "[McpCenter] 熔断配置越界（failureThreshold={0}, cooldownSeconds={1}，合法下限 {2}/{3}），越界项回落默认 {4}/{5}",
                options.FailureThreshold, options.CooldownSeconds,
                MinFailureThreshold, MinCooldownSeconds, DefaultFailureThreshold, DefaultCooldownSeconds);
        }
        return normalized;
    }
}

/// <summary>熔断器状态（经典三态：闭合/打开/半开）。</summary>
public enum McpBreakerState
{
    /// <summary>闭合：正常放行，连续失败计数中。</summary>
    Closed,

    /// <summary>打开：fast-fail，冷却倒计时中。</summary>
    Open,

    /// <summary>半开：冷却结束，放行一次探测调用（成功闭合 / 失败重开）。</summary>
    HalfOpen
}

/// <summary>熔断器状态快照（/health 与状态 DTO 的观测载荷，面板 #104 AC4）。</summary>
public sealed record McpBreakerSnapshot(
    string ServerId,
    McpBreakerState State,
    int ConsecutiveFailures,
    int FailureThreshold,
    int CooldownSeconds,
    int CooldownRemainingSeconds,
    string LastError,
    DateTimeOffset? LastFailureAt,
    DateTimeOffset? OpenedAt);

/// <summary>
/// 外部 MCP 服务器调用熔断器（v2.10.0，面板 #104）：每服务器一个实例，McpClientManager 持有。
/// 经典 Circuit Breaker 模式（Nygard《Release It!》/ Azure 架构模式 Circuit Breaker）：
/// 连续失败达阈值 → 打开（fast-fail 保护外部服务器 + 给调用方明确恢复信息）→ 冷却结束 → 半开放行一次探测
/// → 成功闭合 / 失败重开。计数口径：仅传输/协议层异常（连接断开、超时、JSON-RPC 错误）；
/// 工具业务失败（isError 结果）不计入——业务重试属调用方策略，业务失败熔断会误伤正常重试。
/// 线程安全：所有状态迁移在单锁内完成；时间由调用方注入（now 参数），测试可控。
/// </summary>
public sealed class McpCircuitBreaker
{
    private readonly object _lock = new();
    private readonly string _serverId;
    private readonly McpBreakerOptions _options;

    private McpBreakerState _state = McpBreakerState.Closed;
    private int _consecutiveFailures;
    private string _lastError = string.Empty;
    private DateTimeOffset? _lastFailureAt;
    private DateTimeOffset? _openedAt;
    private bool _halfOpenProbeInFlight;

    public McpCircuitBreaker(McpBreakerOptions options, string serverId)
    {
        _options = McpBreakerOptions.Normalize(options);
        _serverId = serverId;
    }

    /// <summary>当前配置（归一化后），供快照与校验。</summary>
    public McpBreakerOptions Options => _options;

    /// <summary>
    /// 尝试放行一次外部调用。允许时返回 true（半开态会占用探测名额）；
    /// 拒绝时返回 false 并给出 <paramref name="blocked"/> 快照（含剩余冷却等，供错误信封 details）。
    /// </summary>
    public bool TryAcquire(DateTimeOffset now, out McpBreakerSnapshot? blocked)
    {
        lock (_lock)
        {
            switch (_state)
            {
                case McpBreakerState.Closed:
                    blocked = null;
                    return true;

                case McpBreakerState.Open:
                    if (now < OpenUntil())
                    {
                        blocked = Snapshot(now);
                        return false;
                    }
                    // 冷却结束：转半开，放行唯一探测
                    _state = McpBreakerState.HalfOpen;
                    _halfOpenProbeInFlight = true;
                    blocked = null;
                    return true;

                case McpBreakerState.HalfOpen:
                default:
                    if (_halfOpenProbeInFlight)
                    {
                        blocked = Snapshot(now);
                        return false;
                    }
                    _halfOpenProbeInFlight = true;
                    blocked = null;
                    return true;
            }
        }
    }

    /// <summary>记录一次成功（含半开探测成功）：复位为闭合，清零计数与错误。</summary>
    public void RecordSuccess(DateTimeOffset now)
    {
        lock (_lock)
        {
            _state = McpBreakerState.Closed;
            _consecutiveFailures = 0;
            _lastError = string.Empty;
            _lastFailureAt = null;
            _openedAt = null;
            _halfOpenProbeInFlight = false;
        }
    }

    /// <summary>记录一次失败：计数 +1；半开态或达阈值即打开（重新计冷却）。调用方取消不计（见 Manager 口径）。</summary>
    public void RecordFailure(DateTimeOffset now, string error)
    {
        lock (_lock)
        {
            _consecutiveFailures++;
            _lastError = error ?? string.Empty;
            _lastFailureAt = now;
            _halfOpenProbeInFlight = false;

            if (_state == McpBreakerState.HalfOpen || _consecutiveFailures >= _options.FailureThreshold)
            {
                _state = McpBreakerState.Open;
                _openedAt = now;
            }
        }
    }

    /// <summary>人工复位（重连/断开即修复场景）：回闭合、清计数，不清配置。</summary>
    public void Reset()
    {
        lock (_lock)
        {
            _state = McpBreakerState.Closed;
            _consecutiveFailures = 0;
            _lastError = string.Empty;
            _lastFailureAt = null;
            _openedAt = null;
            _halfOpenProbeInFlight = false;
        }
    }

    /// <summary>当前状态快照（Open 时含剩余冷却秒数；Closed 时剩余为 0）。</summary>
    public McpBreakerSnapshot Snapshot(DateTimeOffset now)
    {
        lock (_lock)
        {
            return SnapshotNoLock(now);
        }
    }

    private McpBreakerSnapshot SnapshotNoLock(DateTimeOffset now)
    {
        var remaining = 0;
        if (_state == McpBreakerState.Open && _openedAt.HasValue)
        {
            remaining = (int)Math.Ceiling((OpenUntil() - now).TotalSeconds);
            if (remaining < 0) remaining = 0;
        }
        return new McpBreakerSnapshot(
            _serverId,
            _state,
            _consecutiveFailures,
            _options.FailureThreshold,
            _options.CooldownSeconds,
            remaining,
            _lastError,
            _lastFailureAt,
            _openedAt);
    }

    private DateTimeOffset OpenUntil() =>
        (_openedAt ?? DateTimeOffset.MinValue).AddSeconds(_options.CooldownSeconds);
}
