#nullable disable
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

namespace ForgeSelf.Api.Plugins.MemorySystem.Entities;

/// <summary>{name}。</summary>
[Serializable]
[DataObject]
[Description("{name}。")]
[BindIndex("IX_ContextThread_Status", false, "Status")]
[BindIndex("IX_ContextThread_SubjectKey", false, "SubjectKey")]
[BindIndex("IX_ContextThread_WorkspacePath", false, "WorkspacePath")]
[BindTable("ContextThread", Description = "工作脉络", ConnName = "MemorySystem", DbType = DatabaseType.None)]
public partial class ContextThread
{
    #region 属性
    private Int64 _Id;
    /// <summary>脉络ID</summary>
    [DisplayName("脉络ID")]
    [Description("脉络ID")]
    [DataObjectField(true, true, false, 0)]
    [BindColumn("Id", "脉络ID", "")]
    public Int64 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private String _Title;
    /// <summary>标题</summary>
    [DisplayName("标题")]
    [Description("标题")]
    [DataObjectField(false, false, false, 200)]
    [BindColumn("Title", "标题", "", Master = true)]
    public String Title { get => _Title; set { if (OnPropertyChanging("Title", value)) { _Title = value; OnPropertyChanged("Title"); } } }

    private String _SubjectKey;
    /// <summary>对象键</summary>
    [DisplayName("对象键")]
    [Description("对象键")]
    [DataObjectField(false, false, true, 200)]
    [BindColumn("SubjectKey", "对象键", "")]
    public String SubjectKey { get => _SubjectKey; set { if (OnPropertyChanging("SubjectKey", value)) { _SubjectKey = value; OnPropertyChanged("SubjectKey"); } } }

    private String _WorkspacePath;
    /// <summary>工作区路径</summary>
    [DisplayName("工作区路径")]
    [Description("工作区路径")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("WorkspacePath", "工作区路径", "")]
    public String WorkspacePath { get => _WorkspacePath; set { if (OnPropertyChanging("WorkspacePath", value)) { _WorkspacePath = value; OnPropertyChanged("WorkspacePath"); } } }

    private Int32 _Status;
    /// <summary>状态</summary>
    [DisplayName("状态")]
    [Description("状态")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("Status", "状态", "", DefaultValue = "0")]
    public Int32 Status { get => _Status; set { if (OnPropertyChanging("Status", value)) { _Status = value; OnPropertyChanged("Status"); } } }

    private String _Hypothesis;
    /// <summary>假设</summary>
    [DisplayName("假设")]
    [Description("假设")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("Hypothesis", "假设", "")]
    public String Hypothesis { get => _Hypothesis; set { if (OnPropertyChanging("Hypothesis", value)) { _Hypothesis = value; OnPropertyChanged("Hypothesis"); } } }

    private String _Conclusion;
    /// <summary>结论</summary>
    [DisplayName("结论")]
    [Description("结论")]
    [DataObjectField(false, false, true, 4000)]
    [BindColumn("Conclusion", "结论", "")]
    public String Conclusion { get => _Conclusion; set { if (OnPropertyChanging("Conclusion", value)) { _Conclusion = value; OnPropertyChanged("Conclusion"); } } }

    private Int64 _MemoryId;
    /// <summary>关联事实ID</summary>
    [DisplayName("关联事实ID")]
    [Description("关联事实ID")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("MemoryId", "关联事实ID", "")]
    public Int64 MemoryId { get => _MemoryId; set { if (OnPropertyChanging("MemoryId", value)) { _MemoryId = value; OnPropertyChanged("MemoryId"); } } }

    private String _TodoTaskKey;
    /// <summary>待办键</summary>
    [DisplayName("待办键")]
    [Description("待办键")]
    [DataObjectField(false, false, true, 100)]
    [BindColumn("TodoTaskKey", "待办键", "")]
    public String TodoTaskKey { get => _TodoTaskKey; set { if (OnPropertyChanging("TodoTaskKey", value)) { _TodoTaskKey = value; OnPropertyChanged("TodoTaskKey"); } } }

