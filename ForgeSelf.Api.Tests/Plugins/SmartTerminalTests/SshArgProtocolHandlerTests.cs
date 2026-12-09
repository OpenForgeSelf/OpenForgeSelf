using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.SmartTerminalTests;

public class SshArgProtocolHandlerTests
{
    private static readonly SshArgProtocolHandler Handler = new();

    [Fact]
    public void CanHandle_SecureCRT形态_命中()
    {
        Assert.True(Handler.CanHandle(["/ARG", "uuid=1", "/T", "/ssh2", "host", "/L", "user", "/PASSWORD", "pwd", "/p", "2222"]));
    }

    [Fact]
    public void CanHandle_SSH_URL形态_命中()
    {
        Assert.True(Handler.CanHandle(["-url", "ssh://user:pwd@host:22", "-newtab", "title"]));
    }

    [Fact]
    public void CanHandle_无关键参数_不命中()
    {
        Assert.False(Handler.CanHandle(["--console"]));
        Assert.False(Handler.CanHandle([]));
    }

    [Fact]
    public void Parse_SecureCRT_全字段()
    {
        var parsed = SshArgProtocolHandler.Parse(
            ["/ARG", "uuid=abc", "/T", "/ssh2", "myhost", "/L", "alice", "/PASSWORD", "s3cret", "/p", "2222"]);

        Assert.NotNull(parsed);
        Assert.Equal("myhost", parsed.Host);
        Assert.Equal("alice", parsed.User);
        Assert.Equal("s3cret", parsed.Password);
        Assert.Equal(2222, parsed.Port);
        Assert.Equal("uuid=abc", parsed.Extra);
    }

    [Fact]
    public void Parse_SecureCRT_端口缺省22_孤立token兜底主机()
    {
        var parsed = SshArgProtocolHandler.Parse(["/T", "/ssh2", "alonehost", "/L", "bob", "/PASSWORD", "pwd"]);
        Assert.NotNull(parsed);
        Assert.Equal("alonehost", parsed.Host);
        Assert.Equal(22, parsed.Port);
    }

    [Fact]
    public void Parse_SSH_URL_转义引号口令_还原()
    {
        var parsed = SshArgProtocolHandler.Parse(["-url", "ssh://alice:%22p%3Aw%22@myhost:2022", "-newtab", "我的会话"]);
        Assert.NotNull(parsed);
        Assert.Equal("alice", parsed.User);
        Assert.Equal("p:w", parsed.Password);
        Assert.Equal("myhost", parsed.Host);
        Assert.Equal(2022, parsed.Port);
        Assert.Equal("我的会话", parsed.Title);
    }

    [Fact]
    public void Parse_SSH_URL_直引号口令_去外层引号()
    {
        var parsed = SshArgProtocolHandler.Parse(["-url", "ssh://alice:\"plain\"@myhost"]);
        Assert.NotNull(parsed);
        Assert.Equal("plain", parsed.Password);
        Assert.Equal(22, parsed.Port);
    }

    [Fact]
    public void Parse_SSH_URL_端口非法_兜底22()
    {
        var parsed = SshArgProtocolHandler.Parse(["-url", "ssh://alice:pwd@myhost:0"]);
        Assert.NotNull(parsed);
        Assert.Equal(22, parsed.Port);
    }

    [Fact]
    public void Parse_SecureCRT_宿主控制参数不误当主机()
    {
        // 冷启动带 --plugins-dir <path> 时，该宿主参数不得被兜底规则认作主机（实机回归）。
        var parsed = SshArgProtocolHandler.Parse([
            "--plugins-dir", "./Plugins", "/ARG", "uuid=x", "/T", "/ssh2", "realhost", "/L", "root", "/PASSWORD", "pwd", "/p", "2222",
        ]);
        Assert.NotNull(parsed);
        Assert.Equal("realhost", parsed.Host);
        Assert.Equal(2222, parsed.Port);
        Assert.Equal("root", parsed.User);
    }

}
