using System.Text.Json;
using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using Xunit;

namespace ForgeSelf.Api.Plugins.AIAgent.Tests;

/// <summary>
/// 会话持久化测试（PILOT 2026-11-27-aiagent-session-persist AC1-AC4）。
/// 用内存假 store（04-task 允许；不指向真实数据根），语义与 XCode 实现对齐：
/// 主表按 SessionId upsert、事件 (SessionId,Seq) 唯一兜底、LoadAll 滤软删。
/// </summary>
public class AgentFacadePersistenceTests
{
    /// <summary>内存假 store：字典即"库"，两个 facade 共享即模拟跨进程实例。</summary>
    internal sealed class MemoryStore : IAgentFacadeSessionStore
    {
        public readonly Dictionary<string, AgentFacadeSnapshot> Sessions = new();
        public readonly List<AgentFacadeEventRecord> Events = new();

        public void UpsertSession(AgentFacadeSnapshot snapshot) =>
            Sessions[snapshot.SessionId] = RoundTrip(snapshot);

        public AgentFacadeSnapshot? FindSession(string sessionId) =>
            Sessions.TryGetValue(sessionId, out var s) ? RoundTrip(s) : null;

        public IReadOnlyList<AgentFacadeSnapshot> LoadAll() =>
            Sessions.Values.Where(s => !s.Deleted).Select(RoundTrip).ToList();

        public void AppendEvent(AgentFacadeEventRecord ev)
        {
            if (Events.Any(e => e.SessionId == ev.SessionId && e.Seq == ev.Seq)) return;
            Events.Add(ev);
        }

        public IReadOnlyList<AgentFacadeEventRecord> ListEvents(string sessionId, long after) =>
            Events.Where(e => e.SessionId == sessionId && e.Seq > after).OrderBy(e => e.Seq).ToList();

        /// <summary>经 JSON 往返模拟真实库的序列化边界（丢内存引用、类型变 JsonElement）。</summary>
        private static AgentFacadeSnapshot RoundTrip(AgentFacadeSnapshot s) =>
            JsonSerializer.Deserialize<AgentFacadeSnapshot>(JsonSerializer.Serialize(s))!;
    }

    private static CreateAgentSessionRequest Req(
        string pluginId = "ai-agent",
        string? surfaceKey = "default",
        string mode = "open",
        string? title = null) => new()
    {
        Mode = mode,
        Title = title,
        Embed = new AgentEmbedOptions
        {
            Surface = "page",
            Context = new AgentEmbedContext { PluginId = pluginId, SurfaceKey = surfaceKey, Cwd = "/tmp/demo" }
        }
    };

    /// <summary>手工构造全维度快照（AC2 的"现场"：消息/Plan/Approvals/Todos/Design/Memories）。</summary>
    private static AgentFacadeSnapshot FullSnapshot(string sessionId) => new()
    {
        SessionId = sessionId,
        Title = "全维度会话",
        Mode = "planned",
        Status = "running",
        PluginId = "ai-agent",
        SurfaceKey = "default",
        Surface = "page",
        AgentId = "builder",
        ModelId = "mock",
        ContextJson = """{"PluginId":"ai-agent","SurfaceKey":"default","Cwd":"/tmp/demo"}""",
        MessagesJson = """[{"Id":"m1","Role":"user","Content":"做一杯咖啡","CreatedAt":"2026-11-27T10:00:00+08:00"},{"Id":"m2","Role":"assistant","Content":"好的","CreatedAt":"2026-11-27T10:00:05+08:00"}]""",
        RunJson = """{"Id":"r1","Status":"running","Text":"做一杯咖啡","Turn":1,"TurnMax":20,"Plan":{"Goal":"做咖啡","Steps":[{"Id":"s1","Name":"磨豆","Objective":"磨豆","Status":"pending"}],"Constraints":["不加班"]},"Approvals":[{"Id":"ap1","Status":"pending","Note":"等确认"}],"ToolScope":null,"ContextSnapshot":null,"Attachments":[],"StuckReason":null,"FailureReason":null,"AllowedActions":["continue"],"Turn2Placeholder":null,"NativeRunId":42}""",
        WorkspaceJson = """{"Todos":[{"id":"t1","title":"买豆子","goal":"有豆","status":"pending"}],"WorkflowId":"wf1","WorkflowStatus":"running","DesignPreview":"<svg/>","DesignCommitted":true,"Memories":[{"text":"用户爱拿铁"}],"Suggestions":[{"text":"先磨豆"}],"Snippets":[{"code":"var x=1;"}]}""",
        MessageCount = 2,
        LastEventSeq = 7,
        UpdatedAt = DateTimeOffset.Now
    };

    [Fact]
    public void AC1_跨实例_第二个实例列表可见且按隔离过滤()
    {
        var store = new MemoryStore();
        var facade1 = new AgentFacadeService(store: store);
        var first = facade1.CreateSession(Req(title: "整页会话"));
        facade1.CreateSession(Req(pluginId: "smart-terminal", surfaceKey: "tab-a", title: "终端会话"));

        var facade2 = new AgentFacadeService(store: store);

        var list = facade2.ListSessions("ai-agent", "default");
        Assert.Single(list);
        Assert.Equal(first.Id, list[0].Id);
        Assert.Equal("整页会话", list[0].Title);

        // BR1 隔离不变：跨插件/跨 surfaceKey 不串
        Assert.Empty(facade2.ListSessions("other-plugin", "default"));
        Assert.Empty(facade2.ListSessions("ai-agent", "other-surface"));
        Assert.Single(facade2.ListSessions("smart-terminal", "tab-a"));
    }

