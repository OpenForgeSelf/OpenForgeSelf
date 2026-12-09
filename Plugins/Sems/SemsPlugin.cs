using ForgeSelf.Abstractions;
using ForgeSelf.Core;
using ForgeSelf.Api.Plugins.Sems.Services;
using Microsoft.Extensions.DependencyInjection;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.Sems;

public class SemsPlugin : IPlugin
{
    public List<IMenuExtension> MenuExtensions { get; } = new();
    public List<IToolFunctionExtension> ToolExtensions { get; } = new();

    public void Apply(IContext ctx)
    {
        var pluginId = ctx.Get<PluginMetadata>()?.Id ?? "";
        XTrace.Log.Info("[SemsPlugin] 初始化软件工程管理系统插件");

        var services = ctx.Get<IServiceCollection>();
        services?.AddScoped<IProjectService, ProjectService>();
        // 运行管理（进程启停/检测）为内存会话单例（宿主重启清空，NFR-3）
        services?.AddSingleton<IRunnerService, RunnerService>();
        // 规格服务（B1）：规格文件落插件数据目录，只追加，不改数据库结构
        services?.AddScoped<ISpecService, SpecService>();
        // 工程插件只读查询（F19）：扫描项目根 package.json，不改 22 个 sems_* 工具注册
        services?.AddScoped<IEngineeringPluginService, EngineeringPluginService>();
        // Git 状态只读服务（需求 03-git-panel）：经 git CLI 取工作区状态，零写操作
        services?.AddScoped<IGitStatusService, GitStatusService>();
        // Git 分支管理（需求 04-git-branches）：列表/创建/切换/删除，经 git CLI 参数列表传递
        services?.AddScoped<IGitBranchService, GitBranchService>();
        // Git 远端同步（需求 05-git-remote）：fetch/push/pull --ff-only，操作后回读状态；仅 HTTP，不加 MCP 工具
        services?.AddScoped<IGitRemoteService, GitRemoteService>();

        RegisterMenuExtensions(pluginId);
        RegisterToolExtensions(pluginId, ctx);

        XTrace.Log.Info("[SemsPlugin] 初始化完成");
    }

    /// <summary>
    /// 注册 sems 对外能力工具（23 个 <c>sems_*</c>）：宿主 ExtensionPointManager 反射收集本列表 →
    /// 写入宿主 IToolRegistry → 经 mcp-center 的 list_tools 枚举、universal_tool 转发调用。
    /// 工具一律委托插件服务层（IProjectService / IRunnerService），与自带界面的 HTTP 端点共用同一实现。
    /// </summary>
    private void RegisterToolExtensions(string pluginId, IServiceProvider services)
    {
        ToolExtensions.Add(new SemsListProjectsToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsRegisterProjectToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsUpdateProjectToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsRemoveProjectToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsListCommandsToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsAddCommandToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsUpdateCommandToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsDeleteCommandToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsListRunsToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsCheckRunsToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsRunCommandToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsStopCommandToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsStopRunToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsCreateSpecToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsAddSpecVersionToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsGetSpecToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsListSpecsToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsLinkSpecToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsListSpecLinksToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsFindSpecByRefToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsLinkSpecCaseToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsGetSpecCoverageToolFunction(pluginId, services));
        // Git 状态（需求 03-git-panel，第 23 个）：只读，root 必填，委托 IGitStatusService
        ToolExtensions.Add(new SemsGitStatusToolFunction(pluginId, services));
        ToolExtensions.Add(new SemsGitLogToolFunction(pluginId, services));

        XTrace.Log.Debug("[SemsPlugin] 已注册 {0} 个对外工具（sems_*）", ToolExtensions.Count);
    }

    private void RegisterMenuExtensions(string pluginId)
    {
        MenuExtensions.Add(new SemsMenuExtension
        {
            Id = "sems.menu.main",
            Name = "软件工程管理",
            PluginId = pluginId,
            Icon = "fa-diagram-project",
            Path = "/sems",
            Order = 150,
            ParentId = null
        });

        XTrace.Log.Debug("[SemsPlugin] 已注册菜单扩展点");
    }
}

public class SemsMenuExtension : IMenuExtension
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PluginId { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int Order { get; set; }
    public string? ParentId { get; set; }
    public IReadOnlyList<IMenuExtension>? Children { get; set; }
}