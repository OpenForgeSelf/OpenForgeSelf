using ForgeSelf.Api.Plugins.AgentHub.Entities;
using NewLife;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.AgentHub.Services;

/// <summary>
/// AgentHubSession 持久化与 SessionKey 映射（P2）。
/// 对外只暴露 SessionKey；OarSessionId 仅存库内。
/// </summary>
public sealed class AgentSessionManager
{
    /// <summary>创建或打开一条会话记录。未传 <paramref name="sessionKey"/> 时生成 GUID。</summary>
    public AgentHubSession Open(
        Int32 agentId,
        Int32 accessPointId,
        String transport,
        String? runtimeId,
        String? oarSessionId,
        String? cwd,
        String? model,
        Int32 generation = 1,
        String? sessionKey = null)
    {
        var entity = new AgentHubSession
        {
            SessionKey = sessionKey.IsNullOrEmpty() ? Guid.NewGuid().ToString("N") : sessionKey!,
            AgentId = agentId,
            AccessPointId = accessPointId,
            Transport = transport.IsNullOrEmpty() ? "Oar" : transport,
            RuntimeId = runtimeId,
            OarSessionId = oarSessionId,
            Cwd = cwd,
            Model = model,
            Status = AgentHubSession.SessionStatus.Open,
            Generation = generation <= 0 ? 1 : generation,
            CreateTime = DateTime.Now,
            UpdateTime = DateTime.Now,
        };
        entity.Insert();
        return entity;
    }

    /// <summary>按 SessionKey 查找；不存在返回 null。</summary>
    public AgentHubSession? Find(String sessionKey) => AgentHubSession.FindBySessionKey(sessionKey);

    /// <summary>Closed/Interrupted 是终态；Provider、Controller 与 DelegationRuntime 共用同一拒绝码和原因。</summary>
    internal static (String? Code, String? Reason) GetTerminalRejection(AgentHubSession? session)
    {
        if (session == null) return (null, null);
        if (String.Equals(session.Status, AgentHubSession.SessionStatus.Closed, StringComparison.OrdinalIgnoreCase))
            return ("session_closed", "会话已关闭，不能继续操作");
        if (String.Equals(session.Status, AgentHubSession.SessionStatus.Interrupted, StringComparison.OrdinalIgnoreCase))
            return ("session_interrupted", "会话已中断，不能继续操作；请新建会话");
        return (null, null);
    }

    /// <summary>回写 Worker 侧会话 id / 世代 / 最近任务 / 序号水位。</summary>
    public void Touch(
        AgentHubSession entity,
        String? oarSessionId = null,
        Int32? generation = null,
        Int32? lastTaskId = null,
        Int64? agentHubSequence = null,
        Int64? oarSequence = null)
    {
        if (oarSessionId != null) entity.OarSessionId = oarSessionId;
        if (generation is > 0) entity.Generation = generation.Value;
        if (lastTaskId is > 0) entity.LastTaskId = lastTaskId.Value;
        if (agentHubSequence is >= 0) entity.AgentHubSequence = agentHubSequence.Value;
        if (oarSequence is >= 0) entity.OarSequence = oarSequence.Value;
        entity.UpdateTime = DateTime.Now;
        entity.Update();
    }

    /// <summary>
    /// 用户未显式选择模型时，回写运行时报告的实际模型（库内模型为空才写）。
    /// Worker 会话在回合结束即销毁，调用方必须在 dispose 前取值。
    /// </summary>
    public Boolean FillModelIfEmpty(String sessionKey, String? model)
    {
        if (sessionKey.IsNullOrEmpty() || model.IsNullOrEmpty()) return false;

        var entity = Find(sessionKey);
        if (entity == null || !entity.Model.IsNullOrEmpty()) return false;

        // 静态按条件部分更新：避免整行写回时覆盖其它写方（事件序号）刚更新的列。
        AgentHubSession.Update(
            [nameof(AgentHubSession.Model), nameof(AgentHubSession.UpdateTime)],
            [model, DateTime.Now],
            [nameof(AgentHubSession.SessionKey)],
            [sessionKey]);
        // 静态更新绕过实体缓存，必须失效；FindBySessionKey 默认走 Meta.Cache，两处都清。
        entity.Model = model;
        AgentHubSession.Meta.Cache.Clear("model filled");
        AgentHubSession.Meta.SingleCache.Clear("model filled");
        return true;
    }

    /// <summary>标记关闭。</summary>
    public void Close(String sessionKey)
    {
        var entity = Find(sessionKey);
        if (entity == null) return;
        entity.Status = AgentHubSession.SessionStatus.Closed;
        entity.UpdateTime = DateTime.Now;
        entity.Update();
    }

    /// <summary>宿主重启：把遗留 Open 会话标 Interrupted。</summary>
    public Int32 InterruptOpenSessions()
    {
        var open = AgentHubSession.FindAll(
            AgentHubSession._.Status == AgentHubSession.SessionStatus.Open);
        foreach (var s in open)
        {
            s.Status = AgentHubSession.SessionStatus.Interrupted;
            s.UpdateTime = DateTime.Now;
            s.Update();
        }

        if (open.Count > 0)
            XTrace.Log.Warn("[AgentHub] 宿主重启：{0} 个 Open Session 已标 Interrupted", open.Count);
        return open.Count;
    }
}
