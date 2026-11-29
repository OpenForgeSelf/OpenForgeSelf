using System.Text.Json;
using ForgeSelf.Api.Plugins.AIAgent.Models;
using NewLife.Log;
using XCode;
using XCode.DataAccessLayer;
using ForgeSelf.Api.Plugins.AIAgent.Entities;

namespace ForgeSelf.Api.Plugins.AIAgent.Services;

/// <summary>
/// Agent 会话持久化 XCode 实现（AIAgent 插件库 AgentSession / AgentSessionEvent 两表）。
/// 写：主表按 SessionId upsert；事件 append（(SessionId,Seq) 唯一索引兜底防重，冲突静默忽略）。
/// 读：LoadAll 冷恢复全量；ListEvents 按 Seq &gt; after 增量。库失败记 Warn 不上抛（不吞用户可见失败的
/// 场景由调用方在「读路径」按空结果 + 日志给出 500/错误原文，见 02-spec Error Handling）。
/// </summary>
public sealed class XCodeAgentFacadeSessionStore : IAgentFacadeSessionStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>库操作失败时的可观测出口（测试可替换断言）；默认 XTrace.Warn。</summary>
    internal Action<string, Exception> OnError { get; set; } = (msg, ex) => XTrace.Log.Warn("[AgentFacadeStore] {0}: {1}", msg, ex.Message);

    public void UpsertSession(AgentFacadeSnapshot snapshot)
    {
        try
        {
            // 直查不走实体缓存：缓存「miss 不回源」，外部写库/换库后易脏读；SessionId 有索引，直查毫秒级。
            var entity = AgentSession.FindAll(AgentSession._.SessionId == snapshot.SessionId).FirstOrDefault();
            if (entity == null)
            {
                entity = new AgentSession
                {
                    SessionId = snapshot.SessionId,
                    CreateTime = snapshot.UpdatedAt.UtcDateTime
                };
            }
            entity.Title = snapshot.Title;
            entity.Mode = snapshot.Mode;
            entity.Status = snapshot.Status;
            entity.PluginId = snapshot.PluginId;
            entity.SurfaceKey = snapshot.SurfaceKey;
            entity.Surface = snapshot.Surface;
            entity.AgentId = snapshot.AgentId;
            entity.ModelId = snapshot.ModelId;
            entity.Archived = snapshot.Archived;
            entity.Deleted = snapshot.Deleted;
            entity.ContextJson = snapshot.ContextJson;
            entity.MessagesJson = snapshot.MessagesJson;
            entity.RunJson = snapshot.RunJson;
            entity.WorkspaceJson = snapshot.WorkspaceJson;
            entity.MessageCount = snapshot.MessageCount;
            entity.LastEventSeq = snapshot.LastEventSeq;
            entity.UpdateTime = snapshot.UpdatedAt.UtcDateTime;
            entity.Save();
        }
        catch (Exception ex)
        {
            OnError("UpsertSession " + snapshot.SessionId, ex);
        }
    }

    public AgentFacadeSnapshot? FindSession(string sessionId)
    {
        try
        {
            // 直查不走实体缓存（同 UpsertSession 注释），保证与库一致。
            var entity = AgentSession.FindAll(AgentSession._.SessionId == sessionId).FirstOrDefault();
            return entity == null ? null : ToSnapshot(entity);
        }
        catch (Exception ex)
        {
            OnError("FindSession " + sessionId, ex);
            return null;
        }
    }

    public IReadOnlyList<AgentFacadeSnapshot> LoadAll()
    {
        try
        {
            return AgentSession.FindAll(AgentSession._.Deleted == false)
                .Select(ToSnapshot)
                .ToList();
        }
        catch (Exception ex)
        {
            OnError("LoadAll", ex);
            return Array.Empty<AgentFacadeSnapshot>();
        }
    }

    public void AppendEvent(AgentFacadeEventRecord ev)
    {
        try
        {
            // (SessionId, Seq) 唯一索引兜底：重启重放等极端场景同 Seq 重复 append 静默忽略。
            if (AgentSessionEvent.FindAll(
                    AgentSessionEvent._.SessionId == ev.SessionId & AgentSessionEvent._.Seq == ev.Seq).Any())
                return;
            new AgentSessionEvent
            {
                SessionId = ev.SessionId,
                Seq = ev.Seq,
                Type = ev.Type,
                RunId = ev.RunId,
                Ts = ev.Ts.UtcDateTime,
                PayloadJson = ev.PayloadJson
            }.Insert();
        }
        catch (Exception ex)
        {
            OnError("AppendEvent " + ev.SessionId + "#" + ev.Seq, ex);
        }
    }

    public IReadOnlyList<AgentFacadeEventRecord> ListEvents(string sessionId, long after)
    {
        try
        {
            // 单参 FindAll 直查 + 内存按 Seq 排序：三参重载存在参数错位坑（真库测试证实查出空实体），
            // 会话事件量有界（单会话轮次级别），内存排序可接受。
            return AgentSessionEvent.FindAll(
                    AgentSessionEvent._.SessionId == sessionId & AgentSessionEvent._.Seq > after)
                .OrderBy(e => e.Seq)
                .Select(e => new AgentFacadeEventRecord
                {
                    SessionId = e.SessionId,
                    Seq = e.Seq,
                    Type = e.Type,
                    RunId = e.RunId,
                    Ts = new DateTimeOffset(e.Ts, TimeSpan.Zero),
                    PayloadJson = e.PayloadJson
                })
                .ToList();
        }
        catch (Exception ex)
        {
            OnError("ListEvents " + sessionId, ex);
            return Array.Empty<AgentFacadeEventRecord>();
        }
    }

    private static AgentFacadeSnapshot ToSnapshot(AgentSession e) => new()
    {
        SessionId = e.SessionId,
        Title = e.Title,
        Mode = e.Mode,
        Status = e.Status,
        PluginId = e.PluginId,
        SurfaceKey = e.SurfaceKey,
        Surface = e.Surface,
        AgentId = e.AgentId,
        ModelId = e.ModelId,
        Archived = e.Archived,
        Deleted = e.Deleted,
        ContextJson = e.ContextJson,
        MessagesJson = e.MessagesJson,
        RunJson = e.RunJson,
        WorkspaceJson = e.WorkspaceJson,
        MessageCount = e.MessageCount,
        LastEventSeq = e.LastEventSeq,
        UpdatedAt = new DateTimeOffset(e.UpdateTime, TimeSpan.Zero)
    };
}
