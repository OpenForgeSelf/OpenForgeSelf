using FluentAssertions;
using ForgeSelf.Api.Plugins.AgentHub.Models;
using ForgeSelf.Api.Plugins.AgentHub.Profiles;
using ForgeSelf.Api.Plugins.AgentHub.Services;
using Xunit;
using TaskStatus = ForgeSelf.Api.Plugins.AgentHub.Services.TaskStatus;

namespace ForgeSelf.Api.Tests.Plugins.AgentHub;

/// <summary>P2：DelegationRuntime 按 AccessPoint.Transport 选路（Cli|Oar）。</summary>
[Collection("XCode")]
public class AgentHubTransportRoutingTests : IClassFixture<XCodeTestFixture>
{
    public AgentHubTransportRoutingTests(XCodeTestFixture fixture) => _ = fixture;

    [Fact]
    public async Task Transport为Oar时_走Oar替身不走Cli()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var broker = new PermissionBroker(registry);

        var cli = new RecordingTransport("Cli");
        var oar = new RecordingTransport("Oar");
        var transports = new AgentTransportRegistry();
        transports.Register(cli);
        transports.Register(oar);

        var runtime = new DelegationRuntime(registry, loader, broker, transports);

        // 清理同 vendor
        foreach (var a in registry.List().Where(a => a.Vendor == "route-oar").ToList())
            registry.Delete(a.Id);

        var agent = registry.Create(new AgentSaveRequest
        {
            Name = "route-" + Guid.NewGuid().ToString("N")[..8],
            Vendor = "route-oar",
            Enabled = true,
            DefaultCwd = Path.GetTempPath(),
            AccessPoints =
            [
                new AgentAccessPointSaveRequest
                {
                    Mode = "Sessionful",
                    Transport = "Oar",
                    RuntimeId = "scripted",
                    IsDefault = true,
                    CancelSupported = true,
                }
            ]
        });