    private DateTime _CreatedAt;
    /// <summary>创建时间</summary>
    [DisplayName("创建时间")]
    [Description("创建时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("CreatedAt", "创建时间", "")]
    public DateTime CreatedAt { get => _CreatedAt; set { if (OnPropertyChanging("CreatedAt", value)) { _CreatedAt = value; OnPropertyChanged("CreatedAt"); } } }

    private DateTime _UpdatedAt;
    /// <summary>更新时间</summary>
    [DisplayName("更新时间")]
    [Description("更新时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("UpdatedAt", "更新时间", "")]
    public DateTime UpdatedAt { get => _UpdatedAt; set { if (OnPropertyChanging("UpdatedAt", value)) { _UpdatedAt = value; OnPropertyChanged("UpdatedAt"); } } }

    private DateTime _ArchivedAt;
    /// <summary>归档时间</summary>
    [DisplayName("归档时间")]
    [Description("归档时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("ArchivedAt", "归档时间", "")]
    public DateTime ArchivedAt { get => _ArchivedAt; set { if (OnPropertyChanging("ArchivedAt", value)) { _ArchivedAt = value; OnPropertyChanged("ArchivedAt"); } } }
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
            "Title" => _Title,
            "SubjectKey" => _SubjectKey,
            "WorkspacePath" => _WorkspacePath,
            "Status" => _Status,
            "Hypothesis" => _Hypothesis,
            "Conclusion" => _Conclusion,
            "MemoryId" => _MemoryId,
            "TodoTaskKey" => _TodoTaskKey,
            "CreatedAt" => _CreatedAt,
            "UpdatedAt" => _UpdatedAt,
            "ArchivedAt" => _ArchivedAt,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToLong(); break;
                case "Title": _Title = value?.ToString() ?? ""; break;
                case "SubjectKey": _SubjectKey = value?.ToString() ?? ""; break;
                case "WorkspacePath": _WorkspacePath = value?.ToString() ?? ""; break;
                case "Status": _Status = value.ToInt(); break;
                case "Hypothesis": _Hypothesis = value?.ToString() ?? ""; break;
                case "Conclusion": _Conclusion = value?.ToString() ?? ""; break;
                case "MemoryId": _MemoryId = value.ToLong(); break;
                case "TodoTaskKey": _TodoTaskKey = value?.ToString() ?? ""; break;
                case "CreatedAt": _CreatedAt = value.ToDateTime(); break;
                case "UpdatedAt": _UpdatedAt = value.ToDateTime(); break;
                case "ArchivedAt": _ArchivedAt = value.ToDateTime(); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    #endregion

    #region 扩展查询
    /// <summary>根据脉络ID查找</summary>
    /// <param name="id">脉络ID</param>
    /// <returns>实体对象</returns>
    public static ContextThread FindById(Int64 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据状态查找</summary>
    /// <param name="status">状态</param>
    /// <returns>实体列表</returns>
    public static IList<ContextThread> FindAllByStatus(Int32 status)
    {
        if (status < 0) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.Status == status);

        return FindAll(_.Status == status);
    }

    /// <summary>根据对象键查找</summary>
    /// <param name="subjectKey">对象键</param>
    /// <returns>实体列表</returns>
    public static IList<ContextThread> FindAllBySubjectKey(String subjectKey)
    {
        if (subjectKey.IsNullOrEmpty()) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.SubjectKey.EqualIgnoreCase(subjectKey));

        return FindAll(_.SubjectKey == subjectKey);
    }

    /// <summary>根据工作区路径查找</summary>
    /// <param name="workspacePath">工作区路径</param>
    /// <returns>实体列表</returns>
    public static IList<ContextThread> FindAllByWorkspacePath(String workspacePath)
    {
        if (workspacePath.IsNullOrEmpty()) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.WorkspacePath.EqualIgnoreCase(workspacePath));

        return FindAll(_.WorkspacePath == workspacePath);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="subjectKey">对象键</param>
    /// <param name="workspacePath">工作区路径</param>
    /// <param name="status">状态</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<ContextThread> Search(String subjectKey, String workspacePath, Int32 status, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (!subjectKey.IsNullOrEmpty()) exp &= _.SubjectKey == subjectKey;
        if (!workspacePath.IsNullOrEmpty()) exp &= _.WorkspacePath == workspacePath;
        if (status >= 0) exp &= _.Status == status;
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得工作脉络字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>脉络ID</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>标题</summary>
        public static readonly Field Title = FindByName("Title");

        /// <summary>对象键</summary>
        public static readonly Field SubjectKey = FindByName("SubjectKey");

        /// <summary>工作区路径</summary>
        public static readonly Field WorkspacePath = FindByName("WorkspacePath");

        /// <summary>状态</summary>
        public static readonly Field Status = FindByName("Status");

        /// <summary>假设</summary>
        public static readonly Field Hypothesis = FindByName("Hypothesis");

        /// <summary>结论</summary>
        public static readonly Field Conclusion = FindByName("Conclusion");

        /// <summary>关联事实ID</summary>
        public static readonly Field MemoryId = FindByName("MemoryId");

        /// <summary>待办键</summary>
        public static readonly Field TodoTaskKey = FindByName("TodoTaskKey");

        /// <summary>创建时间</summary>
        public static readonly Field CreatedAt = FindByName("CreatedAt");

        /// <summary>更新时间</summary>
        public static readonly Field UpdatedAt = FindByName("UpdatedAt");

        /// <summary>归档时间</summary>
        public static readonly Field ArchivedAt = FindByName("ArchivedAt");

        static Field FindByName(String name) => Meta.Table.FindByName(name);
    }

    /// <summary>取得工作脉络字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>脉络ID</summary>
        public const String Id = "Id";

        /// <summary>标题</summary>
        public const String Title = "Title";

        /// <summary>对象键</summary>
        public const String SubjectKey = "SubjectKey";

        /// <summary>工作区路径</summary>
        public const String WorkspacePath = "WorkspacePath";

        /// <summary>状态</summary>
        public const String Status = "Status";

        /// <summary>假设</summary>
        public const String Hypothesis = "Hypothesis";

        /// <summary>结论</summary>
        public const String Conclusion = "Conclusion";

        /// <summary>关联事实ID</summary>
        public const String MemoryId = "MemoryId";

        /// <summary>待办键</summary>
        public const String TodoTaskKey = "TodoTaskKey";

        /// <summary>创建时间</summary>
        public const String CreatedAt = "CreatedAt";

        /// <summary>更新时间</summary>
        public const String UpdatedAt = "UpdatedAt";

        /// <summary>归档时间</summary>
        public const String ArchivedAt = "ArchivedAt";
    }
    #endregion
}
