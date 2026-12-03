using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using ForgeSelf.Api.Plugins.AgentHub.Entities;
using ForgeSelf.Api.Plugins.AgentHub.Models;
using ForgeSelf.Api.Plugins.AgentHub.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.AgentHub;

[Collection("XCode")]
public class OarTransportTurnSettleTests : IClassFixture<XCodeTestFixture>
{
    public OarTransportTurnSettleTests(XCodeTestFixture fixture)
    {
        _ = fixture;
        AgentHubSession.Meta.Cache.Clear("test reset");
        AgentRuntimeRecord.Meta.Cache.Clear("test reset");
    }

    [Fact]
    public async Task Scripted_hold_Exit不得早于turn结束()
    {
        if (!OarWorkerClientTests.WorkerReady)
            throw Xunit.Sdk.SkipException.ForSkip("OAR Worker/Node24 不可用");

        var repo = FindRepoRoot() ?? throw new InvalidOperationException("no repo");
        var entry = Path.Combine(repo, "Plugins", "AgentHub", "RuntimeWorker", "dist", "index.js");
        var node = FindNode24() ?? throw new InvalidOperationException("no node24");

        await using var client = new OarWorkerClient(new OarWorkerClientOptions
        {
            NodeExecutable = node,
            WorkerEntryPath = entry,
            WorkingDirectory = Path.GetDirectoryName(entry),
            RequestTimeout = TimeSpan.FromSeconds(45),
            StartupTimeout = TimeSpan.FromSeconds(30),
        });
        (await client.EnsureStartedAsync()).Should().BeTrue(client.UnavailableReason);

        var sessions = new AgentSessionManager();
        var store = new AgentRuntimeEventStore(sessions);
        var transport = new OarTransport(client, sessions, store);
        var ap = new AgentAccessPointDto { Id = 1, AgentId = 1, Transport = "Oar", RuntimeId = "scripted", IsDefault = true };
        var holdMs = 400;
        var req = new AgentRunRequest { Prompt = $"hold:{holdMs}", Cwd = Path.GetTempPath(), TimeoutMs = 30_000 };
        SetModel(req, "scripted-model");
        var session = new AgentSession { TaskId = 91001, AccessPointId = 1 };

        var sw = Stopwatch.StartNew();
        var events = new List<AgentEvent>();
        await foreach (var ev in transport.StreamAsync(ap, req, session, CancellationToken.None))
            events.Add(ev);
        sw.Stop();

        events.Should().Contain(e => e.Type == AgentEventTypes.Exit && e.ExitCode == 0);
        sw.ElapsedMilliseconds.Should().BeGreaterThanOrEqualTo(holdMs - 50);
        events.Should().Contain(e => e.Type == AgentEventTypes.Text && (e.Text ?? "").Contains("echo:hold:", StringComparison.Ordinal));

        var stored = sessions.Find(session.SessionRef!);
        stored.Should().NotBeNull();
        stored!.Model.Should().Be("scripted-model");
        var openRecord = store.List(session.SessionRef!, 0).Single(r => r.Type == "session.open");
        using var openJson = JsonDocument.Parse(openRecord.PayloadJson!);
        openJson.RootElement.GetProperty("runtimeId").GetString().Should().Be("scripted");
        openJson.RootElement.GetProperty("model").GetString().Should().Be("scripted-model");
    }

    [Fact]
    public async Task 未显式选择模型时_回写运行时实际报告的模型()
    {
        if (!OarWorkerClientTests.WorkerReady)
            throw Xunit.Sdk.SkipException.ForSkip("OAR Worker/Node24 不可用");

        var repo = FindRepoRoot() ?? throw new InvalidOperationException("no repo");
        var entry = Path.Combine(repo, "Plugins", "AgentHub", "RuntimeWorker", "dist", "index.js");
        var node = FindNode24() ?? throw new InvalidOperationException("no node24");

        await using var client = new OarWorkerClient(new OarWorkerClientOptions
        {
            NodeExecutable = node,
            WorkerEntryPath = entry,
            WorkingDirectory = Path.GetDirectoryName(entry),
            RequestTimeout = TimeSpan.FromSeconds(45),
            StartupTimeout = TimeSpan.FromSeconds(30),
        });
        (await client.EnsureStartedAsync()).Should().BeTrue(client.UnavailableReason);

        var sessions = new AgentSessionManager();
        var store = new AgentRuntimeEventStore(sessions);
        var transport = new OarTransport(client, sessions, store);
        var ap = new AgentAccessPointDto { Id = 1, AgentId = 1, Transport = "Oar", RuntimeId = "scripted", IsDefault = true };
        var req = new AgentRunRequest { Prompt = "hello-model", Cwd = Path.GetTempPath(), TimeoutMs = 30_000 };
        var session = new AgentSession { TaskId = 91002, AccessPointId = 1 };

        var events = new List<AgentEvent>();
        await foreach (var ev in transport.StreamAsync(ap, req, session, CancellationToken.None))
            events.Add(ev);

        events.Should().Contain(e => e.Type == AgentEventTypes.Exit && e.ExitCode == 0);
        var stored = sessions.Find(session.SessionRef!);
        stored.Should().NotBeNull();
        stored!.Model.Should().Be("scripted-1", "用户未显式选模型时，运行时报告的实际模型必须落库而不是留空");
    }