        var dto = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "hello-oar-route",
            Cwd = Path.GetTempPath(),
            PermissionMode = "read-only",
            CreatedBy = "test"
        });

        dto.Status.Should().Be(TaskStatus.Queued);
        var ran = await runtime.RunAsync(dto.Id);
        ran.Status.Should().BeOneOf(TaskStatus.Succeeded, TaskStatus.Failed);

        oar.StreamCalls.Should().BeGreaterThan(0, "Oar AccessPoint 必须命中 Oar transport");
        cli.StreamCalls.Should().Be(0, "不得误走 Cli");
    }

    [Fact]
    public async Task 显式模型_进入Oar运行请求()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar");
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);

        var request = new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "model-roundtrip",
            Cwd = Path.GetTempPath(),
        };
        SetModel(request, "selected-model");

        var created = await runtime.CreateAsync(request);
        created.Status.Should().Be(TaskStatus.Queued);
        await runtime.RunAsync(created.Id);

        oar.Requests.Should().ContainSingle();
        GetModel(oar.Requests[0]).Should().Be("selected-model");
    }

    [Fact]
    public async Task 新任务未指定模型时_继承既有SessionKey模型()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar");
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var sessions = new AgentSessionManager();
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports, sessions);
        var agent = MakeAgent(registry);
        var ap = registry.GetDefaultAccessPoint(agent.Id)!;
        var sessionKey = "ms-" + Guid.NewGuid().ToString("N");
        sessions.Open(agent.Id, ap.Id, "Oar", "scripted", null, Path.GetTempPath(), "stored-model",
            sessionKey: sessionKey);

        var created = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "resume-with-stored-model",
            SessionKey = sessionKey,
            Cwd = Path.GetTempPath(),
        });
        await runtime.RunAsync(created.Id);

        GetModel(oar.Requests.Single()).Should().Be("stored-model");
    }

    [Fact]
    public async Task 显式模型_优先于既有SessionKey模型()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar");
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var sessions = new AgentSessionManager();
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports, sessions);
        var agent = MakeAgent(registry);
        var ap = registry.GetDefaultAccessPoint(agent.Id)!;
        var sessionKey = "mo-" + Guid.NewGuid().ToString("N");
        sessions.Open(agent.Id, ap.Id, "Oar", "scripted", null, Path.GetTempPath(), "stored-model",
            sessionKey: sessionKey);

        var request = new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "override-model",
            SessionKey = sessionKey,
            Cwd = Path.GetTempPath(),
        };
        SetModel(request, "explicit-model");
        var created = await runtime.CreateAsync(request);
        await runtime.RunAsync(created.Id);

        GetModel(oar.Requests.Single()).Should().Be("explicit-model");
    }

    [Fact]
    public async Task 新任务未指定模型_不静默替代Runtime默认值()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar");
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);

        var created = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "runtime-default-model",
            Cwd = Path.GetTempPath(),
        });
        await runtime.RunAsync(created.Id);

        GetModel(oar.Requests.Single()).Should().BeNull();
    }

    [Fact]
    public async Task 显式空白模型_创建阶段明确拒绝()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new RecordingTransport("Oar"));
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);
        var request = new DelegationRequest { AgentId = agent.Id, Prompt = "blank-model" };
        SetModel(request, "   ");

        var created = await runtime.CreateAsync(request);

        created.Status.Should().Be(TaskStatus.Failed);
        created.Message.Should().Contain("模型");
    }

    [Fact]
    public async Task 业务错误事件即使退出码为零_任务也必须失败()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar");
        oar.Events.Add(AgentEvent.FromError("Agent 执行失败：计费或额度出现问题（HTTP 402）。"));
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);

        var created = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "business-failure",
            Cwd = Path.GetTempPath(),
        });
        var completed = await runtime.RunAsync(created.Id);

        completed.Status.Should().Be(TaskStatus.Failed);
        completed.ErrorCode.Should().Be("upstream_billing");
        completed.ExitCode.Should().Be(1, "业务失败不能以成功退出码结算");
        completed.ResultText.Should().Contain("计费或额度");
    }

    [Fact]
    public async Task Transport解析失败后_工作目录锁必须释放()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), new AgentTransportRegistry());
        var agent = MakeAgent(registry);

        for (var i = 0; i < 2; i++)
        {
            var created = await runtime.CreateAsync(new DelegationRequest
            {
                AgentId = agent.Id,
                Prompt = "missing-transport",
                Cwd = Path.GetTempPath(),
            });
            var completed = await runtime.RunAsync(created.Id);
            completed.ErrorCode.Should().Be("transport_missing");
        }
    }

    [Fact]
    public async Task Transport执行异常_必须写入可读ResultText()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var oar = new RecordingTransport("Oar") { ThrowOnStream = true };
        var transports = new AgentTransportRegistry();
        transports.Register(oar);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);

        var created = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agent.Id,
            Prompt = "transport-exception",
            Cwd = Path.GetTempPath(),
        });
        var completed = await runtime.RunAsync(created.Id);

        completed.Status.Should().Be(TaskStatus.Failed);
        completed.ErrorCode.Should().Be("spawn_failed");
        completed.ExitCode.Should().Be(1, "执行异常不能以成功退出码结算");
        completed.ResultText.Should().Contain("InvalidOperationException").And.Contain("transport exploded");
    }

    [Theory]
    [InlineData(typeof(DelegationRuntime), "_taskModels")]
    [InlineData(typeof(DelegationRuntime), "_running")]
    [InlineData(typeof(DelegationRuntime), "_busyCwds")]
    [InlineData(typeof(OarTransport), "_taskSessions")]
    public void 运行状态必须属于实例以避免跨数据库串任务(Type owner, String fieldName)
    {
        var field = owner.GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        field.Should().NotBeNull($"{owner.Name}.{fieldName} 必须存在");
        field!.IsStatic.Should().BeFalse("不同 Runtime/数据库实例不得共享 taskId、会话或目录锁");
    }

    [Fact]
    public async Task 模型暂存必须属于Runtime实例且外部回报完成时清理()
    {
        var field = typeof(DelegationRuntime).GetField("_taskModels",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        field.Should().NotBeNull("不同 Runtime/数据库实例不得共享 taskId 模型");
        field!.IsStatic.Should().BeFalse();

        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new RecordingTransport("Oar"));
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agent = MakeAgent(registry);
        var request = new DelegationRequest { AgentId = agent.Id, Prompt = "cleanup-model" };
        SetModel(request, "selected-model");
        var created = await runtime.CreateAsync(request);
        var models = field.GetValue(runtime)!;
        ((int)models.GetType().GetProperty("Count")!.GetValue(models)!).Should().Be(1);

        runtime.CompleteByKey(created.TaskKey).Should().BeTrue();

        ((int)models.GetType().GetProperty("Count")!.GetValue(models)!).Should().Be(0);
    }

    private static AgentDto MakeAgent(AgentRegistry registry)
    {
        foreach (var a in registry.List().Where(a => a.Vendor == "route-oar").ToList())
            registry.Delete(a.Id);
        return registry.Create(new AgentSaveRequest
        {
            Name = "route-" + Guid.NewGuid().ToString("N")[..8],
            Vendor = "route-oar",
            Enabled = true,
            DefaultCwd = Path.GetTempPath(),
            AccessPoints =
            [
                new AgentAccessPointSaveRequest
                {
                    Mode = "Sessionful",
                    Transport = "Oar",
                    RuntimeId = "scripted",
                    IsDefault = true,
                    CancelSupported = true,
                }
            ]
        });
    }

    private static void SetModel(Object request, String? model)
    {
        var property = request.GetType().GetProperty("Model");
        property.Should().NotBeNull($"{request.GetType().Name} 必须显式承载 Model");
        property!.SetValue(request, model);
    }

    private static String? GetModel(Object request)
    {
        var property = request.GetType().GetProperty("Model");
        property.Should().NotBeNull($"{request.GetType().Name} 必须显式承载 Model");
        return property!.GetValue(request) as String;
    }

    private sealed class RecordingTransport : IAgentTransport
    {
        public RecordingTransport(string kind) => Kind = kind;
        public string Kind { get; }
        public int StreamCalls { get; private set; }
        public List<AgentRunRequest> Requests { get; } = [];
        public List<AgentEvent> Events { get; } = [];
        public Boolean ThrowOnStream { get; init; }

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            StreamCalls++;
            Requests.Add(req);
            await Task.Yield();
            if (ThrowOnStream) throw new InvalidOperationException("transport exploded");
            if (Events.Count == 0) yield return AgentEvent.FromText($"from-{Kind}");
            foreach (var evt in Events) yield return evt;
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }
}
