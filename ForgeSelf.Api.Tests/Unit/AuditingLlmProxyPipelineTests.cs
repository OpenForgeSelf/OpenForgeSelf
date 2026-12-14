using System.Text;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Services.AI.Proxy;

namespace ForgeSelf.Api.Tests.Unit;

public class AuditingLlmProxyPipelineTests
{
    [Fact]
    public async Task WithoutAuditContext_DoesNotEnqueue()
    {
        var enqueued = 0;
        var sut = new AuditingLlmProxyPipeline(new StubPipeline("{\"ok\":true}"), new CountingAudit(() => enqueued++));

        await using var result = await sut.ExecuteAsync(new LlmProxyRequest
        {
            Protocol = LlmWireProtocol.ChatCompletions,
            BodyJson = """{"model":"m","messages":[]}"""
        });

        Assert.Equal(200, result.StatusCode);
        Assert.Equal(0, enqueued);
    }

    [Fact]
    public async Task WithAuxSessionKey_EnqueuesBothKeys()
    {
        LlmTurnAuditWork? work = null;
        var sut = new AuditingLlmProxyPipeline(new StubPipeline("{}"), new CaptureAudit(w => work = w));

        using (LlmProxyAudit.Push(new LlmProxyAuditContext
               {
                   SessionKey = "main-sess",
                   AuxiliarySessionKey = "plan:42",
                   Caller = "ai-agent"
               }))
        {
            await using var _ = await sut.ExecuteAsync(new LlmProxyRequest
            {
                Protocol = LlmWireProtocol.ChatCompletions,
                BodyJson = """{"model":"m","messages":[]}"""
            });
        }

        Assert.NotNull(work);
        Assert.Equal("main-sess", work.Headers["X-Session-Id"]);
        Assert.Equal("plan:42", work.Headers["X-Forge-Aux-Session-Id"]);
    }

    [Fact]
    public async Task WithSessionKey_EnqueuesOutboundAndResponse()
    {
        LlmTurnAuditWork? work = null;
        var sut = new AuditingLlmProxyPipeline(new StubPipeline("data: [DONE]"), new CaptureAudit(w => work = w));

        using (LlmProxyAudit.Push(new LlmProxyAuditContext
               {
                   SessionKey = "sess-abc",
                   Caller = "ai-agent",
                   RequestPath = "/internal/ai-agent/chat/completions"
               }))
        {
            await using var result = await sut.ExecuteAsync(new LlmProxyRequest
            {
                Protocol = LlmWireProtocol.ChatCompletions,
                BodyJson = """{"model":"test:gpt","messages":[{"role":"user","content":"hi"}]}"""
            });
            Assert.Equal(200, result.StatusCode);
            Assert.NotNull(result.Body);
        }

        Assert.NotNull(work);
        Assert.Equal("sess-abc", work.Headers["X-Session-Id"]);
        Assert.Equal("Agent", work.Headers["X-Forge-Session-Source"]);
        Assert.Contains("test:gpt", work.OutboundJson ?? "");
        Assert.Equal("data: [DONE]", work.ResponseText);
    }

    private sealed class StubPipeline(string body) : ILlmProxyPipeline
    {
        public Task<LlmProxyResult> ExecuteAsync(LlmProxyRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new LlmProxyResult
            {
                StatusCode = 200,
                Stream = true,
                MediaType = "text/event-stream",
                OutboundJson = request.BodyJson,
                Body = new MemoryStream(Encoding.UTF8.GetBytes(body))
            });
    }

    private sealed class CountingAudit(Action onEnqueue) : ILlmTurnAudit
    {
        public void Enqueue(LlmTurnAuditWork work) => onEnqueue();
    }

    private sealed class CaptureAudit(Action<LlmTurnAuditWork> capture) : ILlmTurnAudit
    {
        public void Enqueue(LlmTurnAuditWork work) => capture(work);
    }
}