using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.Serialization;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using NewLife;
using NewLife.Data;
using XCode;
using XCode.Cache;
using XCode.Configuration;
using XCode.DataAccessLayer;

namespace ForgeSelf.Api.Plugins.AIAgent.Entities;

/// <summary>{name}。Agent 会话主表（/api/agent 会话真源，一会话一行；与 AgentSessionEvent 按 SessionId 对应）</summary>
[Serializable]
[DataObject]
[Description("{name}。Agent 会话主表（/api/agent 会话真源，一会话一行；与 AgentSessionEvent 按 SessionId 对应）")]
[BindIndex("IU_AgentSession_SessionId", true, "SessionId")]
[BindIndex("IX_AgentSession_PluginId_SurfaceKey_UpdateTime", false, "PluginId,SurfaceKey,UpdateTime")]
[BindIndex("IX_AgentSession_UpdateTime", false, "UpdateTime")]
[BindIndex("IX_AgentSession_Status", false, "Status")]
[BindTable("AgentSession", Description = "Agent 会话主表（/api/agent 会话真源，一会话一行；与 AgentSessionEvent 按 SessionId 对应）", ConnName = "AIAgent", DbType = DatabaseType.None)]
public partial class AgentSession
{
    #region 属性
    private Int64 _Id;
    /// <summary>自增主键</summary>
    [DisplayName("自增主键")]
    [Description("自增主键")]
    [DataObjectField(true, true, false, 0)]
    [BindColumn("Id", "自增主键", "")]
    public Int64 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private String _SessionId;
    /// <summary>会话ID（与 AgentSessionEvent.SessionId 关联；既有 AIChatMessage/AIChatSession/SessionEvent 同键跨库逻辑关联）</summary>
    [DisplayName("会话ID（与AgentSessionEvent")]
    [Description("会话ID（与 AgentSessionEvent.SessionId 关联；既有 AIChatMessage/AIChatSession/SessionEvent 同键跨库逻辑关联）")]
    [DataObjectField(false, false, false, 64)]
    [BindColumn("SessionId", "会话ID（与 AgentSessionEvent.SessionId 关联；既有 AIChatMessage/AIChatSession/SessionEvent 同键跨库逻辑关联）", "", Master = true)]
    public String SessionId { get => _SessionId; set { if (OnPropertyChanging("SessionId", value)) { _SessionId = value; OnPropertyChanged("SessionId"); } } }

