using FluentAssertions;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using ForgeSelf.Core;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.SmartTerminalTests;

/// <summary>
/// 热重载后宿主容器没有新程序集的 ISmartTerminalV2，四个 st_* 工具仍须解析到当前插件实例。
/// 复现原文：No service for type 'ForgeSelf.Api.Plugins.SmartTerminal.Services.ISmartTerminalV2' has been registered.
/// </summary>
public class SmartTerminalToolResolveAfterReloadTests
{
    private const string Missing =
        "No service for type 'ForgeSelf.Api.Plugins.SmartTerminal.Services.ISmartTerminalV2' has been registered.";

    private sealed class LiveDirectory : IPluginServiceDirectory
    {
        public LiveDirectory(ISmartTerminalV2 v2, ITerminalSessionService legacy)
        {
            V2 = v2;
            Legacy = legacy;
        }

        public ISmartTerminalV2 V2 { get; }
        public ITerminalSessionService Legacy { get; }

        public object? Resolve(Type serviceType)
        {
            if (serviceType == typeof(ISmartTerminalV2)) return V2;
            if (serviceType == typeof(ITerminalSessionService)) return Legacy;
            return null;
        }
    }

    [Fact]
    public async Task 宿主没有新类型身份时_四个工具仍解析到当前插件实例()
    {
        var v2 = new Mock<ISmartTerminalV2>();
        v2.Setup(s => s.ListOpenSessions()).Returns(new[]
        {
            new SessionDto { Id = "p1617dc1332", SessionId = "p1617dc1332" }
        });
        v2.Setup(s => s.SubmitCommand("p1617dc1332", It.IsAny<SubmitCommandRequest>(), "agent"))
            .Returns(new SubmitCommandResponse { Status = "done", Decision = "allow" });
        v2.Setup(s => s.ListBlocks("p1617dc1332", 0))
            .Returns(new BlockListDto { Status = "open", Items = new[] { new BlockDto { Output = "pwsh" } } });
        var legacy = new Mock<ITerminalSessionService>();
        var directory = new LiveDirectory(v2.Object, legacy.Object);

        // 宿主容器只有实时目录，没有 ISmartTerminalV2 转发——热重载后的新 Type 就是这个形状。
        using var host = new ServiceCollection()
            .AddSingleton<IPluginServiceDirectory>(directory)
            .BuildServiceProvider();
        using var root = new Context();
        root.Register(typeof(IServiceProvider), host);

        var list = await new StListSessionsToolFunction("smart-terminal", root).ExecuteAsync("{}");
        var run = await new StRunCommandToolFunction("smart-terminal", root).ExecuteAsync(
            """{"sessionId":"p1617dc1332","command":"Get-Location"}""");
        var output = await new StGetOutputToolFunction("smart-terminal", root).ExecuteAsync(
            """{"sessionId":"p1617dc1332"}""");
        var mode = await new StSetPermissionModeToolFunction("smart-terminal", root).ExecuteAsync(
            """{"mode":"Auto"}""");

        list.Should().Contain("p1617dc1332").And.NotContain(Missing);
        run.Should().Contain("done").And.NotContain("has not been registered");
        output.Should().Contain("pwsh").And.NotContain("has not been registered");
        mode.Should().Contain("Auto").And.NotContain("has not been registered");
        legacy.Verify(s => s.SetGlobalPermissionMode(PermissionMode.Auto), Times.Once);
    }

    [Fact]
    public async Task 没有实时目录时_列表工具抛出未注册原文()
    {
        using var host = new ServiceCollection().BuildServiceProvider();
        using var root = new Context();
        root.Register(typeof(IServiceProvider), host);

        var act = () => new StListSessionsToolFunction("smart-terminal", root).ExecuteAsync("{}");

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(Missing);
    }
}
