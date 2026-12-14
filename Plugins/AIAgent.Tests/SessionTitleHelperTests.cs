using ForgeSelf.Api.Plugins.AIAgent.Services;
using Xunit;

namespace ForgeSelf.Api.Plugins.AIAgent.Tests;

public class SessionTitleHelperTests
{
    [Fact]
    public void TryDerive_折叠空白并按码点截到20_表情不被截半()
    {
        Assert.Equal("你好， 世界 ！", SessionTitleHelper.TryDerive("  你好，\n\n  世界\t！ "));
        Assert.Equal("修复登录按钮焦点", SessionTitleHelper.TryDerive("修复登录按钮焦点"));

        var rockets = string.Concat(Enumerable.Repeat("🚀", 25));
        var title = SessionTitleHelper.TryDerive(rockets);
        Assert.Equal(string.Concat(Enumerable.Repeat("🚀", 20)), title);
        Assert.Equal(20, title!.EnumerateRunes().Count());

        Assert.Null(SessionTitleHelper.TryDerive(null));
        Assert.Null(SessionTitleHelper.TryDerive("   \n\t "));
    }

    [Fact]
    public void Resolve_只覆盖占位标题()
    {
        Assert.Equal("帮我看一下部署日志", SessionTitleHelper.Resolve(SessionTitleHelper.DefaultTitle, "帮我看一下部署日志"));
        Assert.Equal("帮我看一下部署日志", SessionTitleHelper.Resolve("  ", "帮我看一下部署日志"));
        Assert.Null(SessionTitleHelper.Resolve("我的重构讨论", "帮我看一下部署日志"));
        Assert.Null(SessionTitleHelper.Resolve(SessionTitleHelper.DefaultTitle, "   "));
    }
}
