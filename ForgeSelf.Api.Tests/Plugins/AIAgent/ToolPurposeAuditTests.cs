using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AIAgent.MafLoop;
using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using ForgeSelf.Api.Plugins.McpCenter.Services;
using ForgeSelf.Api.Services;
using ForgeSelf.Core;
using Microsoft.Extensions.AI;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.AIAgent;

/// <summary>
/// 工具调用目的（_purpose）审计链路测试（2026-12-09）：AIAgent 循环剥离/转存、
/// 日志保留原始入参、投影轨迹带 purpose、universal_tool 网关顶层/嵌套两路提取。
/// </summary>
public class ToolPurposeAuditTests
{
    // ---- AIAgent 循环（RegistryToolFunction → 六闸门） ----

    /// <summary>RegistryToolFunction：入参带 _purpose → 执行参数已剥离、Purpose 转存、日志仍记原始入参。</summary>
    [Fact]
    public async Task RegistryToolFunction_PurposeExtracted_LoggedVerbatim()
    {
        var store = new InMemorySessionStore();
        var bridge = new MafLoopBridge { Store = store, SessionId = "s-purpose" };

        ToolExecution? captured = null;
        var registry = new Mock<IToolRegistry>();
        registry.Setup(r => r.ExecuteAsync(It.IsAny<ToolExecution>(), It.IsAny<CancellationToken>()))
            .Returns<ToolExecution, CancellationToken>((e, _) =>
            {
                captured = e;
                return Task.FromResult(new ToolExecutionResult { Success = true, Result = "{\"ok\":true}" });
            });
        // universal_tool 预检走 GetTool：非万能工具返回任意实例即可（避免走 McpCenterUnavailable 分支）
        registry.Setup(r => r.GetTool(It.IsAny<string>())).Returns((IToolFunctionExtension?)null);

        var fn = new RegistryToolFunction(
            "read_file", "读文件",
            JsonSerializer.Deserialize<JsonElement>(ToolPurpose.InjectSchema("""{"type":"object","properties":{"path":{"type":"string"}}}""")),
            registry.Object, "s-purpose", bridge, "turn-1");

        var result = await fn.InvokeAsync(new AIFunctionArguments
        {
            ["path"] = "a.txt",
            [ToolPurpose.Key] = "读取配置内容",
        });

        Assert.NotNull(captured);
        Assert.Equal("读取配置内容", captured!.Purpose);
        // 执行参数已剥离 _purpose（目标工具不会收到该键，守卫不误报）
        using (var doc = JsonDocument.Parse(captured.ArgsJson))
        {
            Assert.Equal("a.txt", doc.RootElement.GetProperty("path").GetString());
            Assert.False(doc.RootElement.TryGetProperty(ToolPurpose.Key, out _));
        }

        // tool/call 日志保留原始入参（审计侧从原始入参提取目的，与执行解耦）
        var call = Assert.IsType<ToolCallEvent>(store.Replay("s-purpose").First(e => e.Type == "tool/call"));
        Assert.Contains(ToolPurpose.Key, call.ArgsJson);
        Assert.Contains("读取配置内容", call.ArgsJson);
    }

    // ---- 投影轨迹（tool/call + tool/result 配对 → purpose 字段） ----