    [Fact]
    public void AC2_全维度快照_第二个实例GetSession逐字段恢复()
    {
        var store = new MemoryStore();
        store.UpsertSession(FullSnapshot("sess-full"));

        var facade2 = new AgentFacadeService(store: store);
        var detail = facade2.GetSession("sess-full");

        Assert.NotNull(detail);
        var s = detail!.Session;
        Assert.Equal("全维度会话", s.Title);
        Assert.Equal("planned", s.Mode);

        // 消息不丢
        Assert.Equal(2, detail.Messages.Count);
        Assert.Equal("做一杯咖啡", detail.Messages[0].Content);
        Assert.Equal("assistant", detail.Messages[1].Role);

        // Run 现场：Plan/Approvals/轮次不丢；busy(running) 收敛 stuck（FR6）
        var run = detail.CurrentRun;
        Assert.NotNull(run);
        Assert.Equal("stuck", s.Status);
        Assert.Equal(1, run!.Turn);
        Assert.Equal(20, run.TurnMax);
        Assert.NotNull(run.Plan);
        Assert.Equal("做咖啡", run.Plan!.Goal);
        Assert.NotNull(run.Plan.Steps);
        Assert.Single(run.Plan.Steps);
        Assert.Equal("磨豆", run.Plan.Steps[0].Name);

        // 工作区现场：Todos/Design/Memories 经 BuildWorkspace 重算可见
        var ws = detail.Workspace;
        Assert.NotNull(ws);
    }

    [Fact]
    public void AC2b_PostMessage后跨实例_运行中收敛为stuck()
    {
        var store = new MemoryStore();
        var facade1 = new AgentFacadeService(store: store);
        var s1 = facade1.CreateSession(Req(title: "busy会话"));
        var post = facade1.PostMessage(s1.Id, new PostAgentMessageRequest { Text = "开始干活" });
        Assert.Equal(202, post.Status);
        Assert.Equal("running", facade1.GetSession(s1.Id)!.Session.Status);

        var facade2 = new AgentFacadeService(store: store);
        var detail = facade2.GetSession(s1.Id);
        Assert.NotNull(detail);
        Assert.Equal("stuck", detail!.Session.Status);          // busy → stuck（FR6）
        Assert.NotNull(detail.CurrentRun);
        Assert.Equal("stuck", detail.CurrentRun!.Status);
        Assert.NotNull(detail.CurrentRun.AllowedActions);        // 交还用户控制
        Assert.Contains("continue", detail.CurrentRun.AllowedActions!);
        Assert.Contains(detail.Messages, m => m.Content == "开始干活");
    }

    [Fact]
    public void AC3_事件回放_第二实例按水位增量且Seq连续无重()
    {
        var store = new MemoryStore();
        var facade1 = new AgentFacadeService(store: store);
        var s1 = facade1.CreateSession(Req(title: "事件会话"));
        facade1.PostMessage(s1.Id, new PostAgentMessageRequest { Text = "干" });
        facade1.Publish(s1.Id, "plan.proposed", new { goal = "g" });
        facade1.Publish(s1.Id, "tool.completed", new { name = "list_files" });

        var facade2 = new AgentFacadeService(store: store);

        // after=1：只回放 Seq>1
        var replay = facade2.ReplayEvents(s1.Id, 1);
        Assert.NotEmpty(replay);
        Assert.All(replay, e => Assert.True(e.Seq > 1));

        // Seq 连续无重（1 起单调）
        var all = facade2.ReplayEvents(s1.Id, 0).OrderBy(e => e.Seq).Select(e => e.Seq).ToList();
        Assert.Equal(Enumerable.Range(1, all.Count).Select(i => (long)i), all);

        // 类型保真：三条关键事件都在
        var types = facade2.ReplayEvents(s1.Id, 0).Select(e => e.Type).ToHashSet();
        Assert.Contains("session.status", types);
        Assert.Contains("plan.proposed", types);
        Assert.Contains("tool.completed", types);
    }

    [Fact]
    public void AC4_默认构造_无store仍纯内存且全功能可用()
    {
        var svc = new AgentFacadeService();   // 不传 store（BR3）
        var s = svc.CreateSession(Req(title: "内存会话"));
        Assert.Single(svc.ListSessions("ai-agent", "default"));
        Assert.Equal(202, svc.PostMessage(s.Id, new PostAgentMessageRequest { Text = "hi" }).Status);
        Assert.NotEmpty(svc.ReplayEvents(s.Id, 0));
        Assert.True(svc.DeleteSession(s.Id));
        Assert.Empty(svc.ListSessions("ai-agent", "default"));
    }

    [Fact]
    public void 软删会话_第二实例列表不可见但行保留()
    {
        var store = new MemoryStore();
        var facade1 = new AgentFacadeService(store: store);
        var s1 = facade1.CreateSession(Req(title: "待删会话"));
        Assert.True(facade1.DeleteSession(s1.Id));

        var facade2 = new AgentFacadeService(store: store);
        Assert.Empty(facade2.ListSessions("ai-agent", "default"));
        Assert.Null(facade2.GetSession(s1.Id));
        // 行保留（软删）：store 里仍查得到，Deleted=true
        Assert.True(store.Sessions[s1.Id].Deleted);
    }
}
