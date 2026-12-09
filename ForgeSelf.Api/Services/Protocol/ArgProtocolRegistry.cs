using ForgeSelf.Abstractions;
using NewLife.Log;
using Microsoft.Extensions.DependencyInjection;

namespace ForgeSelf.Api.Services.Protocol;

/// <summary>
/// 启动参数协议注册表。按 Order 排序，CanHandle 首个命中即短路；
/// 单个处理器抛异常只记日志并继续下一个，不影响其它协议。
/// </summary>
public sealed class ArgProtocolRegistry : IArgProtocolRegistry
{
    private readonly List<IArgProtocolHandler> _handlers = [];
    private readonly Object _gate = new();

    public void Register(IArgProtocolHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (String.IsNullOrWhiteSpace(handler.Id))
            throw new ArgumentException("协议处理器 Id 不能为空", nameof(handler));

        lock (_gate)
        {
            if (_handlers.Any(h => String.Equals(h.Id, handler.Id, StringComparison.OrdinalIgnoreCase)))
            {
                XTrace.Log.Warn("[arg-protocol] 处理器重复注册，已忽略: {0}", handler.Id);
                return;
            }
            _handlers.Add(handler);
            _handlers.Sort((a, b) => a.Order.CompareTo(b.Order));
        }
        XTrace.Log.Info("[arg-protocol] 已注册处理器 {0}（Order={1}）", handler.Id, handler.Order);
    }

    public IReadOnlyList<IArgProtocolHandler> Handlers
    {
        get { lock (_gate) { return _handlers.ToArray(); } }
    }

    public async Task<ArgProtocolResult> DispatchAsync(ArgProtocolRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        foreach (var handler in Handlers)
        {
            ct.ThrowIfCancellationRequested();
            var matched = false;
            try
            {
                matched = handler.CanHandle(request.Args);
            }
            catch (Exception ex)
            {
                // 只记异常类型，不记消息：消息可能带出插件解析中的参数原文。
                XTrace.Log.Error("[arg-protocol] 处理器 {0} 的 CanHandle 异常类型: {1}", handler.Id, ex.GetType().Name);
            }
            if (!matched) continue;

            try
            {
                var result = await handler.HandleAsync(request, ct).ConfigureAwait(false);
                XTrace.Log.Info("[arg-protocol] 派发命中 {0} handled={1} session={2}",
                    handler.Id, result?.Handled == true, result?.SessionId ?? "-");
                return result ?? ArgProtocolResult.Unhandled;
            }
            catch (Exception ex)
            {
                XTrace.Log.Error("[arg-protocol] 处理器 {0} 的 HandleAsync 异常类型: {1}", handler.Id, ex.GetType().Name);
                // 异常隔离：继续下一个处理器，不让单个插件拖垮整条链。
            }
        }
        return ArgProtocolResult.Unhandled;
    }

    /// <summary>
    /// 冷启动派发入口。由 Program.cs 在 WebApplication 建好（插件 Apply 已完成）后调用。
    /// 命中时登记浏览器打开请求，由调用方在启动完成后调用 <see cref="ProtocolUiOpener.OpenIfRequested"/>。
    /// </summary>
    /// <returns>是否已命中协议。</returns>
    public static bool DispatchColdStart(IServiceProvider services, string[] args)
    {
        if (args is null || args.Length == 0) return false;
        var registry = services.GetService<IArgProtocolRegistry>();
        if (registry is null)
        {
            XTrace.Log.Warn("[arg-protocol] 注册表未注册到宿主 DI，冷启动派发跳过。");
            return false;
        }
        var result = registry.DispatchAsync(new ArgProtocolRequest
        {
            Args = args,
            Source = "launch",
            Services = services
        }).GetAwaiter().GetResult();

        if (!result.Handled) return false;
        ProtocolUiOpener.RequestOpen(result);
        return true;
    }
}
