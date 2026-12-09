using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Services.Protocol;

/// <summary>
/// 处理器端到端单测：只放在 Api.Tests（SmartTerminal.Tests 不引用 Moq）。
/// </summary>
public class SshArgProtocolHandlerIntegrationTests
{
    [Fact]
    public async Task HandleAsync_建会话并入收件箱_口令不落日志与收件箱()
    {
        TerminalOpenInbox.Clear();
        CreateSessionRequest? captured = null;
        String? capturedSource = null;
        var v2 = new Mock<ISmartTerminalV2>();
        v2.Setup(x => x.OpenSession(It.IsAny<CreateSessionRequest>(), It.IsAny<String>(), It.IsAny<Boolean>()))
          .Callback<CreateSessionRequest, String, Boolean>((req, source, _) => { captured = req; capturedSource = source; })
          .Returns(new SessionDto { SessionId = "s-abc123" });

        var services = new ServiceCollection();
        services.AddSingleton(v2.Object);
        using var provider = services.BuildServiceProvider();

        var handler = new SshArgProtocolHandler();
        var result = await handler.HandleAsync(new ArgProtocolRequest
        {
            Args = ["-url", "ssh://alice:%22s3cret%22@myhost:2222", "-newtab", "标题"],
            Source = "launch",
            Services = provider
        });

        Assert.True(result.Handled);
        Assert.Equal("s-abc123", result.SessionId);
        Assert.Equal("/smart-terminal", result.Route);
        Assert.Null(result.Query);
        Assert.NotNull(captured);
        Assert.Equal("myhost", captured!.Host);
        Assert.Equal(2222, captured.Port);
        Assert.Equal("s3cret", captured.Password);
        Assert.Equal("arg-protocol", capturedSource);

        var notices = TerminalOpenInbox.Drain();
        var notice = Assert.Single(notices);
        Assert.Equal("s-abc123", notice.SessionId);
        Assert.DoesNotContain("s3cret", notice.Query ?? "");
        TerminalOpenInbox.Clear();
    }

    [Fact]
    public async Task HandleAsync_无会话服务_返回未命中()
    {
        var handler = new SshArgProtocolHandler();
        var result = await handler.HandleAsync(new ArgProtocolRequest
        {
            Args = ["/T", "/ssh2", "host", "/L", "user", "/PASSWORD", "pwd"],
            Services = new ServiceCollection().BuildServiceProvider()
        });
        Assert.False(result.Handled);
        Assert.Equal(handler.Id, result.HandlerId);
    }
}
