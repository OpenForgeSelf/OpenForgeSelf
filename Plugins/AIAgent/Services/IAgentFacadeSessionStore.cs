using ForgeSelf.Api.Plugins.AIAgent.Models;

namespace ForgeSelf.Api.Plugins.AIAgent.Services;

/// <summary>
/// Agent 会话持久化接缝（PILOT 2026-11-27-aiagent-session-persist）。
/// 生产组合根注入 <see cref="XCodeAgentFacadeSessionStore"/>（AIAgent 插件库 AgentSession/AgentSessionEvent 两表）；
/// 默认不注入 = 纯内存（既有测试与调用不受影响）。实现必须线程安全（事件 append 高频并发）。
/// </summary>
public interface IAgentFacadeSessionStore
{
    /// <summary>主表 upsert（按 SessionId 唯一键；含软删标记整行落库）。</summary>
    void UpsertSession(AgentFacadeSnapshot snapshot);

    /// <summary>按 SessionId 查主表行；不存在返回 null（软删行仍可查得，由调用方判定）。</summary>
    AgentFacadeSnapshot? FindSession(string sessionId);

    /// <summary>全量加载非软删会话（进程重启后冷恢复重建内存 SessionState 用）。</summary>
    IReadOnlyList<AgentFacadeSnapshot> LoadAll();

    /// <summary>事件 append（一事件一行；同 (SessionId,Seq) 重复写入应被唯一索引兜底或静默忽略，不抛给调用方）。</summary>
    void AppendEvent(AgentFacadeEventRecord ev);

    /// <summary>按会话取 Seq &gt; after 的事件（按 Seq 升序；冷恢复后 SSE 增量回放用）。</summary>
    IReadOnlyList<AgentFacadeEventRecord> ListEvents(string sessionId, long after);
}
