using System.Collections.Concurrent;
using ForgeSelf.Api.Plugins.McpCenter.Models;
using ForgeSelf.Api.Plugins.McpCenter.Services.McpClient;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>
/// 外部 MCP 客户端管理器（v2.1.0）：持有「服务器 id → 会话」字典，负责配置加载、建连、转发与启停。
/// 长连接自管生命周期（铁律 14）：插件 Apply 时 EnsureStarted 按 enabled 建连；StopAll 随 ctx.Effect 逆序释放。
/// 单例注册进插件子 provider（控制器解析）+ 供转发器经构造函数注入。
/// v2.10.0（面板 #104）：每服务器一个熔断器（<see cref="McpCircuitBreaker"/>），转发路径拦截 + 状态快照出口。
/// </summary>
public sealed class McpClientManager
{
    /// <summary>外部工具命名空间前缀（真源已上移契约层 <see cref="ForgeSelf.Abstractions.McpExternalToolNames"/>，本处保留别名供本插件引用）。</summary>
    public const string ExternalPrefix = ForgeSelf.Abstractions.McpExternalToolNames.Prefix;

    private readonly ExternalServersStore _store;
    private readonly McpGatewayConfig _gatewayConfig;
    private readonly ConcurrentDictionary<string, McpClientSession> _sessions = new();
    private readonly ConcurrentDictionary<string, string> _errors = new();
    private readonly ConcurrentDictionary<string, McpCircuitBreaker> _breakers = new();
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private volatile bool _started;

    /// <summary>
    /// v2.5.2：可选注入网关配置（与 Runtime 共享同一实例）——建连时读 ExecutionTimeoutMs 注入传输，
    /// 页面改超时后下次新建/重连自然生效（lazy）。不传则用内置默认（测试/直接构造场景）。
    /// </summary>
    public McpClientManager(ExternalServersStore store, McpGatewayConfig? config = null)
    {
        _store = store;
        _gatewayConfig = config ?? new McpGatewayConfig();
    }

