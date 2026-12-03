using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Controllers;

/// <summary>
/// 智能终端「真终端（PTY）」端点。前缀 /api/smart-terminal/pty。
/// REST 全部走 ApiKeyPolicy（plugin-development 铁律 17）；
/// 唯一例外 GET sessions/{id}/ws：浏览器 WebSocket 握手无法携带 Authorization 头，
/// 改为「已认证 REST 签发的 60 秒一次性 ticket」查询参数校验——真令牌不进 URL，票据单用即焚。
/// </summary>
[ApiController]
[Authorize("ApiKeyPolicy")]
[Route("api/smart-terminal/pty")]
public class SmartTerminalPtyController : ControllerBase
{
    private readonly PtySessionService _pty;

    public SmartTerminalPtyController(PtySessionService pty)
    {
        _pty = pty;
    }

    [HttpGet("meta")]
    public IActionResult Meta() => Ok(new
    {
        supported = _pty.IsSupported,
        maxSessions = PtySessionService.MaxSessions,
        ticketTtlSeconds = (int)PtySessionService.TicketTtl.TotalSeconds,
        // 系统默认终端壳 id：前端「+」一键直开与下拉「默认」标记共用（缺省时后端同样回落此壳）
        defaultShellId = _pty.DefaultShellId,
    });

    [HttpGet("sessions")]
    public IActionResult List() => Ok(_pty.ListSessions().Select(ToDto).ToList());

    [HttpPost("sessions")]
    public IActionResult Create([FromBody] CreatePtySessionRequest? request)
    {
        if (RejectSensitiveQuery() is { } blocked) return blocked;
        try
        {
            var r = request ?? new CreatePtySessionRequest();
            var session = _pty.Create(r.ShellId, r.Cwd, r.Title, r.Cols, r.Rows, StCallerIdentity.Resolve(HttpContext));
            return StatusCode(201, ToDto(session));
        }
        catch (Exception ex) { return Err(ex); }
    }

    [HttpGet("sessions/{id}")]
    public IActionResult Get(string id)
    {
        var session = _pty.Find(id);
        return session == null ? Err(SmartTerminalException.Conflict("pty_not_found", "PTY 会话不存在或已退出")) : Ok(ToDto(session));
    }

    /// <summary>签发一次性 WebSocket 接入 ticket。</summary>
    [HttpPost("sessions/{id}/ticket")]
    public IActionResult Ticket(string id)
    {
        try
        {
            var ticket = _pty.IssueTicket(id);
            return Ok(new { ticket, wsPath = $"/api/smart-terminal/pty/sessions/{id}/ws?ticket={Uri.EscapeDataString(ticket)}" });
        }
        catch (Exception ex) { return Err(ex); }
    }

    [HttpPost("sessions/{id}/resize")]
    public IActionResult Resize(string id, [FromBody] PtyResizeRequest? request)
    {
        try
        {
            _pty.Resize(id, request?.Cols ?? 0, request?.Rows ?? 0);
            return Ok(ToDto(_pty.Require(id)));
        }
        catch (Exception ex) { return Err(ex); }
    }

    /// <summary>REST 注入输入（自动化/脚本用；人机交互主路径是 WS）。</summary>
    [HttpPost("sessions/{id}/input")]
    public IActionResult Input(string id, [FromBody] PtyInputRequest? request)
    {
        try
        {
            var session = _pty.Require(id);
            if (!string.IsNullOrEmpty(request?.Text))
                session.WriteInput(request!.Text);
            return Ok(new { ok = true });
        }
        catch (Exception ex) { return Err(ex); }
    }

    [HttpPost("sessions/{id}/close")]
    public IActionResult Close(string id)
    {
        try
        {
            _pty.Close(id);
            return Ok(new { closed = id });
        }
        catch (Exception ex) { return Err(ex); }
    }

    /// <summary>PTY WebSocket 接入点（ticket 鉴权，见类注释）。</summary>
    [AllowAnonymous]
    [HttpGet("sessions/{id}/ws")]
    public async Task<IActionResult> Ws(string id, [FromQuery] string? ticket, CancellationToken ct)
    {
        if (!HttpContext.WebSockets.IsWebSocketRequest)
            return StatusCode(400, new { code = "websocket_expected", message = "需要 WebSocket 连接" });
        if (!_pty.TryConsumeTicket(id, ticket))
            return StatusCode(401, new { code = "pty_ticket_invalid", message = "接入票据无效、已过期或已被使用" });
        var session = _pty.Find(id);
        if (session == null)
            return StatusCode(404, new { code = "pty_not_found", message = "PTY 会话不存在或已退出" });

        using var ws = await HttpContext.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        await PtyWebSocketPump.RunAsync(session, ws, ct).ConfigureAwait(false);
        return new EmptyResult();
    }

    private static PtySessionDto ToDto(PtySession s) => new()
    {
        Id = s.Id,
        Title = s.Title,
        ShellId = s.ShellId,
        ShellKind = s.ShellKind,
        Executable = s.Executable,
        Cwd = s.Cwd,
        Cols = s.Cols,
        Rows = s.Rows,
        ProcessId = s.ProcessId,
        Status = s.HasExited ? "exited" : s.IsAttached ? "connected" : "detached",
        Attached = s.IsAttached,
        CreatedAt = s.CreatedAt,
        ExitCode = s.HasExited ? s.ExitCode : null,
    };

    /// <summary>敏感口令键禁止进 URL（与 v2 策略一致）。</summary>
    private IActionResult? RejectSensitiveQuery()
    {
        if (Request.Query.Keys.Any(SecretRedactor.IsSensitiveQueryKey))
            return Err(new SmartTerminalException("invalid_request", "密码不得进入 URL", 400));
        return null;
    }

    private IActionResult Err(Exception ex)
    {
        if (ex is SmartTerminalException st)
        {
            var body = new Dictionary<string, object?>
            {
                ["code"] = st.Code,
                ["message"] = SecretRedactor.Redact(st.Message),
            };
            return StatusCode(st.StatusCode, body);
        }
        return StatusCode(400, new { code = "invalid_request", message = SecretRedactor.Redact(ex.Message) });
    }
}
