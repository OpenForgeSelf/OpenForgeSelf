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

/// <summary>{name}。Agent 会话现场事件流（一事件一行，append-only；Seq 会话内单调）</summary>
[Serializable]
[DataObject]
[Description("{name}。Agent 会话现场事件流（一事件一行，append-only；Seq 会话内单调）")]
[BindIndex("IU_AgentSessionEvent_SessionId_Seq", true, "SessionId,Seq")]
[BindIndex("IX_AgentSessionEvent_SessionId", false, "SessionId")]
[BindTable("AgentSessionEvent", Description = "Agent 会话现场事件流（一事件一行，append-only；Seq 会话内单调）", ConnName = "AIAgent", DbType = DatabaseType.None)]
public partial class AgentSessionEvent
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
    /// <summary>会话ID（关联 AgentSession.SessionId）</summary>
    [DisplayName("会话ID（关联AgentSession")]
    [Description("会话ID（关联 AgentSession.SessionId）")]
    [DataObjectField(false, false, false, 64)]
    [BindColumn("SessionId", "会话ID（关联 AgentSession.SessionId）", "", Master = true)]
    public String SessionId { get => _SessionId; set { if (OnPropertyChanging("SessionId", value)) { _SessionId = value; OnPropertyChanged("SessionId"); } } }

    private Int64 _Seq;
    /// <summary>会话内单调序号（= AgentEventDto.Seq）</summary>
    [DisplayName("会话内单调序号（=AgentEventDto")]
    [Description("会话内单调序号（= AgentEventDto.Seq）")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Seq", "会话内单调序号（= AgentEventDto.Seq）", "", DefaultValue = "0")]
    public Int64 Seq { get => _Seq; set { if (OnPropertyChanging("Seq", value)) { _Seq = value; OnPropertyChanged("Seq"); } } }

    private String _Type;
    /// <summary>事件类型 session.status/plan.proposed/tool.started/approval.required 等</summary>
    [DisplayName("事件类型session")]
    [Description("事件类型 session.status/plan.proposed/tool.started/approval.required 等")]
    [DataObjectField(false, false, true, 64)]
    [BindColumn("Type", "事件类型 session.status/plan.proposed/tool.started/approval.required 等", "")]
    public String Type { get => _Type; set { if (OnPropertyChanging("Type", value)) { _Type = value; OnPropertyChanged("Type"); } } }

    private String _RunId;
    /// <summary>所属执行实例</summary>
    [DisplayName("所属执行实例")]
    [Description("所属执行实例")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("RunId", "所属执行实例", "")]
    public String RunId { get => _RunId; set { if (OnPropertyChanging("RunId", value)) { _RunId = value; OnPropertyChanged("RunId"); } } }

    private DateTime _Ts;
    /// <summary>事件时间</summary>
    [DisplayName("事件时间")]
    [Description("事件时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("Ts", "事件时间", "")]
    public DateTime Ts { get => _Ts; set { if (OnPropertyChanging("Ts", value)) { _Ts = value; OnPropertyChanged("Ts"); } } }

    private String _PayloadJson;
    /// <summary>事件载荷 JSON</summary>
    [DisplayName("事件载荷JSON")]
    [Description("事件载荷 JSON")]
    [DataObjectField(false, false, true, -1)]
    [BindColumn("PayloadJson", "事件载荷 JSON", "")]
    public String PayloadJson { get => _PayloadJson; set { if (OnPropertyChanging("PayloadJson", value)) { _PayloadJson = value; OnPropertyChanged("PayloadJson"); } } }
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
            "Seq" => _Seq,
            "Type" => _Type,
            "RunId" => _RunId,
            "Ts" => _Ts,
            "PayloadJson" => _PayloadJson,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToLong(); break;
                case "SessionId": _SessionId = Convert.ToString(value); break;
                case "Seq": _Seq = value.ToLong(); break;
                case "Type": _Type = Convert.ToString(value); break;
                case "RunId": _RunId = Convert.ToString(value); break;
                case "Ts": _Ts = value.ToDateTime(); break;
                case "PayloadJson": _PayloadJson = Convert.ToString(value); break;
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
    public static AgentSessionEvent FindById(Int64 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据会话ID（关联AgentSession、会话内单调序号（=AgentEventDto查找</summary>
    /// <param name="sessionId">会话ID（关联AgentSession</param>
    /// <param name="seq">会话内单调序号（=AgentEventDto</param>
    /// <returns>实体对象</returns>
    public static AgentSessionEvent FindBySessionIdAndSeq(String sessionId, Int64 seq)
    {
        if (sessionId.IsNullOrEmpty()) return null;
        if (seq < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.Find(e => e.SessionId.EqualIgnoreCase(sessionId) && e.Seq == seq);

        return Find(_.SessionId == sessionId & _.Seq == seq);
    }

    /// <summary>根据会话ID（关联AgentSession查找</summary>
    /// <param name="sessionId">会话ID（关联AgentSession</param>
    /// <returns>实体列表</returns>
    public static IList<AgentSessionEvent> FindAllBySessionId(String sessionId)
    {
        if (sessionId.IsNullOrEmpty()) return [];

        // 实体缓存
        if (Meta.Session.Count < 1000) return Meta.Cache.FindAll(e => e.SessionId.EqualIgnoreCase(sessionId));

        return FindAll(_.SessionId == sessionId);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="seq">会话内单调序号（= AgentEventDto.Seq）</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<AgentSessionEvent> Search(Int64 seq, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (seq >= 0) exp &= _.Seq == seq;
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得Agent会话现场事件流（一事件一行字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>自增主键</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>会话ID（关联 AgentSession.SessionId）</summary>
        public static readonly Field SessionId = FindByName("SessionId");

        /// <summary>会话内单调序号（= AgentEventDto.Seq）</summary>
        public static readonly Field Seq = FindByName("Seq");

        /// <summary>事件类型 session.status/plan.proposed/tool.started/approval.required 等</summary>
        public static readonly Field Type = FindByName("Type");

        /// <summary>所属执行实例</summary>
        public static readonly Field RunId = FindByName("RunId");

        /// <summary>事件时间</summary>
        public static readonly Field Ts = FindByName("Ts");

        /// <summary>事件载荷 JSON</summary>
        public static readonly Field PayloadJson = FindByName("PayloadJson");

        static Field FindByName(String name) => Meta.Table.FindByName(name);
    }

    /// <summary>取得Agent会话现场事件流（一事件一行字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>自增主键</summary>
        public const String Id = "Id";

        /// <summary>会话ID（关联 AgentSession.SessionId）</summary>
        public const String SessionId = "SessionId";

        /// <summary>会话内单调序号（= AgentEventDto.Seq）</summary>
        public const String Seq = "Seq";

        /// <summary>事件类型 session.status/plan.proposed/tool.started/approval.required 等</summary>
        public const String Type = "Type";

        /// <summary>所属执行实例</summary>
        public const String RunId = "RunId";

        /// <summary>事件时间</summary>
        public const String Ts = "Ts";

        /// <summary>事件载荷 JSON</summary>
        public const String PayloadJson = "PayloadJson";
    }
    #endregion
}
