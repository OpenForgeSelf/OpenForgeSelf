using System.Text.Json;
using FluentAssertions;
using Moq;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AgentHub.Entities;
using ForgeSelf.Api.Plugins.AgentHub.Models;
using ForgeSelf.Api.Plugins.AgentHub.Profiles;
using ForgeSelf.Api.Plugins.AgentHub.Services;
using XCode;
using XCode.DataAccessLayer;
using Xunit;
// 二义性消解：插件自有的 TaskStatus（任务状态常量）与 System.Threading.Tasks.TaskStatus 同名
using TaskStatus = ForgeSelf.Api.Plugins.AgentHub.Services.TaskStatus;
// Abstractions 里另有同名 IAgentRegistry（Agent 运行时注册表契约），显式别名消解
using IAgentRegistry = ForgeSelf.Api.Plugins.AgentHub.Services.IAgentRegistry;

namespace ForgeSelf.Api.Tests.Plugins.AgentHub;

/// <summary>
/// DelegationRuntime 前置校验与收尾测试（design §6 的 G5/G6/G7）。
///
/// 这里的断言全部通过**公开 API** 观察（CreateAsync / RecoverOrphans / ListEvents），
/// 不碰私有方法——避免把测试钉死在实现细节上。
///
/// 覆盖要点：
/// - G5：宿主重启后遗留的非终态任务必须被标为 Interrupted（否则永远卡 Running）；
/// - G6/G7：cwd 白名单外的目录直接拒绝，**不进进程**（Fail 返回，不抛）；
/// - 前置校验：空提示词、停用 agent、无交互口、危险权限模式均被拒且给出可读原因；
/// - 事件流：入队即落 Meta 事件（stage=queued），事件 Seq 单调递增（SSE 续读依赖）；
/// - 选路失败时给出「没有可用候选」而非静默。
///
/// 库管理方式：用 <see cref="XCodeTestFixture"/>（每类一份临时库），**不要**在本类内调用
/// <c>DAL.AddConnStr("AgentHub", ...)</c> —— DAL 连接串是**进程级**共享的，本类覆盖会让
/// 其它 AgentHub 测试类读到本类的库，表现为「厂商标识已被占用」这类串扰错误。
/// 实体表的创建由 fixture 的 EnsureTablesCreated（InitConnection）完成；
/// 生产路径上则由 AgentHubPlugin.EnsureTablesCreated 自行建表（插件 DLL 晚于宿主建表加载）。
/// </summary>
[Collection("XCode")]
public class AgentHubDelegationRuntimeTests : IClassFixture<XCodeTestFixture>
{
    public AgentHubDelegationRuntimeTests(XCodeTestFixture fixture)
    {
        _ = fixture;

        // 前置自检：表必须真的存在。若此断言失败，说明建表链路（fixture/插件）没生效，
        // 应去修建表而不是在测试里绕——避免把环境问题伪装成业务失败。
        var count = DelegationTask.FindCount();
        count.Should().BeGreaterThanOrEqualTo(0, "DelegationTask 表必须可查（表存在即通过，0 行也合法）");

        // XCode 实体级缓存为进程级全局单例，跨测试共享；建表后清缓存保证读到的是本库数据。
        AgentDefinition.Meta.Cache.Clear("test reset");
        AgentAccessPoint.Meta.Cache.Clear("test reset");
        DelegationTask.Meta.Cache.Clear("test reset");
        DelegationEvent.Meta.Cache.Clear("test reset");
    }

