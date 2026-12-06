using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AgentHub.Entities;
using ForgeSelf.Api.Plugins.AgentHub.Profiles;
using ForgeSelf.Api.Plugins.AgentHub.Services;
using ForgeSelf.Api.Plugins.AgentHub.Tools;
using ForgeSelf.Core;
using Microsoft.Extensions.DependencyInjection;
using NewLife;
using NewLife.Log;
// B5（041）：Abstractions 新增了 Agent 运行时注册表契约 IAgentRegistry，
// 与本插件既有的「Agent 注册中心」IAgentRegistry 同名。本文件用的是本插件的注册中心，故显式别名消歧。
using IAgentRegistry = ForgeSelf.Api.Plugins.AgentHub.Services.IAgentRegistry;

namespace ForgeSelf.Api.Plugins.AgentHub;

/// <summary>
/// Agent 中枢插件：外部 Agent 注册表 + 统一委派总线。
/// CLI 只是交互口之一，ACP / 长驻 HTTP 服务 / SDK 同为一级公民。
/// </summary>
public class AgentHubPlugin : IPlugin
{
    public List<IMenuExtension> MenuExtensions { get; private set; } = new();
    public List<IToolFunctionExtension> ToolExtensions { get; private set; } = new();

    /// <summary>插件 ID（供 transport 等内部组件取 profile 用）</summary>
    public const String PluginIdConst = "agent-hub";

    public void Apply(IContext ctx)
    {
        var pluginId = ctx.Get<PluginMetadata>()?.Id ?? "";
        XTrace.Log.Info("初始化 Agent 中枢插件");

        var services = ctx.Get<IServiceCollection>();
        if (services != null)
        {
            // 插件数据目录（{数据根}/Plugins/agent-hub/）：设置等随数据走的文件放这里，发布覆盖不影响
            var dataDir = ctx.EnsurePluginDataDirectory();
            RegisterServices(services, dataDir);
        }

        RegisterMenuExtensions(pluginId);
        RegisterTools(pluginId, ctx);

        // 确保表已创建（宿主 XCodeConfig 会经反射统一建表，这里触发实体元数据加载）
        EnsureTablesCreated();

        // PILOT-054：向兄弟插件提供「把任务交给 agent 执行」的能力接缝（契约 IAgentDelegation 定义在 Abstractions）。
        // 传插件容器本身而不是在 Apply 里 BuildServiceProvider 另起容器：后者会造出第二份 PermissionBroker/
        // AgentRegistry 单例，导致「接缝发起的任务」与「控制器审批面板」不是同一份待审批队列（G2 人在回路失灵）。
        // 提供即 effect，插件卸载时共享表条目自动摘除（见 ForgeSelf.Core.IContext.Register 注释）。
        ctx.Register<IAgentDelegation>(new AgentDelegationProvider(ctx));
        XTrace.Log.Info("Agent 中枢插件已提供 IAgentDelegation 能力接缝");

        // P3：IAgentRuntime 同实例 → 宿主 DI + ctx.Register；消费者每次 Get，禁止字段缓存。
        // Worker 清理由 Effect：卸载时 Dispose OarWorkerClient（杀进程树）。
        var runtimeProvider = new AgentHubRuntimeProvider(ctx);
        services?.AddSingleton(runtimeProvider);
        services?.AddSingleton<IAgentRuntime>(runtimeProvider);
        ctx.Register<IAgentRuntime>(runtimeProvider);
        ctx.Effect(() => new OarWorkerCleanup(ctx));
        XTrace.Log.Info("Agent 中枢插件已提供 IAgentRuntime 能力接缝");

        // G5：宿主启动即收尾——把库里遗留的非终态任务标为 Interrupted
        RecoverOrphanTasks(ctx);

        XTrace.Log.Info("Agent 中枢插件初始化完成");
    }

