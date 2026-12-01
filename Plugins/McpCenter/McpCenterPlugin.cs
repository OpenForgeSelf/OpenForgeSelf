using ForgeSelf.Abstractions;
using ForgeSelf.Core;
using ForgeSelf.Api.Plugins.McpCenter.Services;
using Microsoft.Extensions.DependencyInjection;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.McpCenter;

/// <summary>
/// MCP 中心插件（v2.1.0，前身 mcp-gateway v1.0.0 更名 + 整合宿主 mcp-tools）：
/// ① 对外 MCP 服务端——暴露独立 MCP 端口，对外仅 1 个万能工具（universal_tool），
///    入参 {tool, parameters} 经宿主 IToolRegistry 转发调用本项目全部工具；
/// ② 外部 MCP 客户端（v2.1.0）——按标准 MCP 协议（stdio / Streamable HTTP / 旧版 HTTP+SSE 全传输格式）
///    连接外部 MCP 服务器，外部工具经 universal_tool 的 mcp.<服务器id>.<工具名> 命名空间统一转发；
/// ③ 外部 MCP 服务器/工具管理（迁自宿主 mcp-tools：McpController/api/mcp + McpService）；
/// ④ 网关配置 API（api/mcp-center/config：查看/修改地址·端口·令牌，热重启内置服务器）。
/// 生命周期自管理（铁律 14）：Apply 内幂等启动自托管 Kestrel + 外部连接管理器；ctx.Effect 注册停止器，
/// 插件卸载/热重载时 Fiber 逆序释放先停服务器/断外部连接再卸载程序集。
/// </summary>
public class McpCenterPlugin : IPlugin
{
    public const string ServerName = "ForgeSelf McpCenter";

    /// <summary>
    /// 工具函数扩展点（v2.1.0 网关能力）：list_tools 枚举工具。
    /// 属性暴露 = 宿主 ExtensionPointManager.DiscoverExtensionsFromPlugin 自动发现并注册进
    /// 宿主 ToolRegistry（装配期宿主级 registry 可用；勿在 Apply 里手动 RegisterTool，
    /// 装配期 ctx.Get&lt;IToolRegistry&gt;() 为 null）；热重载时自动注销，无需手动清理。
    /// </summary>
    public List<IToolFunctionExtension> ToolExtensions { get; } = new();

    private McpGatewayServer? _server;