    /// <summary>用假 transport 构造 runtime（不做真实进程调用）。</summary>
    private static DelegationRuntime MakeRuntime(out AgentRegistry registry)
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        registry = new AgentRegistry(loader);
        var broker = new PermissionBroker(registry);
        // Fake Kind 必须为 Cli：默认 profile AccessPoint.Transport=Cli，Registry 按 Kind 选路
        var transports = new AgentTransportRegistry();
        transports.Register(new FakeTransport());
        return new DelegationRuntime(registry, loader, broker, transports);
    }

    /// <summary>带宿主项目登记表的 runtime（工作目录回流登记用）。</summary>
    private static DelegationRuntime MakeRuntimeWithProjects(out AgentRegistry registry, out FakeProjectRegistry projects)
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        registry = new AgentRegistry(loader);
        var broker = new PermissionBroker(registry);
        var transports = new AgentTransportRegistry();
        transports.Register(new FakeTransport());
        projects = new FakeProjectRegistry();
        return new DelegationRuntime(registry, loader, broker, transports, sessions: null, projects: projects);
    }

    /// <summary>宿主 IProjectRegistry 假实现：只记 Register 调用（断言用）。</summary>
    private sealed class FakeProjectRegistry : IProjectRegistry
    {
        public List<(string Root, string? Source)> Registered { get; } = [];
        public bool Register(string root, out string? error) => Register(root, null, out error);
        public bool Register(string root, string? source, out string? error)
        {
            error = null;
            Registered.Add((root, source));
            return true;
        }
        public List<ProjectInfo> GetAll() => [];
        public ProjectInfo? Get(int id) => null;
        public bool Update(int id, ProjectUpdate update) => true;
        public bool Remove(int id, out string? error) { error = null; return true; }
        public int AddCommand(int projectId, RunCommandInfo command) => 1;
        public bool UpdateCommand(int commandId, RunCommandUpdate update) => true;
        public bool DeleteCommand(int commandId) => true;
        public List<RunCommandInfo> GetCommands(int projectId) => [];
    }

    private static String Uniq(String p) => $"{p}-{Guid.NewGuid():N}"[..16];

    /// <summary>登记一个 agent 并返回其 Id；同时清掉该 vendor 的历史行避免唯一约束冲突。</summary>
    private static Int32 MakeAgent(AgentRegistry registry, String vendor, String? defaultCwd = null, Boolean enabled = true)
    {
        foreach (var a in registry.List().Where(a => a.Vendor == vendor).ToList())
        {
            registry.Delete(a.Id);
        }

        var dto = registry.Create(new AgentSaveRequest
        {
            Name = Uniq("rt"),
            Vendor = vendor,
            Enabled = enabled,
            DefaultCwd = defaultCwd
        });
        return dto.Id;
    }

    [Fact]
    public async Task G7_工作目录不在白名单_直接拒绝不进进程()
    {
        var runtime = MakeRuntime(out var registry);
        var allowedDir = Path.Combine(Path.GetTempPath(), "agenthub-allow");
        var otherDir = Path.Combine(Path.GetTempPath(), "agenthub-other");
        Directory.CreateDirectory(allowedDir);
        Directory.CreateDirectory(otherDir);

        try
        {
            var agentId = MakeAgent(registry, "opencode", allowedDir);
            // 收紧白名单：只允许 allowedDir
            registry.Update(agentId, new AgentSaveRequest
            {
                Policy = new AgentPolicy { AllowedCwds = [allowedDir] }
            });

            var task = await runtime.CreateAsync(new DelegationRequest
            {
                AgentId = agentId,
                Prompt = "做点事",
                Cwd = otherDir
            });

            // 安全铁证：白名单外的目录必须在**创建阶段**就被挡下，不能进到进程
            task.Status.Should().Be(TaskStatus.Failed);
            task.Message.Should().Contain("白名单");
        }
        finally
        {
            // 数据安全铁律：测试自建目录只创建、不自动删除
        }
    }

    [Fact]
    public async Task G7_工作目录不存在_拒绝()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var bogus = Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid():N}");

        var task = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "做点事",
            Cwd = bogus
        });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("不存在");
    }

    [Fact]
    public async Task G7_目录在白名单内_放行到排队态()
    {
        var runtime = MakeRuntime(out var registry);
        var dir = Path.Combine(Path.GetTempPath(), $"agenthub-ok-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);

        try
        {
            var agentId = MakeAgent(registry, "opencode", dir);
            registry.Update(agentId, new AgentSaveRequest
            {
                Policy = new AgentPolicy { AllowedCwds = [dir] }
            });

            var task = await runtime.CreateAsync(new DelegationRequest
            {
                AgentId = agentId,
                Prompt = "做点事",
                Cwd = dir
            });

            task.Status.Should().Be(TaskStatus.Queued);
        }
        finally
        {
            // 数据安全铁律：测试自建目录只创建、不自动删除
        }
    }

    [Fact]
    public async Task 入队时_工作目录回流登记宿主项目清单()
    {
        // 一个目录即一个项目：agent 实际工作过的目录必须回流宿主共享清单（来源 agent-hub），
        // 否则 sems 面板与其它插件看不到这个项目（清单不同源）。
        var runtime = MakeRuntimeWithProjects(out var registry, out var projects);
        var agentId = MakeAgent(registry, "opencode");
        var dir = Path.Combine(Path.GetTempPath(), $"agenthub-backflow-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);

        var task = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "做点事",
            Cwd = dir
        });

        task.Status.Should().Be(TaskStatus.Queued);
        projects.Registered.Should().Contain(r => r.Root == dir && r.Source == "agent-hub",
            "入队成功后工作目录应回流登记到宿主项目清单");
    }

    [Fact]
    public async Task 无工作目录_不触发项目回流()
    {
        var runtime = MakeRuntimeWithProjects(out var registry, out var projects);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "不指定目录"
        });

        task.Status.Should().Be(TaskStatus.Queued);
        projects.Registered.Should().BeEmpty("cwd 为空（用进程默认目录）时不应登记");
    }

    [Theory]
    [InlineData(AgentHubSession.SessionStatus.Closed, "session_closed")]
    [InlineData(AgentHubSession.SessionStatus.Interrupted, "session_interrupted")]
    public async Task 终态会话不能创建续接任务(String status, String errorCode)
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var broker = new PermissionBroker(registry);
        var transports = new AgentTransportRegistry();
        transports.Register(new FakeTransport());
        var sessions = new AgentSessionManager();
        var runtime = new DelegationRuntime(registry, loader, broker, transports, sessions);
        var agentId = MakeAgent(registry, "opencode");
        var session = sessions.Open(agentId, registry.Get(agentId)!.AccessPoints[0].Id,
            "Oar", "test-runtime", null, null, "test-model", sessionKey: Uniq("closed"));
        session.Status = status;
        session.Update();

        var task = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "不应发送",
            SessionKey = session.SessionKey
        });

        task.Status.Should().Be(TaskStatus.Failed);
        task.ErrorCode.Should().Be(errorCode);
        task.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task 空提示词_拒绝()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "   " });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("提示词");
    }

    [Fact]
    public async Task 目标agent不存在_拒绝并指名()
    {
        var runtime = MakeRuntime(out _);

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = 999999, Prompt = "做点事" });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("999999");
    }

    [Fact]
    public async Task 目标agent已停用_拒绝()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "claude", enabled: false);

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "做点事" });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("已停用");
    }

    [Fact]
    public async Task 无交互口_拒绝并提示()
    {
        var runtime = MakeRuntime(out var registry);
        foreach (var a in registry.List().Where(a => a.Vendor == "qodercli").ToList())
        {
            registry.Delete(a.Id);
        }
        // 显式不建交互口（空数组）
        var dto = registry.Create(new AgentSaveRequest
        {
            Name = Uniq("noap"),
            Vendor = "qodercli",
            AccessPoints = []
        });

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = dto.Id, Prompt = "做点事" });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("交互口");

        registry.Delete(dto.Id);
    }

    [Theory]
    [InlineData("yolo")]
    [InlineData("danger-full-access")]
    public async Task 危险权限模式_拒绝(String mode)
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "做点事",
            PermissionMode = mode
        });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("禁止");
    }

    [Fact]
    public async Task 选路无候选_给出可操作提示()
    {
        var runtime = MakeRuntime(out var registry);
        // 清空全部 agent，保证选路必然无候选
        foreach (var a in registry.List().ToList()) registry.Delete(a.Id);

        var task = await runtime.CreateAsync(new DelegationRequest { Prompt = "做点事" });

        task.Status.Should().Be(TaskStatus.Failed);
        task.Message.Should().Contain("候选");
    }

    [Fact]
    public async Task 入队即落Meta事件_含stage等于queued()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "做点事" });

        task.Status.Should().Be(TaskStatus.Queued);

        var events = DelegationRuntime.ListEvents(task.Id, 0);
        events.Should().NotBeEmpty("入队必须留痕，否则 SSE 接上时一片空白");

        var first = events[0];
        first.Type.Should().Be(AgentEventTypes.Meta);
        first.PayloadJson.Should().Contain("queued");
        first.Seq.Should().BeGreaterThan(0, "SSE 断线续读依赖 Seq > 0");
    }

    [Fact]
    public async Task 事件Seq单调递增_供SSE续读()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var t1 = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "第一个" });
        var t2 = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "第二个" });

        var e1 = DelegationRuntime.ListEvents(t1.Id, 0);
        var e2 = DelegationRuntime.ListEvents(t2.Id, 0);

        // 任务各自独立编号，但同一任务内必须严格递增
        e1.Select(e => e.Seq).Should().BeInAscendingOrder();
        e2.Select(e => e.Seq).Should().BeInAscendingOrder();
    }

    [Fact]
    public void G5_宿主重启_遗留非终态任务被标Interrupted()
    {
        var runtime = MakeRuntime(out var registry);

        // 造一个「遗留 Running」的任务（模拟宿主崩在运行中），直接落库
        var agentId = MakeAgent(registry, "opencode");
        var apId = registry.GetDefaultAccessPoint(agentId)!.Id;

        var entity = new DelegationTask
        {
            AgentId = agentId,
            AccessPointId = apId,
            Prompt = "宿主重启前没跑完的任务",
            Status = TaskStatus.Running,
            PermissionMode = "read-only",
            CreatedBy = "test"
        };
        entity.Insert();

        var recovered = runtime.RecoverOrphans();

        recovered.Should().BeGreaterThan(0, "库里存在非终态任务时必须收尾");

        var after = DelegationTask.FindById(entity.Id)!;
        after.Status.Should().Be(TaskStatus.Interrupted);
        after.ErrorCode.Should().Be("host_restart");
        after.EndTime.Should().BeAfter(DateTime.MinValue, "收尾要写上结束时间，否则耗时统计为负");

        registry.Delete(agentId);
    }

    [Fact]
    public void G5_无遗留任务_收尾返回0()
    {
        var runtime = MakeRuntime(out _);

        // 先把现有非终态任务都收掉，再跑一次必须是 0（幂等）
        runtime.RecoverOrphans();
        runtime.RecoverOrphans().Should().Be(0, "收尾必须幂等，重复调用不再改任何行");
    }

    [Fact]
    public async Task List_按状态过滤_且带上agent名()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "过滤用" });

        var queued = runtime.List(TaskStatus.Queued, 200);
        queued.Should().Contain(t => t.Id == task.Id);
        queued.First(t => t.Id == task.Id).AgentName.Should().NotBeNullOrEmpty("UI 列表要直接显示 agent 名");
    }

    [Fact]
    public async Task GetByKey_按对外标识取到同一条()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "按 key 取" });

        var byKey = runtime.GetByKey(task.TaskKey);
        byKey.Should().NotBeNull();
        byKey!.Id.Should().Be(task.Id);
    }

    [Fact]
    public async Task Cancel_对不存在或已终态任务_返回false()
    {
        var runtime = MakeRuntime(out _);

        var ok = await runtime.CancelAsync(987654);
        ok.Should().BeFalse("取消不存在的任务必须如实返回 false，不能假装成功");
    }

    [Fact]
    public async Task 权限事件_进入AwaitingPermission_裁决后才收束()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var broker = new PermissionBroker(registry);
        var transports = new AgentTransportRegistry();
        transports.Register(new PermissionThenExitTransport());
        var runtime = new DelegationRuntime(registry, loader, broker, transports);
        var agentId = MakeAgent(registry, "opencode");

        var created = await runtime.CreateAsync(new DelegationRequest
        {
            AgentId = agentId,
            Prompt = "请批准写入",
        });
        created.Status.Should().Be(TaskStatus.Queued);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var running = runtime.RunAsync(created.Id, cts.Token);

        IReadOnlyList<PendingPermission> pending = Array.Empty<PendingPermission>();
        for (var i = 0; i < 50; i++)
        {
            pending = broker.ListPending(created.Id);
            if (pending.Count > 0) break;
            await Task.Delay(100);
        }

        pending.Should().NotBeEmpty("权限申请必须进生产 PermissionBroker，运行实况才能读到");
        runtime.Get(created.Id)!.Status.Should().Be(TaskStatus.AwaitingPermission);
        broker.Resolve(created.Id, pending[0].RequestId, true, "放行");

        var done = await running;
        done.Status.Should().Be(TaskStatus.Succeeded);
        broker.ListPending(created.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task AppendEvent_超长JSON_截断后仍是合法JSON并标记来源长度()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");
        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "long-json" });
        var original = JsonSerializer.Serialize(new { text = new string('x', 5000) });

        var evt = DelegationRuntime.AppendEvent(DelegationTask.FindById(task.Id)!, AgentEventTypes.Meta, original);

        evt.Truncated.Should().BeTrue();
        evt.PayloadJson!.Length.Should().BeLessThanOrEqualTo(4000);
        using var doc = JsonDocument.Parse(evt.PayloadJson);
        doc.RootElement.GetProperty("truncated").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("originalLength").GetInt32().Should().Be(original.Length);
        doc.RootElement.GetProperty("text").GetString().Should().StartWith("xxx");
    }

    [Fact]
    public async Task AppendEvent_转义膨胀_截断后不突破4000字符且保持合法JSON()
    {
        var runtime = MakeRuntime(out var registry);
        var agentId = MakeAgent(registry, "opencode");
        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "escaped-json" });
        var original = JsonSerializer.Serialize(new { text = new string('\\', 5000) + "\"\n" });

        var evt = DelegationRuntime.AppendEvent(DelegationTask.FindById(task.Id)!, AgentEventTypes.Meta, original);

        evt.Truncated.Should().BeTrue();
        evt.PayloadJson!.Length.Should().BeLessThanOrEqualTo(4000);
        using var doc = JsonDocument.Parse(evt.PayloadJson);
        doc.RootElement.GetProperty("truncated").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("originalLength").GetInt32().Should().Be(original.Length);
    }

    [Fact]
    public async Task 超长产物JSON_截断后仍为合法数组()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new LongArtifactTransport());
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "long-artifact" });
        var done = await runtime.RunAsync(task.Id);

        done.ArtifactsJson!.Length.Should().BeLessThanOrEqualTo(4000);
        using var doc = JsonDocument.Parse(done.ArtifactsJson);
        doc.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
        doc.RootElement[0].GetProperty("truncated").GetBoolean().Should().BeTrue();
        doc.RootElement[0].GetProperty("originalLength").GetInt32().Should().BeGreaterThan(4000);
    }

    [Fact]
    public async Task 文本增量_连续拼接且不插入换行()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new DeltaTextTransport());
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "stream" });
        var done = await runtime.RunAsync(task.Id);

        done.Status.Should().Be(TaskStatus.Succeeded);
        done.ResultText.Should().Be("agenthub-stream-marker");
    }

    [Fact]
    public async Task 不同messageId的文本增量_段内拼接且段间换行()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new MultiMessageTextTransport());
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "two messages" });
        var done = await runtime.RunAsync(task.Id);

        done.Status.Should().Be(TaskStatus.Succeeded);
        done.ResultText.Should().Be("first-second\nthird-fourth");
    }

    [Fact]
    public async Task 非Text事件_即使携带文本也不进入ResultText()
    {
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(new NonTextTransport());
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");

        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "not-a-reply" });
        var done = await runtime.RunAsync(task.Id);

        done.Status.Should().Be(TaskStatus.Succeeded);
        done.ResultText.Should().BeNull();
    }

    [Fact]
    public void Stats_包含各状态计数与总数()
    {
        var runtime = MakeRuntime(out _);

        var stats = DelegationRuntime.Stats();

        stats.Should().ContainKey("Total");
        stats.Should().ContainKey(TaskStatus.Queued);
        stats.Should().ContainKey(TaskStatus.Running);
        stats.Should().ContainKey(TaskStatus.AwaitingPermission);
    }

    [Fact]
    public async Task 运行中取消_贯穿任务令牌并落Cancelled()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new BlockingTransport(started);
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(fake);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");
        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "cancel-me" });

        var running = runtime.RunAsync(task.Id);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        (await runtime.CancelAsync(task.Id)).Should().BeTrue();
        var done = await running.WaitAsync(TimeSpan.FromSeconds(5));

        done.Status.Should().Be(TaskStatus.Cancelled);
        done.ExitCode.Should().NotBe(0);
        fake.CancelCalls.Should().Be(1);
    }

    [Fact]
    public async Task 同任务重复启动_只允许一个Transport执行()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new BlockingTransport(release);
        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var registry = new AgentRegistry(loader);
        var transports = new AgentTransportRegistry();
        transports.Register(fake);
        var runtime = new DelegationRuntime(registry, loader, new PermissionBroker(registry), transports);
        var agentId = MakeAgent(registry, "opencode");
        var task = await runtime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "once" });

        var first = runtime.RunAsync(task.Id);
        await fake.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var duplicate = await runtime.RunAsync(task.Id);
        duplicate.Status.Should().Be(TaskStatus.Failed);
        duplicate.ErrorCode.Should().Be("task_already_running");
        fake.StartCalls.Should().Be(1);
        release.TrySetResult();
        (await first.WaitAsync(TimeSpan.FromSeconds(5))).Status.Should().Be(TaskStatus.Succeeded);
    }

    [Fact]
    public async Task 终态写入先于原子准入_旧Queued快照不得启动Transport()
    {
        var setupRuntime = MakeRuntime(out var setupRegistry);
        var agentId = MakeAgent(setupRegistry, "opencode");
        var created = await setupRuntime.CreateAsync(new DelegationRequest { AgentId = agentId, Prompt = "late snapshot" });
        var agent = setupRegistry.Get(agentId)!;

        // 在 RunAsync 锁内读取 agent 的确定性时点，模拟另一执行者先把任务写成终态。
        // 旧实现只有锁外 Queued 快照检查，会继续无条件更新并启动 Transport。
        var registry = new Mock<IAgentRegistry>();
        var terminalWritten = 0;
        registry.Setup(x => x.Get(agentId)).Returns(() =>
        {
            if (System.Threading.Interlocked.Exchange(ref terminalWritten, 1) == 0)
            {
                DelegationTask.Update(
                    [nameof(DelegationTask.Status), nameof(DelegationTask.EndTime)],
                    [TaskStatus.Succeeded, DateTime.Now],
                    [nameof(DelegationTask.Id)],
                    [created.Id]).Should().Be(1);
            }
            return agent;
        });

        var loader = new ProfileLoader();
        loader.LoadAll(null);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        release.TrySetResult();
        var fake = new BlockingTransport(release);
        var transports = new AgentTransportRegistry();
        transports.Register(fake);
        var runtime = new DelegationRuntime(registry.Object, loader, new PermissionBroker(registry.Object), transports);

        var done = await runtime.RunAsync(created.Id);

        terminalWritten.Should().Be(1, "测试必须确实在锁内 agent 解析时点写入终态");
        fake.StartCalls.Should().Be(0, "数据库已终态时，旧快照不得再次启动 Transport");
        DelegationTask.Meta.Cache.Clear("verify atomic admission");
        DelegationTask.FindById(created.Id)!.Status.Should().Be(TaskStatus.Succeeded);
        done.Status.Should().Be(TaskStatus.Succeeded);
    }

    // ──────────────────── 测试替身 ────────────────────

    private sealed class BlockingTransport : IAgentTransport
    {
        private readonly TaskCompletionSource _release;
        public BlockingTransport(TaskCompletionSource release) => _release = release;
        public String Kind => "Cli";
        public Int32 StartCalls { get; private set; }
        public Int32 CancelCalls { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            StartCalls++;
            Started.TrySetResult();
            using var registration = ct.Register(() => _release.TrySetCanceled(ct));
            try { await _release.Task.ConfigureAwait(false); }
            catch (OperationCanceledException) { yield break; }
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session)
        {
            CancelCalls++;
            _release.TrySetResult();
            return Task.CompletedTask;
        }
    }

    /// <summary>先发一条权限申请，等人裁决后再退出。</summary>
    private sealed class PermissionThenExitTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return new AgentEvent
            {
                Type = AgentEventTypes.PermissionRequest,
                Tool = "write_file",
                Text = "写入说明",
            };
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }

    private sealed class LongArtifactTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return new AgentEvent
            {
                Type = AgentEventTypes.FileChange,
                Tool = "write_file",
                Text = new string('x', 5000)
            };
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }

    private sealed class DeltaTextTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return new AgentEvent { Type = AgentEventTypes.Text, Text = "agenthub-", AppendToPrevious = true };
            yield return new AgentEvent { Type = AgentEventTypes.Text, Text = "stream-", AppendToPrevious = true };
            yield return new AgentEvent { Type = AgentEventTypes.Text, Text = "marker", AppendToPrevious = true };
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }

    private sealed class MultiMessageTextTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return Delta("assistant-1", "first-");
            yield return Delta("assistant-1", "second");
            yield return Delta("assistant-2", "third-");
            yield return Delta("assistant-2", "fourth");
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        private static AgentEvent Delta(String messageId, String text)
        {
            return new AgentEvent
            {
                Type = AgentEventTypes.Text,
                Text = text,
                AppendToPrevious = true,
                MessageId = messageId
            };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }

    private sealed class NonTextTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return AgentEvent.FromText("reasoning-not-reply", AgentEventTypes.Thought);
            yield return AgentEvent.FromText("tool-call-not-reply", AgentEventTypes.ToolCall);
            yield return AgentEvent.FromText("tool-result-not-reply", AgentEventTypes.ToolResult);
            yield return AgentEvent.FromText("metadata-not-reply", AgentEventTypes.Meta);
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }

    /// <summary>假 transport：不真起进程，只吐一条固定事件（本类只测前置校验与收尾）。</summary>
    private sealed class FakeTransport : IAgentTransport
    {
        public String Kind => "Cli";

        public async IAsyncEnumerable<AgentEvent> StreamAsync(
            AgentAccessPointDto ap, AgentRunRequest req, AgentSession session,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return AgentEvent.FromText("fake output");
            yield return new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 0 };
        }

        public Task CancelAsync(AgentSession session) => Task.CompletedTask;
    }
}
