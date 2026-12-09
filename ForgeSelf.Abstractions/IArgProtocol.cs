namespace ForgeSelf.Abstractions;

/// <summary>
/// 一次启动参数协议派发的输入。Args 为原始参数；Services 是宿主服务提供程序，
/// 插件处理器据此解析自身服务（插件服务在 Build 后由转发描述符进入宿主容器）。
/// </summary>
public sealed class ArgProtocolRequest
{
    /// <summary>原始启动参数，不做预处理。</summary>
    public required IReadOnlyList<string> Args { get; init; }

    /// <summary>来源标记：launch（冷启动）/ forward（二次进程转交）。</summary>
    public string Source { get; init; } = "launch";

    /// <summary>宿主服务提供程序；可为空，空时处理器应降级处理。</summary>
    public IServiceProvider? Services { get; init; }
}

/// <summary>
/// 协议处理结果。Handled=true 表示本参数已被该插件接管；
/// Route/Query 供宿主通用 opener 打开浏览器，不含口令。
/// </summary>
public sealed class ArgProtocolResult
{
    /// <summary>是否命中并处理。</summary>
    public bool Handled { get; init; }

    /// <summary>命中的处理器标识，仅用于日志。</summary>
    public string? HandlerId { get; init; }

    /// <summary>已创建的会话标识。</summary>
    public string? SessionId { get; init; }

    /// <summary>前端路由，如 /smart-terminal。</summary>
    public string? Route { get; init; }

    /// <summary>附加到路由的 query，禁止包含口令。</summary>
    public string? Query { get; init; }

    /// <summary>未命中或失败时的说明。</summary>
    public string? Message { get; init; }

    /// <summary>未命中的统一结果。</summary>
    public static ArgProtocolResult Unhandled { get; } = new() { Handled = false };
}

/// <summary>
/// 插件注册的启动参数协议处理器。宿主遍历注册表，首个 CanHandle=true 者接管。
/// </summary>
public interface IArgProtocolHandler
{
    /// <summary>处理器标识，日志用。</summary>
    string Id { get; }

    /// <summary>遍历顺序，小者优先。</summary>
    int Order { get; }

    /// <summary>是否识别这批参数；不得抛异常，异常由注册表隔离。</summary>
    bool CanHandle(IReadOnlyList<string> args);

    /// <summary>处理参数；返回 Handled=false 时注册表继续遍历下一个。</summary>
    Task<ArgProtocolResult> HandleAsync(ArgProtocolRequest request, CancellationToken ct = default);
}

/// <summary>
/// 宿主提供的协议注册表。宿主在 Build 前把同一实例 seed 进插件根上下文，
/// 并注册进宿主 DI；插件在 Apply 内注册处理器。
/// </summary>
public interface IArgProtocolRegistry
{
    /// <summary>注册处理器；同一 Id 重复注册幂等。</summary>
    void Register(IArgProtocolHandler handler);

    /// <summary>按 Order 顺序返回快照。</summary>
    IReadOnlyList<IArgProtocolHandler> Handlers { get; }

    /// <summary>遍历派发；单处理器异常隔离。</summary>
    Task<ArgProtocolResult> DispatchAsync(ArgProtocolRequest request, CancellationToken ct = default);
}
