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
[BindIndex("IX_ThreadClip_ThreadId", false, "ThreadId")]
[BindTable("ThreadClip", Description = "脉络片段", ConnName = "MemorySystem", DbType = DatabaseType.None)]
public partial class ThreadClip
{
    #region 属性
    private Int64 _Id;
    /// <summary>片段ID</summary>
    [DisplayName("片段ID")]
    [Description("片段ID")]
    [DataObjectField(true, true, false, 0)]
    [BindColumn("Id", "片段ID", "")]
    public Int64 Id { get => _Id; set { if (OnPropertyChanging("Id", value)) { _Id = value; OnPropertyChanged("Id"); } } }

    private Int64 _ThreadId;
    /// <summary>脉络ID</summary>
    [DisplayName("脉络ID")]
    [Description("脉络ID")]
    [DataObjectField(false, false, false, 0)]
    [BindColumn("ThreadId", "脉络ID", "")]
    public Int64 ThreadId { get => _ThreadId; set { if (OnPropertyChanging("ThreadId", value)) { _ThreadId = value; OnPropertyChanged("ThreadId"); } } }

    private String _SourceKind;
    /// <summary>来源种类</summary>
    [DisplayName("来源种类")]
    [Description("来源种类")]
    [DataObjectField(false, false, true, 50)]
    [BindColumn("SourceKind", "来源种类", "")]
    public String SourceKind { get => _SourceKind; set { if (OnPropertyChanging("SourceKind", value)) { _SourceKind = value; OnPropertyChanged("SourceKind"); } } }

    private String _Ref;
    /// <summary>来源引用</summary>
    [DisplayName("来源引用")]
    [Description("来源引用")]
    [DataObjectField(false, false, true, 500)]
    [BindColumn("Ref", "来源引用", "")]
    public String Ref { get => _Ref; set { if (OnPropertyChanging("Ref", value)) { _Ref = value; OnPropertyChanged("Ref"); } } }

    private String _Excerpt;
    /// <summary>摘录</summary>
    [DisplayName("摘录")]
    [Description("摘录")]
    [DataObjectField(false, false, true, 2000)]
    [BindColumn("Excerpt", "摘录", "")]
    public String Excerpt { get => _Excerpt; set { if (OnPropertyChanging("Excerpt", value)) { _Excerpt = value; OnPropertyChanged("Excerpt"); } } }

    private String _Note;
    /// <summary>说明</summary>
    [DisplayName("说明")]
    [Description("说明")]
    [DataObjectField(false, false, true, 1000)]
    [BindColumn("Note", "说明", "")]
    public String Note { get => _Note; set { if (OnPropertyChanging("Note", value)) { _Note = value; OnPropertyChanged("Note"); } } }

    private DateTime _CreatedAt;
    /// <summary>创建时间</summary>
    [DisplayName("创建时间")]
    [Description("创建时间")]
    [DataObjectField(false, false, true, 0)]
    [BindColumn("CreatedAt", "创建时间", "")]
    public DateTime CreatedAt { get => _CreatedAt; set { if (OnPropertyChanging("CreatedAt", value)) { _CreatedAt = value; OnPropertyChanged("CreatedAt"); } } }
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
            "ThreadId" => _ThreadId,
            "SourceKind" => _SourceKind,
            "Ref" => _Ref,
            "Excerpt" => _Excerpt,
            "Note" => _Note,
            "CreatedAt" => _CreatedAt,
            _ => base[name]
        };
        set
        {
            switch (name)
            {
                case "Id": _Id = value.ToLong(); break;
                case "ThreadId": _ThreadId = value.ToLong(); break;
                case "SourceKind": _SourceKind = value?.ToString() ?? ""; break;
                case "Ref": _Ref = value?.ToString() ?? ""; break;
                case "Excerpt": _Excerpt = value?.ToString() ?? ""; break;
                case "Note": _Note = value?.ToString() ?? ""; break;
                case "CreatedAt": _CreatedAt = value.ToDateTime(); break;
                default: base[name] = value; break;
            }
        }
    }
    #endregion

    #region 关联映射
    #endregion

    #region 扩展查询
    /// <summary>根据片段ID查找</summary>
    /// <param name="id">片段ID</param>
    /// <returns>实体对象</returns>
    public static ThreadClip FindById(Int64 id)
    {
        if (id < 0) return null;

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.Find(e => e.Id == id);

        // 单对象缓存
        return Meta.SingleCache[id];

        //return Find(_.Id == id);
    }

    /// <summary>根据脉络ID查找</summary>
    /// <param name="threadId">脉络ID</param>
    /// <returns>实体列表</returns>
    public static IList<ThreadClip> FindAllByThreadId(Int64 threadId)
    {
        if (threadId < 0) return [];

        // 实体缓存
        if (Meta.Session.Count < MaxCacheCount) return Meta.Cache.FindAll(e => e.ThreadId == threadId);

        return FindAll(_.ThreadId == threadId);
    }
    #endregion

    #region 高级查询
    /// <summary>高级查询</summary>
    /// <param name="threadId">脉络ID</param>
    /// <param name="key">关键字</param>
    /// <param name="page">分页参数信息。可携带统计和数据权限扩展查询等信息</param>
    /// <returns>实体列表</returns>
    public static IList<ThreadClip> Search(Int64 threadId, String key, PageParameter page)
    {
        var exp = new WhereExpression();

        if (threadId >= 0) exp &= _.ThreadId == threadId;
        if (!key.IsNullOrEmpty()) exp &= SearchWhereByKeys(key);

        return FindAll(exp, page);
    }
    #endregion

    #region 字段名
    /// <summary>取得脉络片段字段信息的快捷方式</summary>
    public partial class _
    {
        /// <summary>片段ID</summary>
        public static readonly Field Id = FindByName("Id");

        /// <summary>脉络ID</summary>
        public static readonly Field ThreadId = FindByName("ThreadId");

        /// <summary>来源种类</summary>
        public static readonly Field SourceKind = FindByName("SourceKind");

        /// <summary>来源引用</summary>
        public static readonly Field Ref = FindByName("Ref");

        /// <summary>摘录</summary>
        public static readonly Field Excerpt = FindByName("Excerpt");

        /// <summary>说明</summary>
        public static readonly Field Note = FindByName("Note");

        /// <summary>创建时间</summary>
        public static readonly Field CreatedAt = FindByName("CreatedAt");

        static Field FindByName(String name) => Meta.Table.FindByName(name);
    }

    /// <summary>取得脉络片段字段名称的快捷方式</summary>
    public partial class __
    {
        /// <summary>片段ID</summary>
        public const String Id = "Id";

        /// <summary>脉络ID</summary>
        public const String ThreadId = "ThreadId";

        /// <summary>来源种类</summary>
        public const String SourceKind = "SourceKind";

        /// <summary>来源引用</summary>
        public const String Ref = "Ref";

        /// <summary>摘录</summary>
        public const String Excerpt = "Excerpt";

        /// <summary>说明</summary>
        public const String Note = "Note";

        /// <summary>创建时间</summary>
        public const String CreatedAt = "CreatedAt";
    }
    #endregion
}
