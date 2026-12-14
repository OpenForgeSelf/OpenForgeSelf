using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AIAgent.Entities;
using ForgeSelf.Api.Plugins.AIAgent.MafLoop;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using ForgeSelf.Api.Plugins.AIAgent.Services.ToolFunctions;
using ForgeSelf.Api.Services;
using ForgeSelf.Api.Tests.Plugins.AIAgent;
using Moq;
using Xunit;
using Script = ForgeSelf.Api.Tests.Plugins.AIAgent.Script;

namespace ForgeSelf.Api.Tests.Plugins.AIAgent;

/// <summary>
/// 规划出口必须收下模型实际提交的计划，并且规划回合不得挂宿主工具。
/// 2026-12-14 实机：qwen 把 steps 编成 JSON 字符串、且没有 plan 包裹，解析失败后回退；
/// 空白名单又让 list_files 先执行，占掉规划步数。
/// </summary>
[Collection("XCode")]
public class PlanGeneratorSubmitShapeTests
{
    /// <summary>实机 ArgsJson 的形状：扁平 goal + steps 字符串 + _purpose，没有 plan 对象。</summary>
    private const string FlatStringifiedSteps = """
        {"goal":"修复按钮文字","steps":"[{\"id\":\"s1\",\"name\":\"侦察定位\",\"objective\":\"定位按钮\",\"expectedOutput\":\"定位报告\",\"allowedTools\":[\"list_files\"],\"mandatory\":true},{\"id\":\"s2\",\"name\":\"实施修复\",\"objective\":\"改样式\",\"expectedOutput\":\"写入回执\"}]","_purpose":"提交计划"}
        """;

    private const string FlatStepsArray = """
        {"goal":"整理目录","steps":[{"name":"列出文件","objective":"列出","expectedOutput":"清单"},{"id":"s2","name":"汇总","objective":"汇总","expectedOutput":"摘要"}]}
        """;

    [Fact]
    public async Task SubmitPlan_FlatGoalAndStringifiedSteps_IsAccepted()
    {
        var captured = new List<AgentOptions>();
        var (planner, _) = NewPlanner(FlatStringifiedSteps, captured);

        var plan = await planner.GeneratePlanAsync(NewRun(), 0, null, CancellationToken.None);

        Assert.Equal("修复按钮文字", plan.Goal);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal("s1", plan.Steps[0].Id);
        Assert.Equal("侦察定位", plan.Steps[0].Name);
        Assert.Equal("定位按钮", plan.Steps[0].Objective);
        Assert.Equal(new[] { "list_files" }, plan.Steps[0].AllowedTools);
        Assert.True(plan.Steps[0].Mandatory);
        Assert.NotEqual("完成整体任务", plan.Steps[0].Name);

        var options = Assert.Single(captured);
        Assert.Equal(new[] { "submit_plan" }, options.ToolAllowlist);
    }

    [Fact]
    public async Task SubmitPlan_FlatStepsArrayWithoutPlanWrapper_FillsMissingIds()
    {
        var (planner, _) = NewPlanner(FlatStepsArray, captured: null);

        var plan = await planner.GeneratePlanAsync(NewRun(), 0, null, CancellationToken.None);

        Assert.Equal("整理目录", plan.Goal);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal("s1", plan.Steps[0].Id);
        Assert.Equal("s2", plan.Steps[1].Id);
        Assert.NotEqual("完成整体任务", plan.Steps[0].Name);
    }

    private static (PlanGeneratorService Planner, InMemorySessionStore Store) NewPlanner(
        string submitArgs, List<AgentOptions>? captured)
    {
        var store = new InMemorySessionStore();
        var inbox = new InMemoryInbox();
        var provider = new ScriptedProvider();
        provider.Enqueue(Script.ToolCall("c1", "submit_plan", submitArgs));

        var ai = new Mock<IAIAgentService>();
        ai.Setup(m => m.CreateAgent(It.IsAny<string>(), It.IsAny<AgentOptions>()))
            .Returns((string sid, AgentOptions options) =>
            {
                captured?.Add(options);
                return new MafTaskLoopAgent(sid, options, new AgentTurnRuntime
                {
                    Store = store,
                    Provider = provider,
                    ModelId = "fake-model",
                    ToolExecutor = new FakeToolRegistry(),
                    SystemPrompt = null,
                    ToolDefinitions = null,
                    Events = null,
                    Inbox = inbox
                });
            });

        var planner = new PlanGeneratorService(
            ai.Object,
            new RunFlowToolSet("aiagent"),
            inbox: inbox);
        return (planner, store);
    }

    private static AgentRun NewRun()
        => new() { AgentId = "agent.generalist", TaskInput = "修复按钮文字", Id = 7 };
}
