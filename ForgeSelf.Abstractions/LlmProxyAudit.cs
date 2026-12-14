namespace ForgeSelf.Abstractions;

/// <summary>
/// 内网 <see cref="ILlmProxyPipeline"/> 调用的旁路录制上下文（与会话关联，供 ChatTurn 溯源）。
/// 仅当 <see cref="SessionKey"/> 非空时，宿主装饰管道才会落库。
/// </summary>
public sealed class LlmProxyAuditContext
{
    public string? SessionKey { get; init; }
    public string? RunId { get; init; }
    public string? Caller { get; init; }
    public string RequestPath { get; init; } = "/internal/chat/completions";
}

public static class LlmProxyAudit
{
    private static readonly AsyncLocal<LlmProxyAuditContext?> Current = new();

    public static LlmProxyAuditContext? CurrentContext => Current.Value;

    public static IDisposable Push(LlmProxyAuditContext context)
    {
        var previous = Current.Value;
        Current.Value = context;
        return new PopScope(previous);
    }

    private sealed class PopScope(LlmProxyAuditContext? previous) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Current.Value = previous;
        }
    }
}