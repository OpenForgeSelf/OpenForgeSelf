using ForgeSelf.Abstractions;
using ForgeSelf.Api.Services.Protocol;
using ForgeSelf.Api.Services.Terminal;
using Xunit;

namespace ForgeSelf.Api.Tests.Services.Protocol;

public class ArgProtocolRegistryTests
{
    private sealed class StubHandler : IArgProtocolHandler
    {
        private readonly Func<IReadOnlyList<String>, Boolean> _can;
        private readonly Func<ArgProtocolResult>? _run;
        public String Id { get; }
        public Int32 Order { get; }
        public Int32 Calls;
        public String? SeenSource;

        public StubHandler(String id, Int32 order, Func<IReadOnlyList<String>, Boolean> can, Func<ArgProtocolResult>? run = null)
        {
            Id = id; Order = order; _can = can; _run = run;
        }

        public Boolean CanHandle(IReadOnlyList<String> args) => _can(args);

        public Task<ArgProtocolResult> HandleAsync(ArgProtocolRequest request, CancellationToken ct = default)
        {
            Calls++;
            SeenSource = request.Source;
            return Task.FromResult(_run?.Invoke() ?? new ArgProtocolResult { Handled = true, HandlerId = Id, Route = "/stub" });
        }
    }

    [Fact]
    public void Register_同Id重复注册_幂等()
    {
        var registry = new ArgProtocolRegistry();
        registry.Register(new StubHandler("dup", 1, _ => true));
        registry.Register(new StubHandler("dup", 2, _ => true));
        Assert.Single(registry.Handlers);
    }

    [Fact]
    public void Handlers_按Order排序()
    {
        var registry = new ArgProtocolRegistry();
        registry.Register(new StubHandler("b", 20, _ => true));
        registry.Register(new StubHandler("a", 10, _ => true));
        Assert.Equal(new[] { "a", "b" }, registry.Handlers.Select(h => h.Id));
    }

    [Fact]
    public async Task DispatchAsync_首个命中即短路()
    {
        var first = new StubHandler("first", 1, _ => true);
        var second = new StubHandler("second", 2, _ => true);
        var registry = new ArgProtocolRegistry();
        registry.Register(first);
        registry.Register(second);

        var result = await registry.DispatchAsync(new ArgProtocolRequest { Args = ["x"], Source = "launch" });

        Assert.True(result.Handled);
        Assert.Equal("first", result.HandlerId);
        Assert.Equal(1, first.Calls);
        Assert.Equal(0, second.Calls);
    }

    [Fact]
    public async Task DispatchAsync_单处理器异常_继续下一个()
    {
        var boom = new StubHandler("boom", 1, _ => true,
            () => throw new InvalidOperationException("模拟缺陷"));
        var good = new StubHandler("good", 2, _ => true);
        var registry = new ArgProtocolRegistry();
        registry.Register(boom);
        registry.Register(good);

        var result = await registry.DispatchAsync(new ArgProtocolRequest { Args = ["x"] });

        Assert.True(result.Handled);
        Assert.Equal("good", result.HandlerId);
        Assert.Equal(1, good.Calls);
    }

    [Fact]
    public async Task DispatchAsync_未命中_返回Unhandled()
    {
        var registry = new ArgProtocolRegistry();
        registry.Register(new StubHandler("stub", 1, _ => false));
        var result = await registry.DispatchAsync(new ArgProtocolRequest { Args = ["unknown"] });
        Assert.False(result.Handled);
    }

    [Theory]
    [InlineData(new[] { "/T", "/ssh2", "host" }, true)]
    [InlineData(new[] { "-url", "ssh://u:p@h:22" }, true)]
    [InlineData(new[] { "--console" }, false)]
    [InlineData(new[] { "--instance-id=abc" }, false)]
    [InlineData(new[] { "install" }, false)]
    [InlineData(new string[0], false)]
    public void HasForwardableArgs_只转交非宿主控制参数(String[] args, Boolean expected)
    {
        Assert.Equal(expected, TerminalLaunchBootstrap.HasForwardableArgs(args));
    }
}