    [Fact]
    public void Projection_TraceCarriesPurpose()
    {
        var store = new InMemorySessionStore();
        var ctx = new Context();
        ctx.Register<ISessionStore>(store);
        var projection = new AIAgentProjectionService(ctx);
        const string sid = "s-proj-purpose";

        store.Append(sid, new UserMessageEvent(0, sid, DateTimeOffset.Now, "干活", MessageSource.WebUi));
        store.Append(sid, new ToolCallEvent(0, sid, DateTimeOffset.Now, "c1", "read_file",
            """{"path":"a.txt","_purpose":"读取配置"}"""));
        store.Append(sid, new ToolResultEvent(0, sid, DateTimeOffset.Now, "c1", "read_file",
            """{"ok":true}""", ToolOutcome.Ok, 12));
        store.Append(sid, new AssistantMessageEvent(0, sid, DateTimeOffset.Now, "完成", null, null, "stop"));

        var traceJson = projection.BuildLastToolCallsJson(sid);
        Assert.NotNull(traceJson);

        var traces = JsonSerializer.Deserialize<List<ChatToolCallTrace>>(
            traceJson!, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
        var single = Assert.Single(traces);
        Assert.Equal("read_file", single.Name);
        Assert.Equal("读取配置", single.Purpose);
        Assert.True(single.Success);
    }

    [Fact]
    public void Projection_NoPurpose_TracePurposeNull()
    {
        var store = new InMemorySessionStore();
        var ctx = new Context();
        ctx.Register<ISessionStore>(store);
        var projection = new AIAgentProjectionService(ctx);
        const string sid = "s-proj-nopurpose";

        store.Append(sid, new ToolCallEvent(0, sid, DateTimeOffset.Now, "c1", "list_dir", """{"path":"."}"""));
        store.Append(sid, new ToolResultEvent(0, sid, DateTimeOffset.Now, "c1", "list_dir",
            """{"ok":true}""", ToolOutcome.Ok, 3));
        store.Append(sid, new AssistantMessageEvent(0, sid, DateTimeOffset.Now, "好", null, null, "stop"));

        var traces = JsonSerializer.Deserialize<List<ChatToolCallTrace>>(
            projection.BuildLastToolCallsJson(sid)!, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
        Assert.Null(Assert.Single(traces).Purpose);
    }

    // ---- universal_tool 网关 ----

    [Fact]
    public void ToolDefinition_DeclaresOptionalPurpose()
    {
        using var doc = JsonDocument.Parse(UniversalToolForwarder.ToolDefinitionJson);
        var purpose = doc.RootElement.GetProperty("inputSchema").GetProperty("properties").GetProperty(ToolPurpose.Key);
        Assert.Equal("string", purpose.GetProperty("type").GetString());
    }

    [Fact]
    public async Task Forward_TopLevelPurpose_NotFlaggedDropped_AndStripped()
    {
        var reg = MakeRegistry();
        const string result = """{"success":true}""";
        ToolExecution? captured = null;
        reg.Setup(r => r.ExecuteAsync(It.IsAny<ToolExecution>(), It.IsAny<CancellationToken>()))
            .Returns<ToolExecution, CancellationToken>((e, _) =>
            {
                captured = e;
                return Task.FromResult(new ToolExecutionResult { Success = true, Result = result });
            });

        var forwarder = CreateForwarder(MakeContext(reg));
        var resp = await forwarder.ForwardAsync(
            """{"tool":"time","parameters":{"format":"HH:mm"},"_purpose":"查当前时间"}""");

        Assert.False(resp.IsError);
        Assert.NotNull(captured);
        Assert.Equal("查当前时间", captured!.Purpose);
        Assert.Equal("""{"format":"HH:mm"}""", captured.ArgsJson);
        // 顶层 _purpose 属识别字段：不得进 dropped 告警
        Assert.DoesNotContain("warnings", resp.Text);
    }

    [Fact]
    public async Task Forward_NestedPurpose_StrippedBeforeGuard()
    {
        var reg = MakeRegistry();
        ToolExecution? captured = null;
        reg.Setup(r => r.ExecuteAsync(It.IsAny<ToolExecution>(), It.IsAny<CancellationToken>()))
            .Returns<ToolExecution, CancellationToken>((e, _) =>
            {
                captured = e;
                return Task.FromResult(new ToolExecutionResult { Success = true, Result = """{"success":true}""" });
            });

        var forwarder = CreateForwarder(MakeContext(reg));
        var resp = await forwarder.ForwardAsync(
            """{"tool":"time","parameters":{"format":"HH:mm","_purpose":"格式化输出"}}""");

        Assert.False(resp.IsError);
        Assert.Equal("格式化输出", captured!.Purpose);
        Assert.Equal("""{"format":"HH:mm"}""", captured.ArgsJson);
        // 嵌套 _purpose 已剥离：schema 守卫不得把它列为 dropped
        Assert.DoesNotContain("_purpose", resp.Text);
    }

    // ---- fixtures ----

    private static Mock<IToolRegistry> MakeRegistry()
    {
        var reg = new Mock<IToolRegistry>();
        var tool = new Mock<IToolFunctionExtension>();
        tool.SetupGet(t => t.Name).Returns("time");
        tool.SetupGet(t => t.Id).Returns("mcp-gw.time");
        reg.Setup(r => r.GetAllTools()).Returns([tool.Object]);
        reg.Setup(r => r.GetTool(It.IsAny<string>())).Returns(tool.Object);
        return reg;
    }

    private static UniversalToolForwarder CreateForwarder(IContext ctx)
    {
        // 与 UniversalToolForwarderTests 同款：真实 McpClientManager + 临时目录 store（无文件写入）
        var store = new ExternalServersStore(Path.Combine(Path.GetTempPath(), "mcpcenter-tests", Guid.NewGuid().ToString("N")));
        return new UniversalToolForwarder(ctx, new McpClientManager(store));
    }

    /// <summary>真实 Context + 注册 mock 注册表（UniversalToolForwarder 经 _ctx.Get&lt;IToolRegistry&gt;() 解析）。</summary>
    private static IContext MakeContext(Mock<IToolRegistry> registry)
    {
        var ctx = new Context();
        ctx.Register(registry.Object);
        return ctx;
    }
}
