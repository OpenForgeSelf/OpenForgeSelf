using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Core;
using ForgeSelf.Api.Plugins.McpCenter.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.McpCenterTests;

/// <summary>
/// McpCenter 可观测性单元测试（v2.10.0，面板 #100/#103/#104）：
/// ① #100 相近名提示——ToolNameSimilarity 编辑距离 top-1（含漏 mcp. 前缀的末段距离场景）；
/// ② #103 AC1 统一信封——unknown tool / 自引用 / 坏入参路径 code+details 四键齐；
/// ③ #103 AC3 静默丢弃告警——ToolParamGuard 守卫 + 转发器 warnings 注入；
/// ④ #104 熔断——状态机全迁移（时间注入，零 sleep 确定性）。
/// </summary>
public class McpCenterObservabilityTests
{
    private const string PluginId = "McpGateway";

    // ------------------------------------------------------------------
    // #100 AC2：ToolNameSimilarity（编辑距离 top-1，末段距离兜底）
    // ------------------------------------------------------------------

    [Fact]
    public void Distance_BareNameVsPrefixedFullName_LastSegmentMatchWins()
    {
        // 面板实例锚点：模型常见笔误漏 mcp.<id>. 前缀——末段距离 0 必须命中
        Assert.Equal(0, ToolNameSimilarity.Distance("stardust_node_detail", "mcp.stardust.stardust_node_detail"));
    }

    [Fact]
    public void Distance_CaseInsensitive()
    {
        Assert.Equal(0, ToolNameSimilarity.Distance("ReadFile", "readfile"));
        Assert.Equal(0, ToolNameSimilarity.Distance("MCP.STARDUST.Search", "mcp.stardust.search"));
    }

    [Fact]
    public void FindClosest_ReturnsTop1_ByDistance()
    {
        var match = ToolNameSimilarity.FindClosest("tim", new[] { "time", "calculate", "read_file" });
        Assert.NotNull(match);
        Assert.Equal("time", match!.Name);
        Assert.Equal(1, match.Distance);
    }

    [Fact]
    public void FindClosest_OverThreshold_ReturnsNull()
    {
        var match = ToolNameSimilarity.FindClosest("zzzzzzzzzz", new[] { "time", "calculate", "read_file" });
        Assert.Null(match);
    }

    [Fact]
    public void FindClosest_EqualDistance_TieBreaksAlphabetically()
    {
        // "cat" → "can"/"car" 均 1：确定性排序取候选名升序
        var match = ToolNameSimilarity.FindClosest("cat", new[] { "car", "can" });
        Assert.NotNull(match);
        Assert.Equal("can", match!.Name);
    }

    [Fact]
    public void FindClosest_EmptyCandidates_ReturnsNull()
    {
        Assert.Null(ToolNameSimilarity.FindClosest("time", Array.Empty<string>()));
    }

    // ------------------------------------------------------------------
    // #103 AC3：ToolParamGuard（保守守卫——宁漏报不误报）
    // ------------------------------------------------------------------

    [Fact]
    public void ParamGuard_UndeclaredTopLevelKey_Detected()
    {
        const string schema = """{"type":"object","properties":{"format":{"type":"string"}},"additionalProperties":false}""";
        var p = JsonDocument.Parse("""{"format":"HH:mm","bogus":1}""").RootElement;
        var undeclared = ToolParamGuard.FindUndeclaredParameters(schema, p);
        Assert.Equal(new[] { "bogus" }, undeclared);
    }

    [Fact]
    public void ParamGuard_DeclaredKeys_NotFlagged()
    {
        const string schema = """{"type":"object","properties":{"format":{"type":"string"},"tz":{"type":"string"}}}""";
        var p = JsonDocument.Parse("""{"format":"HH:mm","tz":"Asia/Shanghai"}""").RootElement;
        Assert.Empty(ToolParamGuard.FindUndeclaredParameters(schema, p));
    }

