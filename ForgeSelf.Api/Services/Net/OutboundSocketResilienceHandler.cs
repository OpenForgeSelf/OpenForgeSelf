using System.Net.Sockets;

namespace ForgeSelf.Api.Services.Net;

/// <summary>
/// 出站 Socket 10013 自愈层（2026-11-21 输入15；2026-12-07 改爬穿式重试）：包在 SocketsHttpHandler 外的
/// primary handler。根因（pilot 2026-11-21-update-restart-socket-10013）：Windows 全机动态端口段
/// （实测 10000-64999）与 WinNAT/Hyper-V 保留段重叠时，connect 阶段报 WSAEACCES（SocketException
/// 10013）；保留段开机随机漂移，宿主更新重启后的低流量窗口里，全机端口计数器在保留段内
/// 以涓流速度推进（实测约每分钟数格），可能卡数小时，期间所有新出站连接连续被拒。
/// 本 handler 对 AccessDenied 做爬穿式重试：每次失败（含被拒）都会让内核端口计数器 +1，
/// 故持续重试必然爬穿任意保留段——停止条件 = 尝试次数超过整个动态段宽度（<see cref="MaxSweepAttempts"/>，
/// 物理上界：超过它说明不是撞保留段，另有大原因），或请求被取消。退避 20ms/次 + 进度日志，
/// 耗尽后抛带处置指引的中文诊断，不吞异常。不改变代理与回环语义（InnerHandler 链上的
/// SocketsHttpHandler 仍持有 ModelProxy）。
/// </summary>
public sealed class OutboundSocketResilienceHandler : DelegatingHandler
{
    /// <summary>单请求重试上界 = 动态端口段全宽（默认 49152-65535 约 1.6 万，用户机实测 5.5 万）加余量。</summary>
    public const int MaxSweepAttempts = 60_000;

    /// <summary>每次失败后的停顿：本机 connect 被拒是瞬时失败，短停顿即可快速扫过保留段。</summary>
    internal static TimeSpan RetryDelay { get; set; } = TimeSpan.FromMilliseconds(20);

    /// <summary>进度日志间隔（每 N 次失败记一条），避免卡段期间日志刷屏。</summary>
    private const int ProgressLogEvery = 100;

    private readonly ILogger<OutboundSocketResilienceHandler>? _logger;

    public OutboundSocketResilienceHandler(ILogger<OutboundSocketResilienceHandler>? logger)
    {
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var target = request.RequestUri?.Host ?? "(unknown)";
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (IsAccessDenied(ex) && attempt < MaxSweepAttempts)
            {
                if (attempt == 1)
                {
                    _logger?.LogWarning(
                        "出站连接被拒（WSAEACCES/10013，端口指针疑似卡进 WinNAT/Hyper-V 保留段），开始爬穿式重试：{Target}",
                        target);
                }
                else if (attempt % ProgressLogEvery == 0)
                {
                    _logger?.LogWarning(
                        "出站连接仍被拒（WSAEACCES/10013），爬穿进度 {Attempt}/{Max}：{Target}",
                        attempt, MaxSweepAttempts, target);
                }
                await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (IsAccessDenied(ex))
            {
                _logger?.LogError(
                    "出站连接被拒（WSAEACCES/10013）{Attempt} 次仍失败，超出动态端口段宽度，已停止重试：{Target}",
                    MaxSweepAttempts, target);
                throw new InvalidOperationException(
                    $"出站连接被系统拒绝（SocketException 10013，WSAEACCES）已重试 {MaxSweepAttempts} 次仍失败：" +
                    "重试次数已超过本机动态端口段全宽，故障大概率不是端口撞 WinNAT/Hyper-V 保留段（另查网络/防火墙/代理）。" +
                    "若确认存在保留段重叠，管理员处置：net stop winnat && net start winnat；" +
                    "反复发生则 netsh int ipv4 set dynamicport tcp start=40000 num=9900。详见 docs/11-troubleshooting/index.md 10013 行。", ex);
            }
        }
    }

    /// <summary>判定 HttpRequestException 链上是否有 connect 阶段的 SocketError.AccessDenied（WSAEACCES=10013）。</summary>
    private static bool IsAccessDenied(HttpRequestException ex)
    {
        for (var cur = (Exception?)ex; cur != null; cur = cur.InnerException)
        {
            if (cur is SocketException se && se.SocketErrorCode == SocketError.AccessDenied)
                return true;
        }
        return false;
    }
}
