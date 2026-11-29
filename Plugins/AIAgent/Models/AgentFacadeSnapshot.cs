namespace ForgeSelf.Api.Plugins.AIAgent.Models;

/// <summary>
/// Agent 会话持久化快照（PILOT 2026-11-27-aiagent-session-persist）。
/// AgentFacadeService 内存 <c>SessionState</c> 与 store 之间的传输形态：
/// 身份/状态为独立字段，现场维度（Context/Messages/Run/Workspace）以 JSON 延展袋承载，
/// 事件走 <see cref="AgentFacadeEventRecord"/> 单独 append，不整行重写快照。
/// </summary>
public sealed class AgentFacadeSnapshot
{
    public string SessionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Mode { get; set; } = "open";
    public string Status { get; set; } = "idle";
    public string PluginId { get; set; } = string.Empty;
    public string SurfaceKey { get; set; } = string.Empty;
    public string? Surface { get; set; }
    public string? AgentId { get; set; }
    public string? ModelId { get; set; }
    public bool Archived { get; set; }
    public bool Deleted { get; set; }

    /// <summary>AgentEmbedContext JSON（ProjectId/Cwd/ObjectType/ObjectId/Title/Extras）。</summary>
    public string? ContextJson { get; set; }

    /// <summary>会话现场消息 AgentMessageDto[] JSON（UI 恢复用）。</summary>
    public string? MessagesJson { get; set; }

    /// <summary>当前运行快照 RunState JSON（Plan/Approvals/ToolSteps/StuckReason 等）。</summary>
    public string? RunJson { get; set; }

    /// <summary>工作区现场 JSON（Todos/WorkflowSteps/Workflow*/Design*/Memories/Suggestions/Snippets）。</summary>
    public string? WorkspaceJson { get; set; }

    public int MessageCount { get; set; }
    public long LastEventSeq { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Agent 会话事件流单行（append-only；Seq 会话内单调，唯一索引兜底防重）。</summary>
public sealed class AgentFacadeEventRecord
{
    public string SessionId { get; set; } = string.Empty;
    public long Seq { get; set; }
    public string Type { get; set; } = string.Empty;
    public string? RunId { get; set; }
    public DateTimeOffset Ts { get; set; }

    /// <summary>事件载荷 JSON（AgentEventDto.Payload 序列化）。</summary>
    public string? PayloadJson { get; set; }
}