    [Fact]
    public void ParamGuard_NoSchema_ReturnsEmpty() // schema 缺失不判（宁漏报不误报）
        => Assert.Empty(ToolParamGuard.FindUndeclaredParameters(null, JsonDocument.Parse("""{"x":1}""").RootElement));

    [Fact]
    public void ParamGuard_BadSchema_ReturnsEmpty()
        => Assert.Empty(ToolParamGuard.FindUndeclaredParameters("not-json{", JsonDocument.Parse("""{"x":1}""").RootElement));

    [Fact]
    public void ParamGuard_AdditionalPropertiesTrue_ReturnsEmpty()
    {
        const string schema = """{"type":"object","properties":{},"additionalProperties":true}""";
        var p = JsonDocument.Parse("""{"anything":1}""").RootElement;
        Assert.Empty(ToolParamGuard.FindUndeclaredParameters(schema, p));
    }

    // ------------------------------------------------------------------
    // #104：McpCircuitBreaker 状态机（时间注入，零 sleep）
    // ------------------------------------------------------------------

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static McpCircuitBreaker NewBreaker(int threshold = 3, int cooldown = 30) =>
        new(new McpBreakerOptions { FailureThreshold = threshold, CooldownSeconds = cooldown }, "srv-a");

    [Fact]
    public void Breaker_ClosedByDefault_AllowsCalls()
    {
        var b = NewBreaker();
        Assert.True(b.TryAcquire(T0, out var blocked));
        Assert.Null(blocked);
        Assert.Equal(McpBreakerState.Closed, b.Snapshot(T0).State);
    }

    [Fact]
    public void Breaker_FailuresBelowThreshold_StaysClosed()
    {
        var b = NewBreaker(threshold: 3);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        var snap = b.Snapshot(T0);
        Assert.Equal(McpBreakerState.Closed, snap.State);
        Assert.Equal(2, snap.ConsecutiveFailures);
        Assert.True(b.TryAcquire(T0, out _));
    }

    [Fact]
    public void Breaker_FailureThresholdReached_OpensAndFastFails_WithCooldownRemaining()
    {
        var b = NewBreaker(threshold: 3, cooldown: 30);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        b.RecordFailure(T0, "e3");

        var snap = b.Snapshot(T0);
        Assert.Equal(McpBreakerState.Open, snap.State);
        Assert.Equal(3, snap.ConsecutiveFailures);
        Assert.Equal(30, snap.CooldownRemainingSeconds);
        Assert.Equal("e3", snap.LastError);

        Assert.False(b.TryAcquire(T0, out var blocked));
        Assert.NotNull(blocked);
        Assert.Equal(McpBreakerState.Open, blocked!.State);
        Assert.Equal(30, blocked.CooldownRemainingSeconds);
    }

    [Fact]
    public void Breaker_SuccessResetsConsecutiveFailureCount()
    {
        var b = NewBreaker(threshold: 3);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        b.RecordSuccess(T0);
        b.RecordFailure(T0, "e1");
        Assert.Equal(1, b.Snapshot(T0).ConsecutiveFailures);
        Assert.Equal(McpBreakerState.Closed, b.Snapshot(T0).State);
    }

    [Fact]
    public void Breaker_CooldownElapsed_HalfOpenProbe_AllowedOnce()
    {
        var b = NewBreaker(threshold: 2, cooldown: 30);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        Assert.Equal(McpBreakerState.Open, b.Snapshot(T0).State);

        // 冷却未到：仍拒绝
        Assert.False(b.TryAcquire(T0.AddSeconds(29), out _));
        // 冷却结束：放行唯一探测
        Assert.True(b.TryAcquire(T0.AddSeconds(30), out var blocked1));
        Assert.Null(blocked1);
        // 半开探测占用中：第二个并发调用被拒
        Assert.False(b.TryAcquire(T0.AddSeconds(31), out _));
    }

