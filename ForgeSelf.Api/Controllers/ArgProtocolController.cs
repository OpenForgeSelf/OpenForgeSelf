using ForgeSelf.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NewLife.Log;

namespace ForgeSelf.Api.Controllers;

/// <summary>
/// 启动参数协议通用入站端点。二次进程把原始 args 转交给常驻实例，
/// 由宿主遍历插件注册的协议；本控制器不认识任何具体协议格式。
/// </summary>
[ApiController]
[Authorize("ApiKeyPolicy")]
[Route("api/protocol")]
public class ArgProtocolController : ControllerBase
{
    private readonly IArgProtocolRegistry _registry;

    public ArgProtocolController(IArgProtocolRegistry registry) => _registry = registry;

    /// <summary>
    /// 接收原始参数。请求体与响应都不含口令；口令若由参数带入，由插件处理器就地取出且不回写。
    /// </summary>
    [HttpPost("inbound")]
    public async Task<IActionResult> Inbound([FromBody] ArgProtocolInboundRequest? request, CancellationToken ct)
    {
        var args = request?.Args?.Where(a => !String.IsNullOrWhiteSpace(a)).ToArray() ?? [];
        if (args.Length == 0)
            return BadRequest(new { handled = false, message = "缺少启动参数" });

        XTrace.Log.Info("[arg-protocol] inbound 来源={0} 参数个数={1}", request?.Source ?? "forward", args.Length);
        var result = await _registry.DispatchAsync(new ArgProtocolRequest
        {
            Args = args,
            Source = String.IsNullOrWhiteSpace(request?.Source) ? "forward" : request!.Source!,
            Services = HttpContext.RequestServices
        }, ct).ConfigureAwait(false);

        return Ok(new
        {
            handled = result.Handled,
            sessionId = result.SessionId,
            route = result.Route,
            query = result.Query,
            message = result.Message
        });
    }
}

/// <summary>入站请求体。Args 为原始参数，不做预处理。</summary>
public sealed class ArgProtocolInboundRequest
{
    public List<String>? Args { get; set; }
    public String? Source { get; set; }
}