    [Theory]
    [InlineData("text", AgentEventTypes.Text)]
    [InlineData("text_delta", AgentEventTypes.Text)]
    [InlineData("assistant", AgentEventTypes.Text)]
    [InlineData("assistant_message", AgentEventTypes.Text)]
    [InlineData("agent_message", AgentEventTypes.Text)]
    [InlineData("thought", AgentEventTypes.Thought)]
    [InlineData("reasoning", AgentEventTypes.Thought)]
    [InlineData("thinking", AgentEventTypes.Thought)]
    [InlineData("tool_call", AgentEventTypes.ToolCall)]
    [InlineData("tool_call_started", AgentEventTypes.ToolCall)]
    [InlineData("tool_call_input_delta", AgentEventTypes.ToolCall)]
    [InlineData("tool_call_input", AgentEventTypes.ToolCall)]
    [InlineData("tool_call_ended", AgentEventTypes.ToolResult)]
    [InlineData("tool_result", AgentEventTypes.ToolResult)]
    [InlineData("tool_output", AgentEventTypes.ToolResult)]
    [InlineData("error", AgentEventTypes.Error)]
    [InlineData("failure", AgentEventTypes.Error)]
    [InlineData("permission", AgentEventTypes.PermissionRequest)]
    [InlineData("permission_request", AgentEventTypes.PermissionRequest)]
    [InlineData("turn_ended", AgentEventTypes.Meta)]
    [InlineData("usage", AgentEventTypes.Meta)]
    [InlineData("unknown_future_kind", AgentEventTypes.Meta)]
    public void OAR事件类型_按kind归一并保留原Payload(String kind, String expectedType)
    {
        using var doc = JsonDocument.Parse($"{{\"event\":{{\"kind\":\"{kind}\",\"text\":\"payload\"}},\"sessionKey\":\"s\"}}");
        var evt = MapOarEvent(doc.RootElement);

        evt.Type.Should().Be(expectedType);
        evt.Payload.Should().NotBeNull();
        evt.Payload!["event"]!["kind"]!.GetValue<String>().Should().Be(kind);
        if (expectedType == AgentEventTypes.Text)
            evt.Text.Should().Be("payload");
    }

    [Theory]
    [InlineData("""{"event":{"kind":"text","content":{"type":"text","text":"nested-marker"}}}""", "nested-marker")]
    [InlineData("""{"event":{"kind":"assistant","content":[{"type":"text","text":"first"},{"type":"text","text":"second"}]}}""", "first\nsecond")]
    public void OAR文本事件_提取嵌套content(String payload, String expected)
    {
        using var doc = JsonDocument.Parse(payload);

        var evt = MapOarEvent(doc.RootElement);

        evt.Type.Should().Be(AgentEventTypes.Text);
        evt.Text.Should().Be(expected);
    }

    [Fact]
    public void OAR文本增量_标记为追加而非独立段落()
    {
        using var doc = JsonDocument.Parse("""{"event":{"kind":"text_delta","content":{"type":"text","text":" marker"}}}""");

        var evt = MapOarEvent(doc.RootElement);

        evt.Type.Should().Be(AgentEventTypes.Text);
        evt.Text.Should().Be(" marker");
        evt.AppendToPrevious.Should().BeTrue();
    }

    [Fact]
    public void OAR事件载荷_递归剥离敏感字段并保留正常协议()
    {
        using var doc = JsonDocument.Parse("""
            {
              "sessionKey": "session-safe",
              "oarSessionId": "root-oar-secret",
              "authorization": "Bearer root-secret",
              "event": {
                "kind": "text_delta",
                "messageId": "message-safe",
                "text": "hello",
                "accessToken": "event-token-secret",
                "metadata": {
                  "OARSESSIONID": "nested-oar-secret",
                  "API_KEY": "nested-api-secret",
                  "safe": "kept",
                  "items": [
                    { "refresh_token": "array-refresh-secret", "tool": "read" },
                    { "nested": { "Password": "array-password-secret", "usage": { "inputTokens": 12, "outputTokens": 3 } } }
                  ]
                }
              },
              "usage": { "totalTokens": 15 }
            }
            """);

        var evt = MapOarEvent(doc.RootElement);

        AssertPayloadSafe(evt.Payload);
        evt.Payload!["sessionKey"]!.GetValue<String>().Should().Be("session-safe");
        evt.Payload["event"]!["kind"]!.GetValue<String>().Should().Be("text_delta");
        evt.Payload["event"]!["messageId"]!.GetValue<String>().Should().Be("message-safe");
        evt.Payload["event"]!["metadata"]!["safe"]!.GetValue<String>().Should().Be("kept");
        evt.Payload["event"]!["metadata"]!["items"]![0]!["tool"]!.GetValue<String>().Should().Be("read");
        evt.Payload["usage"]!["totalTokens"]!.GetValue<Int32>().Should().Be(15);
    }