    public void Apply(IContext ctx)
    {
        var pluginId = ctx.Get<PluginMetadata>()?.Id ?? "";
        XTrace.Log.Info("[McpCenter] 初始化 MCP 中心插件（id={0}）", pluginId);

        try
        {
            var dataDir = ctx.EnsurePluginDataDirectory();
            var config = McpGatewayConfig.Load(dataDir);
            var version = (typeof(McpCenterPlugin).Assembly.GetName().Version?.ToString(3)) ?? "2.0.0";

            // v2.1.0 网关能力：工具清单枚举工具（list_tools）——供 universal_tool 转发「发现工具」。
            // 工具实例经 ToolExtensions 属性由宿主自动注册进 ToolRegistry（见属性注释）。
            ToolExtensions.Add(new ListToolsToolFunction(ctx));

            // 2026-10-28 工具命名空间统一（ADR-004 / pilot 2026-10-28-tool-namespace-ownership）：
            // 平台公共工具自 AIAgent 迁入本插件（与插件主功能无直接关系的基础工具归 MCP 中心，02-spec FR-3）。
            // mcp-center 整插件豁免前缀（用户拍板 2026-10-28 17:29「mcp中心的工具不用前缀，是特殊例外」）：
            // universal_tool / search_tools / run_terminal_command = 平台保留名；
            // get_current_time / calculate 用原名（ToolNamespace.ExemptPluginId）。见 Services/PublicTools/。
            // 文件三件套已迁 file-tools（2026-10-28 归属修订轮，用户拍板文件域归一；名字仍为平台保留名）。
            ToolExtensions.Add(new UniversalTool(ctx));
            ToolExtensions.Add(new SearchToolsToolFunction(ctx));
            ToolExtensions.Add(new RunTerminalCommandTool(ctx));
            ToolExtensions.Add(new GetCurrentTimeToolFunction());
            ToolExtensions.Add(new CalculateToolFunction());

            // 软依赖：宿主 IToolRegistry——装配期 ctx 解析不到（见 ListToolsToolFunction 注释），
            // 改运行期惰性访问；拿不到则 McpService 降级为仅预置数据，网关照常启动（修复 2026-10-16 每查刷 Warn）
            var mcpService = McpService.WithDeferredRegistry(() => ctx.Get<IToolRegistry>());

            // v2.1.0 外部 MCP 客户端：配置存储 + 连接管理器（转发器路由 mcp.<id>.<tool> 依赖）
            // v2.5.2：传入与 Runtime 共享的同一 config 实例——页面改执行超时后，下次建连/重连 lazy 读到新值
            var externalStore = new ExternalServersStore(dataDir);
            var clientManager = new McpClientManager(externalStore, config);

            var forwarder = new UniversalToolForwarder(ctx, clientManager);
            // 传输层与协议协商已交由官方 MCP SDK 托管（见 McpGatewayServer：AddMcpServer + MapMcp，有状态会话）。
            // 此处只把业务转发器交给网关；自研 McpJsonRpcHandler 保留但不再参与网关链路（见其头注释）。
            var server = new McpGatewayServer(config, forwarder, version, clientManager);
            _server = server;

            // 网关配置运行时单例：供配置 API 查询/更新/热重启
            var runtime = new McpCenterRuntime(dataDir, config, server, version);

            // 注册进插件子 provider：插件控制器（MCP 工具管理 / 网关配置 / 外部服务器）经 PluginAwareControllerActivator 解析
            var services = ctx.Get<IServiceCollection>();
            services?.AddSingleton<IMcpService>(mcpService);
            services?.AddSingleton(runtime);
            services?.AddSingleton(externalStore);
            services?.AddSingleton(new DshMcpConfigService(config));
            services?.AddSingleton(clientManager);

            // 启动（幂等；内部 catch 所有异常，失败仅降级不阻塞宿主）+ 外部服务器按 enabled 建连
            _ = server.StartAsync();
            clientManager.EnsureStarted();

            // 停止器：插件 Fiber 逆序回滚（热重载/卸载）时先停服务器、断外部连接，再卸载 ALC
            ctx.Effect(() => new McpCenterStopDisposable(server, clientManager));

            // v2.6.0 跨插件能力供给：外部工具「可发现 + 可调用」契约 eager 提供进 root 共享表
            // （调研 §5.6 裁决 A/F：提供即 effect，插件热重载/卸载随 Fiber 逆序自动摘除，消费侧下次 Get 得 null 走降级）。
            // 消费方：本插件 list_tools 枚举出口 + 本插件 universal_tool（含内置 AIAgent 等消费侧经万能工具间接触达；均运行期 ctx.Get，不缓存）。
            // 顺序说明（CodeReview PILOT-072 Issue 2）：必须放在停止器 Effect 之后——Fiber 逆序回滚
            // 则网关先被摘、后会话才停，消灭「会话已停、契约尚在」的脏窗口（消费方 Get 到 null 即降级）。
            ctx.Register<IMcpExternalGateway>(new McpExternalGatewayAdapter(clientManager));

            XTrace.Log.Info("[McpCenter] MCP 中心插件初始化完成（{0}，协议协商由官方 MCP SDK 托管 · 有状态会话，对外工具数 1，外部服务器 {1} 台，服务器/工具管理已就绪）",
                server.ListenUrl, externalStore.Load().Count);
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[McpCenter] MCP 中心插件初始化失败（网关降级为不可用，宿主其余功能不受影响）: {0}", ex.Message);
        }
    }
}

/// <summary>把服务器停止 + 外部连接断开挂到 ctx.Effect（IDisposable 契约）的适配器。</summary>
internal sealed class McpCenterStopDisposable : IDisposable
{
    private readonly McpGatewayServer _server;
    private readonly McpClientManager _clientManager;

    public McpCenterStopDisposable(McpGatewayServer server, McpClientManager clientManager)
    {
        _server = server;
        _clientManager = clientManager;
    }

    public void Dispose()
    {
        try
        {
            _server.StopAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[McpCenter] 停止 MCP 网关异常: {0}", ex.Message);
        }
        try
        {
            _clientManager.StopAllAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[McpCenter] 断开外部 MCP 连接异常: {0}", ex.Message);
        }
    }
}