    [Fact]
    public void Breaker_HalfOpenProbeSuccess_Closes()
    {
        var b = NewBreaker(threshold: 2, cooldown: 30);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        Assert.True(b.TryAcquire(T0.AddSeconds(30), out _)); // 半开探测放行
        b.RecordSuccess(T0.AddSeconds(30));
        var snap = b.Snapshot(T0.AddSeconds(30));
        Assert.Equal(McpBreakerState.Closed, snap.State);
        Assert.Equal(0, snap.ConsecutiveFailures);
        Assert.True(b.TryAcquire(T0.AddSeconds(31), out _));
    }

    [Fact]
    public void Breaker_HalfOpenProbeFailure_Reopens()
    {
        var b = NewBreaker(threshold: 2, cooldown: 30);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        Assert.True(b.TryAcquire(T0.AddSeconds(30), out _)); // 半开探测放行
        b.RecordFailure(T0.AddSeconds(30), "probe-failed");
        Assert.Equal(McpBreakerState.Open, b.Snapshot(T0.AddSeconds(30)).State);
        Assert.False(b.TryAcquire(T0.AddSeconds(31), out _)); // 重新计冷却，立即拒绝
    }

    [Fact]
    public void Breaker_Reset_ClosesAndClears()
    {
        var b = NewBreaker(threshold: 2);
        b.RecordFailure(T0, "e1");
        b.RecordFailure(T0, "e2");
        Assert.Equal(McpBreakerState.Open, b.Snapshot(T0).State);
        b.Reset();
        var snap = b.Snapshot(T0);
        Assert.Equal(McpBreakerState.Closed, snap.State);
        Assert.Equal(0, snap.ConsecutiveFailures);
        Assert.True(b.TryAcquire(T0, out _));
    }

    [Fact]
    public void BreakerOptions_Normalize_NullOrInvalid_FallsBackToDefaults()
    {
        var n = McpBreakerOptions.Normalize(null);
        Assert.Equal(McpBreakerOptions.DefaultFailureThreshold, n.FailureThreshold);
        Assert.Equal(McpBreakerOptions.DefaultCooldownSeconds, n.CooldownSeconds);

        var clamped = McpBreakerOptions.Normalize(new McpBreakerOptions { FailureThreshold = 0, CooldownSeconds = -5 });
        Assert.Equal(McpBreakerOptions.MinFailureThreshold, clamped.FailureThreshold);
        Assert.Equal(McpBreakerOptions.MinCooldownSeconds, clamped.CooldownSeconds);
    }

    // ------------------------------------------------------------------
    // #103 AC1 + #100 AC2：转发器统一信封集成（Moq 假注册表，同 ForwarderTests 样式）
    // ------------------------------------------------------------------

    private static IToolFunctionExtension FakeTool(string name, string? schema = null)
    {
        var mock = new Moq.Mock<IToolFunctionExtension>();
        mock.SetupGet(t => t.Name).Returns(name);
        mock.SetupGet(t => t.Id).Returns($"{PluginId}.{name}");
        mock.SetupGet(t => t.ParametersJsonSchema).Returns(schema!);
        return mock.Object;
    }

    private static UniversalToolForwarder CreateForwarder(Moq.Mock<IToolRegistry> reg)
    {
        var ctx = new Moq.Mock<IContext>();
        ctx.Setup(c => c.Get<IToolRegistry>()).Returns(reg.Object);
        var store = new ExternalServersStore(Path.Combine(Path.GetTempPath(), "mcpcenter-tests", Guid.NewGuid().ToString("N")));
        return new UniversalToolForwarder(ctx.Object, new McpClientManager(store));
    }

    [Fact]
    public async Task Forward_UnknownTool_EnvelopeHasCodeAndClosestSuggestion()
    {
        // #100 AC2：unknown tool → code=TOOL_NOT_FOUND + details.closest 最相近注册名
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools())
           .Returns(new[] { FakeTool("time"), FakeTool("calculate"), FakeTool("read_file") });
        reg.Setup(r => r.GetTool(It.IsAny<string>())).Returns<string?>(_ => null);

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("""{"tool":"tim","parameters":{}}""");