    [Fact]
    public void OAR_Record持久化载荷_与SSE共用递归剥离结果()
    {
        using var doc = JsonDocument.Parse("""
            {
              "sessionKey": "record-session",
              "event": {
                "kind": "tool_result",
                "cookie": "record-cookie-secret",
                "content": [{ "clientSecret": "record-client-secret", "value": "kept" }]
              }
            }
            """);
        var sanitized = OarTransport.SanitizeOarPayload(doc.RootElement);

        AssertPayloadSafe(sanitized);
        sanitized["sessionKey"]!.GetValue<String>().Should().Be("record-session");
        sanitized["event"]!["content"]![0]!["value"]!.GetValue<String>().Should().Be("kept");
    }

    [Fact]
    public void OAR文本增量_透传非空messageId()
    {
        using var doc = JsonDocument.Parse("""{"event":{"kind":"text_delta","messageId":"assistant-2","text":"next"}}""");

        var evt = MapOarEvent(doc.RootElement);

        evt.MessageId.Should().Be("assistant-2");
        evt.AppendToPrevious.Should().BeTrue();
    }

    [Fact]
    public void OAR无文本未知事件_不伪造Text回复()
    {
        using var doc = JsonDocument.Parse("""{"event":{"kind":"turn_ended","usage":{"total":3}}}""");

        var evt = MapOarEvent(doc.RootElement);

        evt.Type.Should().Be(AgentEventTypes.Meta);
        evt.Text.Should().BeNull();
        evt.Payload!.ToJsonString().Should().Contain("usage");
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("completed")]
    public void OAR成功回合_保持Meta(String outcome)
    {
        using var doc = JsonDocument.Parse($"{{\"event\":{{\"kind\":\"turn_ended\",\"outcome\":{{\"kind\":\"{outcome}\"}}}}}}");
        MapOarEvent(doc.RootElement).Type.Should().Be(AgentEventTypes.Meta);
    }

    [Theory]
    [InlineData("failed", "Internal error", "billing")]
    [InlineData("aborted", "Internal error", null)]
    public void OAR失败或中断回合_映射Error并保留具体失败原因(String outcome, String reason, String? failure)
    {
        var failureJson = failure == null ? "null" : JsonSerializer.Serialize(failure);
        using var doc = JsonDocument.Parse($"{{\"event\":{{\"kind\":\"turn_ended\",\"outcome\":{{\"kind\":\"{outcome}\",\"reason\":\"{reason}\",\"failure\":{failureJson},\"status\":402}}}}}}");

        var evt = MapOarEvent(doc.RootElement);

        evt.Type.Should().Be(AgentEventTypes.Error);
        evt.Text.Should().Contain(failure ?? reason);
        evt.Payload!.ToJsonString().Should().Contain("402");
    }

    [Theory]
    [InlineData("s", true)]
    [InlineData("other", false)]
    public void OAR共享事件_只接受当前会话(String eventSessionKey, Boolean expected)
    {
        using var doc = JsonDocument.Parse($"{{\"sessionKey\":\"{eventSessionKey}\",\"event\":{{\"kind\":\"text\",\"text\":\"hello\"}}}}");
        BelongsToSession(doc.RootElement, "s").Should().Be(expected);
    }

    [Theory]
    [InlineData("succeeded", false)]
    [InlineData("failed", true)]
    [InlineData("aborted", true)]
    public void OAR终态标记返回前_对应事件必须已经入队(String outcome, Boolean failed)
    {
        using var doc = JsonDocument.Parse(
            $"{{\"sessionKey\":\"s\",\"event\":{{\"kind\":\"turn_ended\",\"outcome\":{{\"kind\":\"{outcome}\",\"failure\":\"billing\"}}}}}}");
        var queue = new System.Collections.Concurrent.ConcurrentQueue<AgentEvent>();

        var captured = OarTransport.CaptureOarTurnEvent(doc.RootElement, "s", queue);

        captured.Terminal.Should().BeTrue();
        captured.Failed.Should().Be(failed);
        queue.Should().ContainSingle();
        queue.Single().Type.Should().Be(failed ? AgentEventTypes.Error : AgentEventTypes.Meta);
    }

