using ForgeSelf.Api.Plugins.AgentHub.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.AgentHub;

/// <summary>
/// 与 AIAgent 同规则的纯函数。AgentHub 会话没有标题列，此处只锁规则，不接落库。
/// </summary>
public class SessionTitleHelperTests
{
    [Fact]
    public void Resolve_只覆盖占位标题且按码点截到20()
    {
        Assert.Equal("你好， 世界 ！", SessionTitleHelper.TryDerive("  你好，\n\n  世界\t！ "));
        var rockets = string.Concat(Enumerable.Repeat("🚀", 25));
        Assert.Equal(string.Concat(Enumerable.Repeat("🚀", 20)), SessionTitleHelper.TryDerive(rockets));
        Assert.Equal("帮我看一下部署日志", SessionTitleHelper.Resolve("新会话", "帮我看一下部署日志"));
        Assert.Null(SessionTitleHelper.Resolve("我的重构讨论", "帮我看一下部署日志"));
        Assert.Null(SessionTitleHelper.Resolve("新会话", "   "));
    }
}