    /// <summary>注册插件服务</summary>
    /// <param name="dataDir">插件数据目录（设置文件等随数据走）</param>
    private static void RegisterServices(IServiceCollection services, String dataDir)
    {
        // profile 加载器：进程级单例。必须在注册时加载，否则运行期 Get 永远是空缓存。
        services.AddSingleton(_ => ProfileLoader.CreateLoaded(Path.Combine(dataDir, "Profiles")));

        // 注册表与权限中枢：单例（内部维护跨任务状态）
        services.AddSingleton<IAgentRegistry, AgentRegistry>();
        services.AddSingleton<PermissionBroker>();

        // 插件设置：config.json 持久化（附加扫描目录），进程级单例，探测服务消费
        services.AddSingleton(new AgentHubSettingsStore(Path.Combine(dataDir, "config.json")));

        // 探测服务：单例（无状态）
        services.AddSingleton<IAgentProbeService, AgentProbeService>();

        // transport 注册表：按 AccessPoint.Transport 选路（Cli|Oar）；禁止再 DI 单一 IAgentTransport
        services.AddSingleton<CliTransport>();
        services.AddSingleton(ResolveOarWorkerOptions);
        services.AddSingleton<OarWorkerClient>();
        services.AddSingleton<AgentSessionManager>();
        services.AddSingleton<AgentRuntimeEventStore>();
        services.AddSingleton<OarTransport>();
        services.AddSingleton<IAgentTransportRegistry>(sp =>
        {
            var reg = new AgentTransportRegistry();
            reg.Register(sp.GetRequiredService<CliTransport>());
            reg.Register(sp.GetRequiredService<OarTransport>());
            return reg;
        });
        // 兼容旧解析：默认 Cli（测试/遗留注入点）
        services.AddSingleton<IAgentTransport>(sp => sp.GetRequiredService<CliTransport>());

        // 运行时会话状态跨请求（工具 + SSE 都要看），必须单例。
        // IProjectRegistry 是宿主 seed 的软依赖：agent 委派的工作目录回流共享项目清单（与 sems 同源）；
        // 经 sp 解析（ctx 在 Apply 期尚未 seed，届时取不到），缺失时传 null（委派不依赖清单）。
        services.AddSingleton(sp => new DelegationRuntime(
            sp.GetRequiredService<IAgentRegistry>(),
            sp.GetRequiredService<ProfileLoader>(),
            sp.GetRequiredService<PermissionBroker>(),
            sp.GetRequiredService<IAgentTransportRegistry>(),
            sp.GetRequiredService<AgentSessionManager>(),
            projects: sp.GetService<IProjectRegistry>()));

        XTrace.Log.Debug("Agent 中枢插件已注册服务：ProfileLoader / AgentRegistry / PermissionBroker / AgentProbeService / TransportRegistry(Cli+Oar) / OarWorkerClient / AgentSessionManager / AgentRuntimeEventStore / DelegationRuntime / AgentHubSettingsStore");
    }