    [Fact]
    public void OAR终态捕获_忽略其他会话且不入队()
    {
        using var doc = JsonDocument.Parse("""{"sessionKey":"other","event":{"kind":"turn_ended"}}""");
        var queue = new System.Collections.Concurrent.ConcurrentQueue<AgentEvent>();

        var captured = OarTransport.CaptureOarTurnEvent(doc.RootElement, "s", queue);

        captured.Terminal.Should().BeFalse();
        captured.Failed.Should().BeFalse();
        queue.Should().BeEmpty();
    }

    [Fact]
    public void OAR会话打开诊断_保留嵌套错误码和详情()
    {
        using var doc = JsonDocument.Parse("""
            {
              "code": "SERVICE_ERROR",
              "data": {
                "code": "FS_PERMISSION_DENIED",
                "detail": "Permission denied (os error 5)",
                "cause": { "method": "session/new", "native": { "code": -32603 } }
              }
            }
            """);

        var detail = ReadOpenDiagnostic(doc.RootElement.GetProperty("data"));

        detail.Should().Contain("FS_PERMISSION_DENIED")
            .And.Contain("os error 5")
            .And.Contain("session/new")
            .And.Contain("-32603");
    }

    private static String ReadOpenDiagnostic(JsonElement data)
    {
        var method = typeof(OarTransport).GetMethod("ReadOpenDiagnostic",
            BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull("会话打开失败必须保留可定位的上游诊断");
        return (String)method!.Invoke(null, [data])!;
    }

    private static AgentEvent MapOarEvent(JsonElement payload)
    {
        var method = typeof(OarTransport).GetMethod("MapOarEvent",
            BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull("OAR 事件归一化必须可独立回归");
        return ((AgentEvent)method!.Invoke(null, [payload])!);
    }

    private static Boolean BelongsToSession(JsonElement payload, String sessionKey)
    {
        var method = typeof(OarTransport).GetMethod("BelongsToSession",
            BindingFlags.Static | BindingFlags.NonPublic);
        method.Should().NotBeNull("共享 Worker 事件必须按 sessionKey 隔离");
        return (Boolean)method!.Invoke(null, [payload, sessionKey])!;
    }

    private static void AssertPayloadSafe(System.Text.Json.Nodes.JsonNode? payload)
    {
        payload.Should().NotBeNull();
        var forbidden = new HashSet<String>(StringComparer.OrdinalIgnoreCase)
        {
            "oarSessionId", "authorization", "proxyAuthorization", "token", "accessToken",
            "refreshToken", "refresh_token", "idToken", "apiKey", "apiSecret", "secret",
            "password", "passwd", "cookie", "setCookie", "clientSecret", "privateKey",
            "credential", "credentials", "sessionToken", "bearerToken"
        };
        var names = new List<String>();
        CollectPropertyNames(payload!, names);
        names.Should().NotContain(name => forbidden.Contains(name));
        payload!.ToJsonString().Should().NotContain("secret").And.NotContain("Bearer ");
    }

    private static void CollectPropertyNames(System.Text.Json.Nodes.JsonNode node, List<String> names)
    {
        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            foreach (var property in obj)
            {
                names.Add(property.Key);
                if (property.Value != null) CollectPropertyNames(property.Value, names);
            }
        }
        else if (node is System.Text.Json.Nodes.JsonArray array)
        {
            foreach (var item in array)
                if (item != null) CollectPropertyNames(item, names);
        }
    }

    private static void SetModel(Object request, String? model)
    {
        var property = request.GetType().GetProperty("Model");
        property.Should().NotBeNull("AgentRunRequest 必须显式承载 Model");
        property!.SetValue(request, model);
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ForgeSelf.slnx"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    private static string? FindNode24()
    {
        var candidates = new List<string>();
        var nvm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nvm", "versions", "node", "v24.22.3", "bin", "node");
        if (File.Exists(nvm)) candidates.Add(nvm);
        var nodeFileName = OperatingSystem.IsWindows() ? "node.exe" : "node";
        foreach (var segment in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var n = Path.Combine(segment, nodeFileName);
            if (File.Exists(n)) candidates.Add(n);
        }
        foreach (var c in candidates.Distinct(StringComparer.Ordinal))
        {
            try
            {
                var psi = new ProcessStartInfo { FileName = c, ArgumentList = { "-e", "process.exit(+process.versions.node.split('.')[0]>=24?0:2)" }, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                using var p = Process.Start(psi);
                if (p == null) continue;
                if (!p.WaitForExit(5000)) { try { p.Kill(true); } catch { } continue; }
                if (p.ExitCode == 0) return c;
            }
            catch { }
        }
        return null;
    }
}
