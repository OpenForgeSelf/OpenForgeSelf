using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using XCode;
using XCode.DataAccessLayer;
using Xunit;

namespace ForgeSelf.Api.Plugins.AIAgent.Tests;

/// <summary>
/// XCodeAgentFacadeSessionStore 真 SQLite 读写往返（persist 卡 store 实现验证）。
/// 连接指向测试临时库（04-task：禁止指向真实数据根），表结构由 XCode 自动迁移创建。
/// </summary>
public class XCodeAgentFacadeSessionStoreTests
{
    private static readonly object _connLock = new();
    private static string? _sharedDb;

    internal static string NewTestConn()
    {
        // 共享单个临时库：XCode 建表按（实体类型×连接名）一次性静态缓存，AddConnStr 换库文件后不会重建表
        // （真库测试曾因此踩 no such table）。所有真库测试共用同一库，以 sessionId 相互隔离，
        // 同生产「单连接名单库」形态（04-task：禁止指向真实数据根）。
        lock (_connLock)
        {
            if (_sharedDb != null) return _sharedDb;
            var db = Path.Combine(Path.GetTempPath(), $"aiagent-store-{Guid.NewGuid():N}.db");
            // 连接名与 Plugins/AIAgent/Data/Model.xml 的 ConnName 一致（XCodeConfig 同款注册方式）
            DAL.AddConnStr("AIAgent", $"Data Source={db};Busy Timeout=5000", null, "SQLite");
            _sharedDb = db;
            return db;
        }
    }

    private static AgentFacadeSnapshot Sample(string sessionId, string status = "idle") => new()
    {
        SessionId = sessionId,
        Title = "真库往返",
        Mode = "open",
        Status = status,
        PluginId = "ai-agent",
        SurfaceKey = "default",
        Surface = "page",
        ContextJson = """{"PluginId":"ai-agent"}""",
        MessagesJson = """[{"Id":"m1","Role":"user","Content":"你好","CreatedAt":"2026-11-27T10:00:00+08:00"}]""",
        MessageCount = 1,
        LastEventSeq = 3,
        UpdatedAt = DateTimeOffset.Now
    };

    [Fact]
    public void 真库_Upsert_Find_LoadAll_往返保真()
    {
        NewTestConn();
        try
        {
            var store = new XCodeAgentFacadeSessionStore();

            store.UpsertSession(Sample("sess-x1"));
            store.UpsertSession(Sample("sess-x2", status: "stuck"));

            var found = store.FindSession("sess-x1");
            Assert.NotNull(found);
            Assert.Equal("真库往返", found!.Title);
            Assert.Equal("你好", JsonProbe.FirstMessageContent(found.MessagesJson));
            Assert.Equal(3, found.LastEventSeq);

            var all = store.LoadAll();
            Assert.Equal(2, all.Count);
            Assert.Contains(all, s => s.SessionId == "sess-x2" && s.Status == "stuck");

            // upsert 同 id：更新不重复
            var again = Sample("sess-x1");
            again.Title = "改名后";
            again.LastEventSeq = 9;
            store.UpsertSession(again);
            Assert.Equal(2, store.LoadAll().Count);
            Assert.Equal("改名后", store.FindSession("sess-x1")!.Title);
            Assert.Equal(9, store.FindSession("sess-x1")!.LastEventSeq);
        }
        finally
        {
            // 共享临时库不删除：XCode 建表按实体类型一次性缓存，换库文件不再重建；sessionId 相互隔离。
        }
    }

    [Fact]
    public void 真库_软删后_LoadAll不可见_Find仍可查()
    {
        NewTestConn();
        try
        {
            var store = new XCodeAgentFacadeSessionStore();
            // 真库测试要求库操作失败立即上抛现形，不走 OnError 静默。
            store.OnError = (msg, ex) => throw new InvalidOperationException("store: " + msg, ex);
            store.UpsertSession(Sample("sess-del"));
            var snap = Sample("sess-del");
            snap.Deleted = true;
            store.UpsertSession(snap);

            // 共享库含其他测试会话：断言「本测试的软删行不出现在列表」，而非全空。
            Assert.DoesNotContain(store.LoadAll(), s => s.SessionId == "sess-del");
            Assert.NotNull(store.FindSession("sess-del"));
            Assert.True(store.FindSession("sess-del")!.Deleted);
        }
        finally
        {
            // 共享临时库不删除：XCode 建表按实体类型一次性缓存，换库文件不再重建；sessionId 相互隔离。
        }
    }

    [Fact]
    public void 真库_事件Append_唯一键防重_List按水位增量()
    {
        NewTestConn();
        try
        {
            var store = new XCodeAgentFacadeSessionStore();
            var now = DateTimeOffset.Now;
            for (var seq = 1L; seq <= 4; seq++)
                store.AppendEvent(new AgentFacadeEventRecord
                {
                    SessionId = "sess-ev",
                    Seq = seq,
                    Type = seq == 4 ? "plan.proposed" : "session.status",
                    Ts = now,
                    PayloadJson = seq == 4 ? """{"goal":"g"}""" : """{"status":"idle"}"""
                });

            // 重复 Append 同 (SessionId,Seq)：唯一索引兜底，静默忽略
            store.AppendEvent(new AgentFacadeEventRecord { SessionId = "sess-ev", Seq = 3, Type = "dup", Ts = now });

            var all = store.ListEvents("sess-ev", 0);
            Assert.Equal(4, all.Count);
            Assert.Equal(new long[] { 1, 2, 3, 4 }, all.Select(e => e.Seq).ToArray());
            Assert.DoesNotContain(all, e => e.Type == "dup");

            var after = store.ListEvents("sess-ev", 2);
            Assert.Equal(new long[] { 3, 4 }, after.Select(e => e.Seq).ToArray());
            Assert.Equal("plan.proposed", after[1].Type);
        }
        finally
        {
            // 共享临时库不删除：XCode 建表按实体类型一次性缓存，换库文件不再重建；sessionId 相互隔离。
        }
    }
}

/// <summary>测试辅助：从快照 JSON 列取第一条消息内容（验证序列化往返）。</summary>
internal static class JsonProbe
{
    public static string FirstMessageContent(string? messagesJson)
    {
        if (string.IsNullOrWhiteSpace(messagesJson)) return string.Empty;
        var arr = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(messagesJson);
        return arr[0].GetProperty("Content").GetString() ?? string.Empty;
    }
}