    private String _Title;
    /// <summary>标题</summary>
    [DisplayName("标题")]
    [Description("标题")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Title", "标题", "")]
    public String Title { get => _Title; set { if (OnPropertyChanging("Title", value)) { _Title = value; OnPropertyChanged("Title"); } } }

    private String _Mode;
    /// <summary>模式 open/planned</summary>
    [DisplayName("模式open_planned")]
    [Description("模式 open/planned")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Mode", "模式 open/planned", "")]
    public String Mode { get => _Mode; set { if (OnPropertyChanging("Mode", value)) { _Mode = value; OnPropertyChanged("Mode"); } } }

    private String _Status;
    /// <summary>状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled</summary>
    [DisplayName("状态idle_running_planning_awaiting_plan_awaiting_approval_stuck_completed_cancelled")]
    [Description("状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Status", "状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled", "")]
    public String Status { get => _Status; set { if (OnPropertyChanging("Status", value)) { _Status = value; OnPropertyChanged("Status"); } } }

    private String _PluginId;
    /// <summary>归属插件Id（列表隔离维度）</summary>
    [DisplayName("归属插件Id（列表隔离维度）")]
    [Description("归属插件Id（列表隔离维度）")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("PluginId", "归属插件Id（列表隔离维度）", "")]
    public String PluginId { get => _PluginId; set { if (OnPropertyChanging("PluginId", value)) { _PluginId = value; OnPropertyChanged("PluginId"); } } }

    private String _SurfaceKey;
    /// <summary>嵌入面Key（列表隔离维度）</summary>
    [DisplayName("嵌入面Key（列表隔离维度）")]
    [Description("嵌入面Key（列表隔离维度）")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("SurfaceKey", "嵌入面Key（列表隔离维度）", "")]
    public String SurfaceKey { get => _SurfaceKey; set { if (OnPropertyChanging("SurfaceKey", value)) { _SurfaceKey = value; OnPropertyChanged("SurfaceKey"); } } }

    private String _Surface;
    /// <summary>形态 page/panel</summary>
    [DisplayName("形态page_panel")]
    [Description("形态 page/panel")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("Surface", "形态 page/panel", "")]
    public String Surface { get => _Surface; set { if (OnPropertyChanging("Surface", value)) { _Surface = value; OnPropertyChanged("Surface"); } } }

    private String _AgentId;
    /// <summary>选中的Agent</summary>
    [DisplayName("选中的Agent")]
    [Description("选中的Agent")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("AgentId", "选中的Agent", "")]
    public String AgentId { get => _AgentId; set { if (OnPropertyChanging("AgentId", value)) { _AgentId = value; OnPropertyChanged("AgentId"); } } }

    private String _ModelId;
    /// <summary>选中的对话模型</summary>
    [DisplayName("选中的对话模型")]
    [Description("选中的对话模型")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("ModelId", "选中的对话模型", "")]
    public String ModelId { get => _ModelId; set { if (OnPropertyChanging("ModelId", value)) { _ModelId = value; OnPropertyChanged("ModelId"); } } }

    private Boolean _Archived;
    /// <summary>是否已归档</summary>
    [DisplayName("是否已归档")]
    [Description("是否已归档")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Archived", "是否已归档", "", DefaultValue = "0")]
    public Boolean Archived { get => _Archived; set { if (OnPropertyChanging("Archived", value)) { _Archived = value; OnPropertyChanged("Archived"); } } }

    private Boolean _Deleted;
    /// <summary>是否软删（与内存 s.Deleted 对齐）</summary>
    [DisplayName("是否软删（与内存s")]
    [Description("是否软删（与内存 s.Deleted 对齐）")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Deleted", "是否软删（与内存 s.Deleted 对齐）", "", DefaultValue = "0")]
    public Boolean Deleted { get => _Deleted; set { if (OnPropertyChanging("Deleted", value)) { _Deleted = value; OnPropertyChanged("Deleted"); } } }

    private String _ContextJson;
    /// <summary>AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras</summary>
    [DisplayName("AgentEmbedContext")]
    [Description("AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("ContextJson", "AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras", "")]
    public String ContextJson { get => _ContextJson; set { if (OnPropertyChanging("ContextJson", value)) { _ContextJson = value; OnPropertyChanged("ContextJson"); } } }

    private String _MessagesJson;
    /// <summary>会话现场消息 AgentMessageDto[]（UI 恢复用）</summary>
    [DisplayName("会话现场消息AgentMessageDto[]（UI恢复用）")]
    [Description("会话现场消息 AgentMessageDto[]（UI 恢复用）")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("MessagesJson", "会话现场消息 AgentMessageDto[]（UI 恢复用）", "")]
    public String MessagesJson { get => _MessagesJson; set { if (OnPropertyChanging("MessagesJson", value)) { _MessagesJson = value; OnPropertyChanged("MessagesJson"); } } }

    private String _RunJson;
    /// <summary>当前运行快照 RunState：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId</summary>
    [DisplayName("当前运行快照RunState")]
    [Description("当前运行快照 RunState：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("RunJson", "当前运行快照 RunState：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId", "")]
    public String RunJson { get => _RunJson; set { if (OnPropertyChanging("RunJson", value)) { _RunJson = value; OnPropertyChanged("RunJson"); } } }

    private String _WorkspaceJson;
    /// <summary>工作区现场：Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets</summary>
    [DisplayName("工作区现场")]
    [Description("工作区现场：Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("WorkspaceJson", "工作区现场：Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets", "")]
    public String WorkspaceJson { get => _WorkspaceJson; set { if (OnPropertyChanging("WorkspaceJson", value)) { _WorkspaceJson = value; OnPropertyChanged("WorkspaceJson"); } } }

    private Int32 _MessageCount;
    /// <summary>消息数冗余（列表计数）</summary>
    [DisplayName("消息数冗余（列表计数）")]
    [Description("消息数冗余（列表计数）")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("MessageCount", "消息数冗余（列表计数）", "", DefaultValue = "0")]
    public Int32 MessageCount { get => _MessageCount; set { if (OnPropertyChanging("MessageCount", value)) { _MessageCount = value; OnPropertyChanged("MessageCount"); } } }

    private Int64 _LastEventSeq;
    /// <summary>事件水位（与事件表对账）</summary>
    [DisplayName("事件水位（与事件表对账）")]
    [Description("事件水位（与事件表对账）")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("LastEventSeq", "事件水位（与事件表对账）", "", DefaultValue = "0")]
    public Int64 LastEventSeq { get => _LastEventSeq; set { if (OnPropertyChanging("LastEventSeq", value)) { _LastEventSeq = value; OnPropertyChanged("LastEventSeq"); } } }

    private DateTime _CreateTime;
    /// <summary>创建时间</summary>
    [DisplayName("创建时间")]
    [Description("创建时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("CreateTime", "创建时间", "")]
    public DateTime CreateTime { get => _CreateTime; set { if (OnPropertyChanging("CreateTime", value)) { _CreateTime = value; OnPropertyChanged("CreateTime"); } } }

    private DateTime _UpdateTime;
    /// <summary>更新时间（列表倒序）</summary>
    [DisplayName("更新时间（列表倒序）")]
    [Description("更新时间（列表倒序）")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("UpdateTime", "更新时间（列表倒序）", "")]
    public DateTime UpdateTime { get => _UpdateTime; set { if (OnPropertyChanging("UpdateTime", value)) { _UpdateTime = value; OnPropertyChanged("UpdateTime"); } } }
    #endregion

    #region 获取/设置 字段值
    /// <summary>获取/设置 字段值</summary>
    /// <param name="name">字段名</param>
    /// <returns></returns>
    public override Object this[String name]
    {
        get => name switch
        {
            "Id" => _Id,
            "SessionId" => _SessionId,
            "Title" => _Title,
            "Mode" => _Mode,
            "Status" => _Status,
            "PluginId" => _PluginId,
            "SurfaceKey" => _SurfaceKey,
            "Surface" => _Surface,
            "AgentId" => _AgentId,
            "ModelId" => _ModelId,
            "Archived" => _Archived,
            "Deleted" => _Deleted,
            "ContextJson" => _ContextJson,
            "MessagesJson" => _MessagesJson,
            "RunJson" => _RunJson,
            "WorkspaceJson" => _WorkspaceJson,
            "MessageCount" => _MessageCount,
            "LastEventSeq" => _LastEventSeq,
            "CreateTime" => _CreateTime,
            "UpdateTime" => _UpdateTime,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToLong(); break;
                case "SessionId": _SessionId = Convert.ToString(value); break;
                case "Title": _Title = Convert.ToString(value); break;
                case "Mode": _Mode = Convert.ToString(value); break;
                case "Status": _Status = Convert.ToString(value); break;
                case "PluginId": _PluginId = Convert.ToString(value); break;
                case "SurfaceKey": _SurfaceKey = Convert.ToString(value); break;
                case "Surface": _Surface = Convert.ToString(value); break;
                case "AgentId": _AgentId = Convert.ToString(value); break;
                case "ModelId": _ModelId = Convert.ToString(value); break;
                case "Archived": _Archived = value.ToBoolean(); break;
                case "Deleted": _Deleted = value.ToBoolean(); break;
                case "ContextJson": _ContextJson = Convert.ToString(value); break;
                case "MessagesJson": _MessagesJson = Convert.ToString(value); break;
                case "RunJson": _RunJson = Convert.ToString(value); break;
                case "WorkspaceJson": _WorkspaceJson = Convert.ToString(value); break;
                case "MessageCount": _MessageCount = value.ToInt(); break;
                case "LastEventSeq": _LastEventSeq = value.ToLong(); break;
                case "CreateTime": _CreateTime = value.ToDateTime(); break;
                case "UpdateTime": _UpdateTime = value.ToDateTime(); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    #endregion

    #region 扩展查询
    /// <summary>根据自增主键查找</summary>
    /// <param name="id">自增主键</param>
    /// <returns>实体对象</returns>
    public static AgentSession FindById(Int64 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据会话ID（与AgentSessionEvent查找</summary>
    /// <param name="sessionId">会话ID（与AgentSessionEvent</param>
    /// <returns>实体对象</returns>
    public static AgentSession FindBySessionId(String sessionId)
    {
        if (sessionId.IsNullOrEmpty()) return null;

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.Find(e => e.SessionId.EqualIgnoreCase(sessionId));

        // 单对象缓存
        return Meta.SingleCache.GetItemWithSlaveKey(sessionId) as AgentSession;

        //return Find(_.SessionId == sessionId);
    }

    /// <summary>根据状态idle_running_planning_awaiting_plan_awaiting_approval_stuck_completed_cancelled查找</summary>
    /// <param name="status">状态idle_running_planning_awaiting_plan_awaiting_approval_stuck_completed_cancelled</param>
    /// <returns>实体列表</returns>
    public static IList<AgentSession> FindAllByStatus(String status)
    {
        if (status.IsNullOrEmpty()) return [];

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.FindAll(e => e.Status.EqualIgnoreCase(status));

        return FindAll(_.Status == status);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="status">状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled</param>
    /// <param name="pluginId">归属插件Id（列表隔离维度）</param>
    /// <param name="surfaceKey">嵌入面Key（列表隔离维度）</param>
    /// <param name="archived">是否已归档</param>
    /// <param name="deleted">是否软删（与内存 s.Deleted 对齐）</param>
    /// <param name="start">更新时间（列表倒序）开始</param>
    /// <param name="end">更新时间（列表倒序）结束</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<AgentSession> Search(String status, String pluginId, String surfaceKey, Boolean? archived, Boolean? deleted, DateTime start, DateTime end, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (!status.IsNullOrEmpty()) exp &= _.Status == status;
        if (!pluginId.IsNullOrEmpty()) exp &= _.PluginId == pluginId;
        if (!surfaceKey.IsNullOrEmpty()) exp &= _.SurfaceKey == surfaceKey;
        if (archived != null) exp &= _.Archived == archived;
        if (deleted != null) exp &= _.Deleted == deleted;
        exp &= _.UpdateTime.Between(start, end);
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得Agent会话主表（_api_agent会话真源字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>自增主键</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>会话ID（与 AgentSessionEvent.SessionId 关联；既有 AIChatMessage/AIChatSession/SessionEvent 同键跨库逻辑关联）</summary>
        public static readonly Field SessionId = FindByName("SessionId");

        /// <summary>标题</summary>
        public static readonly Field Title = FindByName("Title");

        /// <summary>模式 open/planned</summary>
        public static readonly Field Mode = FindByName("Mode");

        /// <summary>状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled</summary>
        public static readonly Field Status = FindByName("Status");

        /// <summary>归属插件Id（列表隔离维度）</summary>
        public static readonly Field PluginId = FindByName("PluginId");

        /// <summary>嵌入面Key（列表隔离维度）</summary>
        public static readonly Field SurfaceKey = FindByName("SurfaceKey");

        /// <summary>形态 page/panel</summary>
        public static readonly Field Surface = FindByName("Surface");

        /// <summary>选中的Agent</summary>
        public static readonly Field AgentId = FindByName("AgentId");

        /// <summary>选中的对话模型</summary>
        public static readonly Field ModelId = FindByName("ModelId");

        /// <summary>是否已归档</summary>
        public static readonly Field Archived = FindByName("Archived");

        /// <summary>是否软删（与内存 s.Deleted 对齐）</summary>
        public static readonly Field Deleted = FindByName("Deleted");

        /// <summary>AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras</summary>
        public static readonly Field ContextJson = FindByName("ContextJson");

        /// <summary>会话现场消息 AgentMessageDto[]（UI 恢复用）</summary>
        public static readonly Field MessagesJson = FindByName("MessagesJson");

        /// <summary>当前运行快照 RunState：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId</summary>
        public static readonly Field RunJson = FindByName("RunJson");

        /// <summary>工作区现场：Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets</summary>
        public static readonly Field WorkspaceJson = FindByName("WorkspaceJson");

        /// <summary>消息数冗余（列表计数）</summary>
        public static readonly Field MessageCount = FindByName("MessageCount");

        /// <summary>事件水位（与事件表对账）</summary>
        public static readonly Field LastEventSeq = FindByName("LastEventSeq");

        /// <summary>创建时间</summary>
        public static readonly Field CreateTime = FindByName("CreateTime");

        /// <summary>更新时间（列表倒序）</summary>
        public static readonly Field UpdateTime = FindByName("UpdateTime");

        static Field FindByName(String name) => Meta.Table.FindByName(name);
    }

    /// <summary>取得Agent会话主表（_api_agent会话真源字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>自增主键</summary>
        public const String Id = "Id";

        /// <summary>会话ID（与 AgentSessionEvent.SessionId 关联；既有 AIChatMessage/AIChatSession/SessionEvent 同键跨库逻辑关联）</summary>
        public const String SessionId = "SessionId";

        /// <summary>标题</summary>
        public const String Title = "Title";

        /// <summary>模式 open/planned</summary>
        public const String Mode = "Mode";

        /// <summary>状态 idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled</summary>
        public const String Status = "Status";

        /// <summary>归属插件Id（列表隔离维度）</summary>
        public const String PluginId = "PluginId";

        /// <summary>嵌入面Key（列表隔离维度）</summary>
        public const String SurfaceKey = "SurfaceKey";

        /// <summary>形态 page/panel</summary>
        public const String Surface = "Surface";

        /// <summary>选中的Agent</summary>
        public const String AgentId = "AgentId";

        /// <summary>选中的对话模型</summary>
        public const String ModelId = "ModelId";

        /// <summary>是否已归档</summary>
        public const String Archived = "Archived";

        /// <summary>是否软删（与内存 s.Deleted 对齐）</summary>
        public const String Deleted = "Deleted";

        /// <summary>AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras</summary>
        public const String ContextJson = "ContextJson";

        /// <summary>会话现场消息 AgentMessageDto[]（UI 恢复用）</summary>
        public const String MessagesJson = "MessagesJson";

        /// <summary>当前运行快照 RunState：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId</summary>
        public const String RunJson = "RunJson";

        /// <summary>工作区现场：Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets</summary>
        public const String WorkspaceJson = "WorkspaceJson";

        /// <summary>消息数冗余（列表计数）</summary>
        public const String MessageCount = "MessageCount";

        /// <summary>事件水位（与事件表对账）</summary>
        public const String LastEventSeq = "LastEventSeq";

        /// <summary>创建时间</summary>
        public const String CreateTime = "CreateTime";

        /// <summary>更新时间（列表倒序）</summary>
        public const String UpdateTime = "UpdateTime";
    }
    #endregion
}
