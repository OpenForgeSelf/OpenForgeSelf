using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.DesignSystemTests;

/// <summary>步骤 11：内置 AIAgent 工具作用域白名单——本插件 + memory-system + design-system + smart-terminal。</summary>
public class AIAgentToolScopeTests
{
    [Fact]
    public void 白名单_含本插件_记忆系统_设计系统_智能终端()
    {
        var ids = AIAgentService.ToolScopePluginIds("ai-agent");
        ids.Should().Contain("ai-agent");
        ids.Should().Contain("memory-system");
        ids.Should().Contain("design-system");
        ids.Should().Contain("smart-terminal");
    }

    [Fact]
    public void 白名单_消费方用大小写不敏感集合_数量固定()
    {
        var ids = AIAgentService.ToolScopePluginIds("x");
        ids.Count().Should().Be(4);
        // ResolveOwnToolDefinitions 用 OrdinalIgnoreCase HashSet 消费：大小写不影响命中
        var set = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        set.Contains("DESIGN-SYSTEM").Should().BeTrue();
        set.Contains("Memory-System").Should().BeTrue();
    }

    [Fact]
    public void 白名单_不含整个mcp中心插件()
    {
        var ids = AIAgentService.ToolScopePluginIds("ai-agent");
        ids.Should().NotContain("mcp-center");
    }

    [Fact]
    public void ResolveNames_默认含万能工具三件_不含终端命令()
    {
        var names = AgentDefaultToolScope.ResolveNames(null, "ai-agent");
        names.Should().Contain("list_files");
        names.Should().Contain("read_file");
        names.Should().Contain("write_file");
        foreach (var tool in AgentDefaultToolScope.UniversalTools)
            names.Should().Contain(tool);
        names.Should().NotContain("run_terminal_command");
        names.Should().NotContain("calculate");
        names.Should().NotContain("get_current_time");
    }
}
