#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;
using System.Xml.Serialization;
using NewLife;
using NewLife.Data;
using NewLife.Log;
using NewLife.Model;
using NewLife.Reflection;
using NewLife.Threading;
using NewLife.Web;
using XCode;
using XCode.Cache;
using XCode.Configuration;
using XCode.DataAccessLayer;
using XCode.Membership;
using XCode.Shards;

namespace ForgeSelf.Api.Plugins.MemorySystem.Entities;

public partial class ContextThread : Entity<ContextThread>
{
    #region 对象操作
    // 控制最大缓存数量，Find/FindAll查询方法在表行数小于该值时走实体缓存
    private static Int32 MaxCacheCount = 1000;

    static ContextThread()
    {
        // 累加字段，生成 Update xx Set Count=Count+1234 Where xxx
        //var df = Meta.Factory.AdditionalFields;
        //df.Add(nameof(Status));

        // 过滤器 UserFilter、TimeFilter、IPFilter

        // 实体缓存
        // var ec = Meta.Cache;
        // ec.Expire = 60;
    }

    /// <summary>验证并修补数据，返回验证结果，或者通过抛出异常的方式提示验证失败。</summary>
    /// <param name="method">添删改方法</param>
    public override Boolean Valid(DataMethod method)
    {
        //if (method == DataMethod.Delete) return true;
        // 如果没有脏数据，则不需要进行任何处理
        if (!HasDirty) return true;

        // 这里验证参数范围，建议抛出参数异常，指定参数名，前端用户界面可以捕获参数异常并聚焦到对应的参数输入框
        if (Title.IsNullOrEmpty()) throw new ArgumentNullException(nameof(Title), "Title cannot be empty!");

        // 建议先调用基类方法，基类方法会做一些统一处理
        if (!base.Valid(method)) return false;

        // 在新插入数据或者修改了指定字段时进行修正

        return true;
    }

    ///// <summary>首次连接数据库时初始化数据，仅用于实体类重载，用户不应该调用该方法</summary>
    //[EditorBrowsable(EditorBrowsableState.Never)]
    //protected override void InitData()
    //{
    //    // InitData一般用于当数据表没有数据时添加一些默认数据，该实体类的任何第一次数据库操作都会触发该方法，默认异步调用
    //    if (Meta.Session.Count > 0) return;

    //    if (XTrace.Debug) XTrace.WriteLine("开始初始化ContextThread[工作脉络]数据……");

    //    var entity = new ContextThread();
    //    entity.Title = "abc";
    //    entity.SubjectKey = "abc";
    //    entity.WorkspacePath = "abc";
    //    entity.Status = 0;
    //    entity.Hypothesis = "abc";
    //    entity.Conclusion = "abc";
    //    entity.MemoryId = 0;
    //    entity.TodoTaskKey = "abc";
    //    entity.CreatedAt = DateTime.Now;
    //    entity.UpdatedAt = DateTime.Now;
    //    entity.ArchivedAt = DateTime.Now;
    //    entity.Insert();

    //    if (XTrace.Debug) XTrace.WriteLine("完成初始化ContextThread[工作脉络]数据！");
    //}

    ///// <summary>已重载。基类先调用Valid(true)验证数据，然后在事务保护内调用OnInsert</summary>
    ///// <returns></returns>
    //public override Int32 Insert()
    //{
    //    return base.Insert();
    //}

    ///// <summary>已重载。在事务保护范围内处理业务，位于Valid之后</summary>
    ///// <returns></returns>
    //protected override Int32 OnDelete()
    //{
    //    return base.OnDelete();
    //}
    #endregion

    #region 扩展属性
    /// <summary>关联事实ID</summary>
    [XmlIgnore, IgnoreDataMember, ScriptIgnore]
    public Memory Memory => Extends.Get(nameof(Memory), k => Memory.FindById(MemoryId));

    /// <summary>关联事实ID</summary>
    [Map(nameof(MemoryId), typeof(Memory), "Id")]
    public String MemoryTitle => Memory?.Title;
    #endregion

    #region 高级查询

    // Select Count(Id) as Id,SubjectKey From ContextThread Where CreateTime>'2020-01-24 00:00:00' Group By SubjectKey Order By Id Desc limit 20
    static readonly FieldCache<ContextThread> _SubjectKeyCache = new(nameof(SubjectKey))
    {
        //Where = _.CreateTime > DateTime.Today.AddDays(-30) & Expression.Empty
    };

    /// <summary>获取对象键列表，字段缓存10分钟，分组统计数据最多的前20种，用于魔方前台下拉选择</summary>
    /// <returns></returns>
    public static IDictionary<String, String> GetSubjectKeyList() => _SubjectKeyCache.FindAllName();

    // Select Count(Id) as Id,WorkspacePath From ContextThread Where CreateTime>'2020-01-24 00:00:00' Group By WorkspacePath Order By Id Desc limit 20
    static readonly FieldCache<ContextThread> _WorkspacePathCache = new(nameof(WorkspacePath))
    {
        //Where = _.CreateTime > DateTime.Today.AddDays(-30) & Expression.Empty
    };

    /// <summary>获取工作区路径列表，字段缓存10分钟，分组统计数据最多的前20种，用于魔方前台下拉选择</summary>
    /// <returns></returns>
    public static IDictionary<String, String> GetWorkspacePathList() => _WorkspacePathCache.FindAllName();
    #endregion

    #region 业务操作
    #endregion
}
