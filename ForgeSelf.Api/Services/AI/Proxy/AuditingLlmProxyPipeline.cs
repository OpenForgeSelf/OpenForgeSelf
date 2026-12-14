using System.Diagnostics;
using System.Text;
using ForgeSelf.Abstractions;

namespace ForgeSelf.Api.Services.AI.Proxy;

public sealed class AuditingLlmProxyPipeline : ILlmProxyPipeline
{
    private const int MaxResponseAuditChars = 512_000;

    private readonly ILlmProxyPipeline _inner;
    private readonly ILlmTurnAudit _audit;

    public AuditingLlmProxyPipeline(ILlmProxyPipeline inner, ILlmTurnAudit audit)
    {
        _inner = inner;
        _audit = audit;
    }

    public async Task<LlmProxyResult> ExecuteAsync(LlmProxyRequest request, CancellationToken cancellationToken = default)
    {
        var auditCtx = LlmProxyAudit.CurrentContext;
        if (string.IsNullOrWhiteSpace(auditCtx?.SessionKey))
            return await _inner.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var inner = await _inner.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        var (responseText, replayBody) = await MaterializeBodyAsync(inner.Body, cancellationToken).ConfigureAwait(false);
        if (inner.Body != null)
            await inner.Body.DisposeAsync().ConfigureAwait(false);
        watch.Stop();

        TryEnqueue(auditCtx, request, inner, responseText, watch.ElapsedMilliseconds);

        return new LlmProxyResult
        {
            StatusCode = inner.StatusCode,
            Stream = inner.Stream,
            MediaType = inner.MediaType,
            OutboundJson = inner.OutboundJson,
            Body = replayBody
        };
    }

    private static async Task<(string Text, Stream? Replay)> MaterializeBodyAsync(
        Stream? body,
        CancellationToken cancellationToken)
    {
        if (body == null)
            return (string.Empty, null);

        var buffer = new MemoryStream();
        await body.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var bytes = buffer.ToArray();
        var text = Encoding.UTF8.GetString(bytes);
        if (text.Length > MaxResponseAuditChars)
            text = text[..MaxResponseAuditChars];
        return (text, new MemoryStream(bytes));
    }

    private void TryEnqueue(
        LlmProxyAuditContext auditCtx,
        LlmProxyRequest request,
        LlmProxyResult result,
        string responseText,
        long durationMs)
    {
        try
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (request.Headers != null)
            {
                foreach (var pair in request.Headers)
                    headers[pair.Key] = pair.Value;
            }

            headers["X-Session-Id"] = auditCtx.SessionKey!;
            headers["X-Forge-Session-Source"] = "Agent";
            if (!string.IsNullOrWhiteSpace(auditCtx.Caller))
                headers["X-Forge-Llm-Caller"] = auditCtx.Caller!;
            if (!string.IsNullOrWhiteSpace(auditCtx.RunId))
                headers["X-Forge-Run-Id"] = auditCtx.RunId!;
            if (!string.IsNullOrWhiteSpace(auditCtx.AuxiliarySessionKey)
                && !string.Equals(auditCtx.AuxiliarySessionKey, auditCtx.SessionKey, StringComparison.Ordinal))
                headers["X-Forge-Aux-Session-Id"] = auditCtx.AuxiliarySessionKey!;

            var path = auditCtx.RequestPath;
            if (!string.IsNullOrWhiteSpace(auditCtx.RunId))
                path = $"{path}?runId={Uri.EscapeDataString(auditCtx.RunId)}";

            _audit.Enqueue(new LlmTurnAuditWork
            {
                Style = "OpenAI_Chat",
                Path = path,
                StatusCode = result.StatusCode,
                Stream = result.Stream,
                OutboundJson = result.OutboundJson ?? request.BodyJson,
                ResponseText = responseText,
                DurationMs = durationMs,
                Headers = headers
            });
        }
        catch
        {
        }
    }
}