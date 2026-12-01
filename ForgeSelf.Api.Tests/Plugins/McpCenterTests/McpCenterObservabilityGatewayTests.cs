using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.McpCenter.Models;
using ForgeSelf.Api.Plugins.McpCenter.Services;
using ForgeSelf.Api.Plugins.McpCenter.Services.McpClient;
using ForgeSelf.Core;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.McpCenterTests;

/// <summary>
/// McpCenter 可观测性网关级实测（v2.10.0，面板 #100/#103/#104 AC5「网关实测贴证」）：
/// 真实 McpGatewayServer 监听回环端口 + HTTP 调用（同 McpGatewayCorsTests 样式）——
/// ① AC2：/mcp 真实 JSON-RPC tools/call 调错名 → 响应含 TOOL_NOT_FOUND + 最相近注册名建议；
/// ② AC4：真实 node mock 服务器（stdio）连接后杀进程制造传输失败 → 熔断打开 → /health breakers 可查；
/// ③ /health 注入 clientManager 后 breakers 键与 closed 态形状。
/// 环境依赖：node 在 PATH（本项目前端构建环境必备，同 McpClientIntegrationTests）。
/// </summary>
public class McpCenterObservabilityGatewayTests
{
    private static readonly string MockScript = Path.Combine(
        AppContext.BaseDirectory, "plugins", "McpCenterTests", "Fixtures", "mock-mcp-server.js");