    /// <summary>启动：加载配置并对 enabled 服务器后台建连（失败只记错误，不阻塞）。幂等。</summary>
    public void EnsureStarted()
    {
        if (_started) return;
        _started = true;
        var configs = _store.Load();
        foreach (var cfg in configs.Where(c => c.Enabled))
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await TryConnectAsync(cfg.Id, _cts.Token);
                    XTrace.Log.Info("[McpCenter] 外部 MCP 服务器已连接: {0}（{1} 个工具）", cfg.Name, _sessions.TryGetValue(cfg.Id, out var s) ? s.ToolCount : 0);
                }
                catch (Exception ex)
                {
                    _errors[cfg.Id] = ex.Message;
                    XTrace.Log.Warn("[McpCenter] 外部 MCP 服务器连接失败: {0} -> {1}", cfg.Id, ex.Message);
                }
            });
        }
    }

    /// <summary>按 id 建连（已连先断重连）。失败抛 McpClientException 并清理半开会话。</summary>
    public async Task<McpClientSession> TryConnectAsync(string id, CancellationToken ct = default)
    {
        await _connectLock.WaitAsync(ct);
        try
        {
            var cfg = _store.Load().FirstOrDefault(c => c.Id == id)
                ?? throw new McpClientException($"外部服务器 '{id}' 不存在", McpErrorCodes.ServerNotFound);

            if (_sessions.TryRemove(id, out var old))
            {
                try { await old.DisposeAsync(); } catch (Exception) { }
            }
            _errors.TryRemove(id, out _);

            var session = new McpClientSession(cfg, CreateTransport(cfg));
            try
            {
                await session.ConnectAsync(ct);
            }
            catch
            {
                await session.DisposeAsync();
                throw;
            }
            _sessions[id] = session;
            // v2.10.0（面板 #104）：重连成功即修复——熔断复位（人工干预是显式恢复信号）
            GetOrAddBreaker(id).Reset();
            return session;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public async Task DisconnectAsync(string id)
    {
        if (_sessions.TryRemove(id, out var s))
        {
            try { await s.DisposeAsync(); } catch (Exception) { }
        }
        _errors.TryRemove(id, out _);
        _breakers.TryRemove(id, out _);
    }

    /// <summary>
    /// 转发外部工具调用（universal_tool 的 mcp. 前缀路由目标）。
    /// v2.10.0（面板 #104）：熔断器按服务器维度拦截——打开态 fast-fail（code=CIRCUIT_OPEN，
    /// 消息含连续失败计数/阈值与剩余冷却秒）；传输/协议层异常计连续失败，业务 isError 结果不计
    /// （计数口径见 <see cref="McpCircuitBreaker"/>）。调用方取消（OperationCanceledException）不计失败。
    /// </summary>
    public async Task<string> CallExternalAsync(string serverId, string toolName, string argumentsJson, CancellationToken ct)
    {
        // v2.10.0（面板 #104）：只有已配置服务器参与熔断（防任意 id 污染 /health 快照）
        var configured = _store.Load().Any(c => string.Equals(c.Id, serverId, StringComparison.OrdinalIgnoreCase));
        McpCircuitBreaker? breaker = null;

        if (configured)
        {
            breaker = GetOrAddBreaker(serverId);
            if (!breaker.TryAcquire(DateTimeOffset.UtcNow, out var blocked))
            {
                var b = blocked!;
                throw new McpClientException(
                    $"外部服务器 '{serverId}' 熔断打开（连续失败 {b.ConsecutiveFailures}/{b.FailureThreshold}），冷却剩余 {b.CooldownRemainingSeconds}s；可稍后重试或在 MCP 中心重连复位",
                    McpErrorCodes.CircuitOpen);
            }
        }

        if (!_sessions.TryGetValue(serverId, out var session))
        {
            // v2.10.0（面板 #104 补口）：已配置服务器未连接/连接丢失 = 不可达最常见形态，此前静默绕过
            // 熔断（ 连不上的失败从不计数 ）；计入连续失败使熔断对其生效。未配置 id 不计数、错误口径不变。
            if (configured)
                GetOrAddBreaker(serverId).RecordFailure(DateTimeOffset.UtcNow, $"外部服务器 '{serverId}' 未连接");
            throw new McpClientException($"外部服务器 '{serverId}' 未连接（请先在 MCP 中心连接并拉取工具清单）", McpErrorCodes.ServerUnavailable);
        }

        try
        {
            var result = await session.CallToolAsync(toolName, argumentsJson, ct);
            breaker?.RecordSuccess(DateTimeOffset.UtcNow);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw; // 调用方取消不计失败（超时取消由传输层转 McpClientException 后走下方计数）
        }
        catch (Exception ex)
        {
            breaker?.RecordFailure(DateTimeOffset.UtcNow, ex.Message);
            throw;
        }
    }

    /// <summary>
    /// 工具测试台调用（v2.3.0）：按服务器 id + 工具原生名调用外部工具，返回完整结果（文本 + isError + 原文）。
    /// 与 CallExternalAsync 的区别：后者返回拼接文本供 universal_tool 转发，本方法保留结构化信息供界面展示。
    /// v2.10.0：测试台不计熔断（操作者手动发起，失败不应自动打开生产熔断；口径记录于此防误接）。
    /// </summary>
    public async Task<McpToolCallOutcome> InvokeToolAsync(string serverId, string toolName, string argumentsJson, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(toolName))
            throw new McpClientException("工具名不能为空");
        if (!_sessions.TryGetValue(serverId, out var session))
            throw new McpClientException($"外部服务器 '{serverId}' 未连接（请先在 MCP 中心连接并拉取工具清单）", McpErrorCodes.ServerUnavailable);
        return await session.CallToolDetailedAsync(toolName, argumentsJson, ct);
    }

    /// <summary>运行状态视图（配置脱敏）。</summary>
    public List<McpExternalServerStateDto> GetStates()
    {
        var result = new List<McpExternalServerStateDto>();
        foreach (var cfg in _store.Load())
        {
            _sessions.TryGetValue(cfg.Id, out var session);
            McpBreakerSnapshot? snap = null;
            if (_breakers.TryGetValue(cfg.Id, out var breaker))
            {
                snap = breaker.Snapshot(DateTimeOffset.UtcNow);
            }
            result.Add(new McpExternalServerStateDto
            {
                Id = cfg.Id,
                Name = cfg.Name,
                Enabled = cfg.Enabled,
                Transport = cfg.Transport,
                Url = cfg.Url,
                HeadersMasked = Mask(cfg.Headers),
                Command = cfg.Command,
                Args = cfg.Args,
                EnvMasked = Mask(cfg.Env),
                Connected = session != null,
                ToolCount = session?.ToolCount ?? 0,
                ProtocolVersion = session?.ProtocolVersion ?? string.Empty,
                ServerInfoName = session?.ServerInfoName ?? string.Empty,
                LastError = _errors.TryGetValue(cfg.Id, out var e) ? e : string.Empty,
                // v2.10.0（面板 #104）：熔断状态观测——无熔断器实例（从未调用/重连）视为 closed
                BreakerState = snap == null
                    ? "closed"
                    : snap.State switch
                    {
                        McpBreakerState.Closed => "closed",
                        McpBreakerState.Open => "open",
                        _ => "half-open"
                    },
                BreakerConsecutiveFailures = snap?.ConsecutiveFailures ?? 0,
                BreakerCooldownRemainingSeconds = snap?.CooldownRemainingSeconds ?? 0,
                BreakerFailureThreshold = snap?.FailureThreshold ?? _gatewayConfig.Breaker?.FailureThreshold ?? McpBreakerOptions.DefaultFailureThreshold,
                BreakerCooldownSeconds = snap?.CooldownSeconds ?? _gatewayConfig.Breaker?.CooldownSeconds ?? McpBreakerOptions.DefaultCooldownSeconds
            });
        }
        return result;
    }

    /// <summary>指定服务器的工具清单（未连接返回空）。</summary>
    public IReadOnlyList<McpExternalToolDto> GetTools(string id) =>
        _sessions.TryGetValue(id, out var session) ? session.GetTools() : Array.Empty<McpExternalToolDto>();

    /// <summary>
    /// 已连接会话快照（v2.6.0 枚举出口专用）：<c>_sessions</c> 字典本身只含已建连会话，
    /// 不经 <see cref="GetStates"/> 的读盘 + 全量脱敏（契约 IMcpExternalGateway.ListConnectedTools 承诺零 IO，
    /// CodeReview PILOT-072 Issue 1）。
    /// </summary>
    internal IReadOnlyList<McpClientSession> ConnectedSessions() => _sessions.Values.ToList();

    /// <summary>
    /// 熔断状态快照出口（v2.10.0 面板 #104，AC4 状态端点载荷）：仅含已创建熔断器的服务器
    /// （创建即有过转发调用或重连；从未触达的服务器无观测意义，状态 DTO 里恒为 closed）。
    /// </summary>
    public IReadOnlyList<McpBreakerSnapshot> GetBreakerSnapshots()
    {
        var now = DateTimeOffset.UtcNow;
        return _breakers.Values
            .Select(b => b.Snapshot(now))
            .OrderBy(s => s.ServerId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private McpCircuitBreaker GetOrAddBreaker(string serverId) =>
        _breakers.GetOrAdd(serverId, id => new McpCircuitBreaker(_gatewayConfig.Breaker ?? new McpBreakerOptions(), id));

    /// <summary>真实握手测试（initialize + ping；不建会话、不保存）。DurationMs 供 /test 端点回填前端契约。</summary>
    public async Task<(bool Ok, string Message, long DurationMs)> TestAsync(string id, CancellationToken ct)
    {
        var cfg = _store.Load().FirstOrDefault(c => c.Id == id)
            ?? throw new McpClientException($"外部服务器 '{id}' 不存在", McpErrorCodes.ServerNotFound);
        var session = new McpClientSession(cfg, CreateTransport(cfg));
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await session.ConnectAsync(ct);
            await session.PingAsync(ct);
            sw.Stop();
            return (true, $"连接正常（{session.ServerInfoName}，协议 {session.ProtocolVersion}，{session.ToolCount} 个工具，{sw.ElapsedMilliseconds}ms）", sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, 0);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>全部断开（插件卸载/热重载时经 ctx.Effect 调用）。幂等。</summary>
    public async Task StopAllAsync()
    {
        _cts.Cancel();
        foreach (var kv in _sessions)
        {
            if (_sessions.TryRemove(kv.Key, out var s))
            {
                try { await s.DisposeAsync(); } catch (Exception) { }
            }
        }
        _errors.Clear();
        _breakers.Clear();
    }

    /// <summary>按配置构造传输（stdio / streamable-http / http-sse），执行超时取网关配置当前值（v2.5.2；internal 供单测断言贯穿）。</summary>
    internal IMcpClientTransport CreateTransport(McpExternalServerConfig cfg) =>
        cfg.Transport.ToLowerInvariant() switch
        {
            "stdio" => new StdioMcpTransport(cfg, _gatewayConfig.ExecutionTimeoutMs),
            "http-sse" => new LegacySseMcpTransport(cfg.Url, cfg.Headers, null, _gatewayConfig.ExecutionTimeoutMs),
            _ => new StreamableHttpMcpTransport(cfg.Url, cfg.Headers, null, _gatewayConfig.ExecutionTimeoutMs)
        };

    private static Dictionary<string, string> Mask(Dictionary<string, string> map) =>
        map.ToDictionary(kv => kv.Key, kv => MaskValue(kv.Value));

    private static string MaskValue(string v)
    {
        if (string.IsNullOrEmpty(v)) return string.Empty;
        return v.Length <= 4 ? "****" : $"****{v[^4..]}";
    }
}