    /// <summary>
    /// 解析 RuntimeWorker 启动选项：优先环境变量，其次插件数据目录与相对插件目录的 dist/index.js
    /// （dist 由打包时构建、随包发布，见 RuntimeWorker/package.json build 脚本与 package-plugin.ps1）。
    /// 找不到入口时仍注册 OarTransport——调用时 Available=false，CLI 不受影响。
    /// </summary>
    private static OarWorkerClientOptions ResolveOarWorkerOptions(IServiceProvider sp)
    {
        var opts = new OarWorkerClientOptions();
        var node = Environment.GetEnvironmentVariable("FORGESELF_OAR_NODE");
        if (!node.IsNullOrEmpty()) opts.NodeExecutable = node!;

        var entry = Environment.GetEnvironmentVariable("FORGESELF_OAR_WORKER_ENTRY");
        if (entry.IsNullOrEmpty())
        {
            // 1) 插件数据目录（历史上在线安装落点；老数据兼容）
            var dataDir = TryGetPluginDataDir(sp);
            if (dataDir != null)
            {
                var p = Path.Combine(dataDir, "RuntimeWorker", "dist", "index.js");
                if (File.Exists(p)) entry = p;
            }

            // 2) 随包产物：相对当前程序基目录向上探测 Plugins/AgentHub/RuntimeWorker/dist/index.js
            if (entry.IsNullOrEmpty())
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir != null)
                {
                    var p = Path.Combine(dir.FullName, "Plugins", "AgentHub", "RuntimeWorker", "dist", "index.js");
                    if (File.Exists(p))
                    {
                        entry = p;
                        break;
                    }

                    dir = dir.Parent;
                }
            }
        }

        opts.WorkerEntryPath = entry ?? String.Empty;
        if (!opts.WorkerEntryPath.IsNullOrEmpty())
            opts.WorkingDirectory = Path.GetDirectoryName(opts.WorkerEntryPath);
        return opts;
    }

    /// <summary>取插件数据目录：从 settings store 的 config.json 路径反推（注册时同源构造，避免重复推导规则）。</summary>
    private static String? TryGetPluginDataDir(IServiceProvider sp)
    {
        try
        {
            var configPath = sp.GetService<AgentHubSettingsStore>()?.ConfigPath;
            var dir = configPath.IsNullOrEmpty() ? null : Path.GetDirectoryName(configPath);
            return dir.IsNullOrEmpty() ? null : dir;
        }
        catch { return null; }
    }

    /// <summary>注册 AI 工具扩展（供 AIAgent 调用）</summary>
    private void RegisterTools(String pluginId, IServiceProvider services)
    {
        ToolExtensions.Add(new ListAgentsTool(pluginId, services));
        ToolExtensions.Add(new DelegateTaskTool(pluginId, services));
        ToolExtensions.Add(new GetTaskResultTool(pluginId, services));
        ToolExtensions.Add(new CancelTaskTool(pluginId, services));
        ToolExtensions.Add(new AskAgentTool(pluginId, services));

        XTrace.Log.Debug("Agent 中枢插件已注册 {0} 个工具函数", ToolExtensions.Count);
    }

    /// <summary>宿主启动收尾：遗留任务/会话标记 Interrupted（G5）</summary>
    private static void RecoverOrphanTasks(IServiceProvider services)
    {
        try
        {
            var runtime = services.GetService<DelegationRuntime>();
            runtime?.RecoverOrphans();
            var sessions = services.GetService<AgentSessionManager>();
            sessions?.InterruptOpenSessions();
        }
        catch (Exception ex)
        {
            // 收尾失败不应阻断宿主启动（表可能尚未建好）
            XTrace.Log.Warn("Agent 中枢插件启动收尾失败（不影响宿主启动）: {0}", ex.Message);
        }
    }

    private void RegisterMenuExtensions(string pluginId)
    {
        MenuExtensions.Add(new AgentHubMenuExtension
        {
            Id = "agent-hub.menu.main",
            Name = "Agent 中枢",
            PluginId = pluginId,
            Icon = "fa-sitemap",
            Path = "/agent-hub",
            Order = 260,
            ParentId = null
        });

        XTrace.Log.Debug("Agent 中枢插件已注册菜单扩展点");
    }

    /// <summary>
    /// 确保 AgentHub 的库与表就绪。
    /// 实现见 <see cref="Data.AgentHubTables.EnsureCreated"/>（单一真源，测试侧共用）——
    /// 插件 Apply 早于宿主建库，必须自行触发一次连接让 XCode 完成建表，详见该类注释。
    /// </summary>
    private static void EnsureTablesCreated()
    {
        if (!Data.AgentHubTables.EnsureCreated())
            XTrace.Log.Warn("Agent 中枢插件数据库初始化未成功，委派功能可能不可用");
    }
}

/// <summary>Agent 中枢菜单扩展。</summary>
public class AgentHubMenuExtension : IMenuExtension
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

/// <summary>插件卸载时 Dispose 共享 <see cref="OarWorkerClient"/>（杀 Worker 进程树）。</summary>
file sealed class OarWorkerCleanup : IDisposable
{
    private readonly IServiceProvider _ctx;
    private Boolean _done;

    public OarWorkerCleanup(IServiceProvider ctx) => _ctx = ctx;

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        try
        {
            var client = AgentHubDi.ResolveHost<OarWorkerClient>(_ctx);
            client?.Dispose();
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[AgentHub] 卸载时清理 OarWorkerClient 失败: {0}", ex.Message);
        }
    }
}