    private static string TempDataDir() =>
        Path.Combine(Path.GetTempPath(), "mcpcenter-observability-tests", Guid.NewGuid().ToString("N"));

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static Mock<IToolRegistry> MakeRegistry()
    {
        Mock<IToolFunctionExtension> Tool(string name) =>
            new Mock<IToolFunctionExtension>().Also(m =>
            {
                m.SetupGet(t => t.Name).Returns(name);
                m.SetupGet(t => t.Id).Returns($"McpGateway.{name}");
            });

        var reg = new Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools())
           .Returns(new IToolFunctionExtension[] { Tool("time").Object, Tool("calculate").Object, Tool("read_file").Object });
        reg.Setup(r => r.GetTool(It.IsAny<string>())).Returns<string?>(_ => null);
        return reg;
    }

    private static async Task<McpGatewayServer> StartGateway(
        Mock<IToolRegistry> reg, McpGatewayConfig config, McpClientManager clientManager)
    {
        var ctx = new Mock<IContext>();
        ctx.Setup(c => c.Get<IToolRegistry>()).Returns(reg.Object);
        var forwarder = new UniversalToolForwarder(ctx.Object, clientManager);
        var server = new McpGatewayServer(config, forwarder, "test", clientManager);
        // 网关 StartAsync 内部吞绑定异常（宿主降级设计）→ 测试侧以 IsRunning 校验，端口竞争则换端口重试
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            await server.StartAsync();
            if (server.IsRunning) return server;
            config.Port = GetFreePort();
        }
        throw new InvalidOperationException($"网关在 5 次换端口重试后仍未启动（最后端口 {config.Port}）");
    }

    private static HttpClient NewLocalHttpClient() => new(new SocketsHttpHandler
    {
        UseProxy = false, // 环境配置了 HTTP_PROXY（实测 Proxy-Connection 头），localhost 必须直连
        ConnectTimeout = TimeSpan.FromSeconds(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static async Task<string> PostToolsCallAsync(McpGatewayConfig config, object arguments)
    {
        using var client = NewLocalHttpClient();
        client.BaseAddress = new Uri(config.ListenUrl);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "tools/call",
                    @params = new { name = "universal_tool", arguments }
                }, ForgeJson.Default),
                Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Authorization", $"Bearer {config.Token}");
        request.Headers.Add("Accept", "application/json, text/event-stream");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task GatewayToolsCall_UnknownTool_ReturnsEnvelopeWithClosestSuggestion()
    {
        // #100 AC2 网关实测：JSON-RPC tools/call 调错名 "tim" → TOOL_NOT_FOUND + closest=time
        var config = new McpGatewayConfig
        {
            ListenHost = "127.0.0.1",
            Port = GetFreePort(),
            Token = "obs-test-token"
        };
        var store = new ExternalServersStore(TempDataDir());
        await using var server = await StartGateway(MakeRegistry(), config, new McpClientManager(store));
        Assert.True(server.IsRunning);

        var raw = await PostToolsCallAsync(config, new { tool = "tim", parameters = new { } });

        // JSON-RPC 响应（SSE data: 帧形态）→ universal_tool 结果文本
        var content = ExtractToolCallText(raw);
        Assert.NotNull(content);

        using var doc = JsonDocument.Parse(content!);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(McpErrorCodes.ToolNotFound, root.GetProperty("code").GetString());
        Assert.Equal("time", root.GetProperty("details").GetProperty("closest").GetString());
        Assert.Contains("time", root.GetProperty("error").GetString());
    }

    [Fact]
    public async Task HealthEndpoint_ReportsBreakerState_AfterRealCircuitOpens()
    {
        // #104 AC4 网关实测：真连 node mock（stdio）→ 杀进程制造连续传输失败 → 熔断打开 → /health 可查
        Assert.True(File.Exists(MockScript), $"mock 脚本不存在: {MockScript}");

        var config = new McpGatewayConfig
        {
            ListenHost = "127.0.0.1",
            Port = GetFreePort(),
            Token = "obs-test-token",
            ExecutionTimeoutMs = 2000,
            Breaker = new McpBreakerOptions { FailureThreshold = 2, CooldownSeconds = 60 }
        };
        var dataDir = TempDataDir();
        var store = new ExternalServersStore(dataDir);
        store.Save(new List<McpExternalServerConfig>
        {
            new()
            {
                Id = "mock", Name = "Mock", Enabled = true, Transport = "stdio", Framing = "lsp",
                Command = "node", Args = new List<string> { MockScript, "--mode", "stdio" }
            }
        });

        var clientManager = new McpClientManager(store, config);
        clientManager.EnsureStarted();
        try
        {
            // 等待 stdio 连接建立（EnsureStarted 后台建连）
            var connected = false;
            for (var i = 0; i < 60 && !connected; i++)
            {
                connected = clientManager.GetStates().Any(s => s.Id == "mock" && s.Connected);
                if (!connected) await Task.Delay(100);
            }
            Assert.True(connected, "mock 服务器未在超时内连接");

            // 制造熔断：对已连接的 mock 反复调未知工具 → JSON-RPC -32602 → 传输层抛 McpClientException（协议层失败计熔断）
            // 阈值 2：第 1、2 次计失败，第 3 次 fast-fail CircuitOpen
            McpClientException? last = null;
            for (var attempt = 1; attempt <= 5; attempt++)
            {
                try
                {
                    await clientManager.CallExternalAsync("mock", "no_such_tool", "{}", CancellationToken.None);
                }
                catch (McpClientException ex)
                {
                    last = ex;
                    if (ex.Code == McpErrorCodes.CircuitOpen) break;
                }
            }
            Assert.NotNull(last);
            Assert.Equal(McpErrorCodes.CircuitOpen, last!.Code);
            Assert.Contains("熔断", last.Message);

            // /health 网关实测：breakers 数组含 mock 的 open 态快照
            using var client = NewLocalHttpClient();
            client.BaseAddress = new Uri(config.ListenUrl);
            using var healthResp = await client.GetAsync("/health");
            var health = await healthResp.Content.ReadAsStringAsync();
            Assert.True(healthResp.IsSuccessStatusCode,
                $"/health => {(int)healthResp.StatusCode} {healthResp.ReasonPhrase} body={health} headers=[{string.Join("; ", healthResp.Headers.Select(h => $"{h.Key}={string.Join(",", h.Value)}"))}] server={healthResp.Headers.Server}");
            using var hdoc = JsonDocument.Parse(health);
            Assert.Equal("ok", hdoc.RootElement.GetProperty("status").GetString());
            var breakers = hdoc.RootElement.GetProperty("breakers");
            Assert.Equal(1, breakers.GetArrayLength());
            var breaker = breakers[0];
            Assert.Equal("mock", breaker.GetProperty("serverId").GetString());
            Assert.Equal("open", breaker.GetProperty("state").GetString());
            Assert.True(breaker.GetProperty("consecutiveFailures").GetInt32() >= 2);
            Assert.True(breaker.GetProperty("cooldownRemainingSeconds").GetInt32() > 0);
        }
        finally
        {
            await clientManager.StopAllAsync();
        }
    }

    [Fact]
    public async Task HealthEndpoint_WithClientManagerAttached_HasBreakersKeyEvenWhenIdle()
    {
        // AC4：注入 clientManager 但无外部调用 → breakers 空数组（closed 态由状态 DTO 表达）
        var config = new McpGatewayConfig { ListenHost = "127.0.0.1", Port = GetFreePort(), Token = "t" };
        var store = new ExternalServersStore(TempDataDir());
        await using var server = await StartGateway(MakeRegistry(), config, new McpClientManager(store));

        using var client = new HttpClient { BaseAddress = new Uri(config.ListenUrl) };
        var health = await client.GetStringAsync("/health");
        using var doc = JsonDocument.Parse(health);
        Assert.Equal("ok", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal(0, doc.RootElement.GetProperty("breakers").GetArrayLength());
    }

    /// <summary>JSON-RPC 响应（application/json 或 SSE data: 帧）→ universal_tool 结果文本。</summary>
    private static string? ExtractToolCallText(string raw)
    {
        // SSE 帧：data: {...}；JSON：直接解析。两形态都试。
        var candidates = new List<string>();
        if (raw.TrimStart().StartsWith('{'))
        {
            candidates.Add(raw);
        }
        foreach (var line in raw.Split('\n'))
        {
            var t = line.Trim();
            if (t.StartsWith("data:")) candidates.Add(t[5..].Trim());
        }
        foreach (var candidate in candidates)
        {
            try
            {
                using var doc = JsonDocument.Parse(candidate);
                var root = doc.RootElement;
                if (!root.TryGetProperty("result", out var result)) continue;
                if (result.TryGetProperty("content", out var content) && content.GetArrayLength() > 0)
                {
                    var text = content[0].TryGetProperty("text", out var tx) ? tx.GetString() : null;
                    if (text != null && text.Contains('"') ) return text;
                }
            }
            catch (JsonException)
            {
                // 下一个候选
            }
        }
        return null;
    }
}

internal static class MockExtensions
{
    /// <summary>Moq Setup 链式小助手（保持测试体扁平）。</summary>
    public static Mock<T> Also<T>(this Mock<T> mock, Action<Mock<T>> configure) where T : class
    {
        configure(mock);
        return mock;
    }
}