        Assert.True(result.IsError);
        using var doc = JsonDocument.Parse(result.Text);
        var root = doc.RootElement;
        Assert.False(root.GetProperty("success").GetBoolean());
        Assert.Equal(McpErrorCodes.ToolNotFound, root.GetProperty("code").GetString());
        Assert.Equal("time", root.GetProperty("details").GetProperty("closest").GetString());
        Assert.Equal(1, root.GetProperty("details").GetProperty("closestDistance").GetInt32());
        Assert.Contains("time", root.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Forward_SelfReference_EnvelopeHasStableCode()
    {
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools()).Returns(new[] { FakeTool("time") });
        reg.Setup(r => r.GetTool(It.IsAny<string>())).Returns<string?>(_ => null);

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("""{"tool":"universal_tool","parameters":{"tool":"time"}}""");

        Assert.True(result.IsError);
        using var doc = JsonDocument.Parse(result.Text);
        Assert.Equal(McpErrorCodes.SelfReference, doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Forward_InvalidInput_MissingTool_EnvelopeHasStableCode()
    {
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools()).Returns(new[] { FakeTool("time") });

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("""{"parameters":{"x":1}}""");

        Assert.True(result.IsError);
        using var doc = JsonDocument.Parse(result.Text);
        Assert.Equal(McpErrorCodes.InvalidInput, doc.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Forward_EnvelopeAlwaysCarriesFourKeys()
    {
        // #103 AC1：所有错误路径 success/error/code/details 四键恒齐
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools()).Returns(new[] { FakeTool("time") });
        reg.Setup(r => r.GetTool(It.IsAny<string>())).Returns<string?>(_ => null);

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("this is not json at all");

        Assert.True(result.IsError);
        using var doc = JsonDocument.Parse(result.Text);
        foreach (var key in new[] { "success", "error", "code", "details" })
        {
            Assert.True(doc.RootElement.TryGetProperty(key, out _), $"信封缺键: {key}");
        }
    }

    [Fact]
    public async Task Forward_UndeclaredParams_SuccessPayloadCarriesWarning()
    {
        // #103 AC3：参数被忽略不再静默——成功负载注入 warnings 告警
        const string schema = """{"type":"object","properties":{"format":{"type":"string"}},"additionalProperties":false}""";
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools()).Returns(new[] { FakeTool("time", schema) });
        reg.Setup(r => r.GetTool("time")).Returns(FakeTool("time", schema));
        reg.Setup(r => r.ExecuteAsync(It.IsAny<ToolExecution>(), It.IsAny<CancellationToken>()))
           .ReturnsAsync(new ToolExecutionResult { Success = true, Result = """{"time":"12:00"}""" });

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("""{"tool":"time","parameters":{"format":"HH:mm","bogus":1}}""");

        Assert.False(result.IsError);
        using var doc = JsonDocument.Parse(result.Text);
        var warnings = doc.RootElement.GetProperty("warnings");
        Assert.Equal(1, warnings.GetArrayLength());
        Assert.Contains("bogus", warnings[0].GetString());
        Assert.Equal("12:00", doc.RootElement.GetProperty("time").GetString()); // 原负载字段保留
    }

    [Fact]
    public async Task Forward_DeclaredParams_NoWarningInjected()
    {
        const string schema = """{"type":"object","properties":{"format":{"type":"string"}},"additionalProperties":false}""";
        var reg = new Moq.Mock<IToolRegistry>();
        reg.Setup(r => r.GetAllTools()).Returns(new[] { FakeTool("time", schema) });
        reg.Setup(r => r.GetTool("time")).Returns(FakeTool("time", schema));
        reg.Setup(r => r.ExecuteAsync(It.IsAny<ToolExecution>(), It.IsAny<CancellationToken>()))
           .ReturnsAsync(new ToolExecutionResult { Success = true, Result = """{"time":"12:00"}""" });

        var forwarder = CreateForwarder(reg);
        var result = await forwarder.ForwardAsync("""{"tool":"time","parameters":{"format":"HH:mm"}}""");

        Assert.False(result.IsError);
        Assert.Equal("""{"time":"12:00"}""", result.Text); // 无告警逐字透传（既有契约不破）
    }
}
