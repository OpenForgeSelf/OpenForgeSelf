using System.Collections.Concurrent;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

/// <summary>
/// PTY 真终端会话管理：创建（仅本机壳）、一次性接入 ticket、空闲回收、审计。
/// 与 v2 块状会话（TerminalSessionService）并行存在、互不干扰：块状模式走审批闸门，
/// PTY 模式是交互字符流、无法逐命令预判，因此按「会话开/关/退出」粒度审计（docs 中说明）。
/// </summary>
public sealed class PtySessionService : IDisposable
{
    /// <summary>同时存活的 PTY 会话上限（防资源滥用）。</summary>
    public const int MaxSessions = 8;
    /// <summary>ticket 有效期：短时效、一次性。</summary>
    public static readonly TimeSpan TicketTtl = TimeSpan.FromSeconds(60);
    /// <summary>无连接且无输入活动超过该时长 → 回收会话（detach 保留窗口）。</summary>
    public static readonly TimeSpan DetachRetention = TimeSpan.FromMinutes(30);

    private readonly IShellProfileDetector _shells;
    private readonly IAuditLogStore _audit;
    private readonly ConcurrentDictionary<string, PtySession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TicketEntry> _tickets = new(StringComparer.Ordinal);
    private readonly System.Threading.Timer _reaper;
    private readonly bool _supported;

    public PtySessionService(IShellProfileDetector shells, IAuditLogStore audit)
    {
        _shells = shells;
        _audit = audit;
        _supported = ConPtyProcess.ProbeSupport();
        _reaper = new System.Threading.Timer(_ => Reap(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    /// <summary>本机是否具备真 PTY 能力（Windows + ConPTY 导出）。false 时前端隐藏入口。</summary>
    public bool IsSupported => _supported;

    /// <summary>系统环境默认终端对应的壳 id（SHELL 环境变量优先，其次本机检测优先级）；前端「+」一键直开用。不支持时为 null。</summary>
    public string? DefaultShellId => _supported ? _shells.PreferDefaultShellId() : null;

    public IReadOnlyList<PtySession> ListSessions()
        => _sessions.Values.OrderByDescending(s => s.CreatedAt).ToList();

    public PtySession? Find(string sessionId)
        => _sessions.TryGetValue(sessionId, out var s) ? s : null;

    /// <summary>
    /// 创建 PTY 会话。shellId 缺省取检测到的默认本机壳；仅支持 local（SSH 交互式真终端后续再评估）。
    /// </summary>
    public PtySession Create(string? shellId, string? cwd, string? title, int cols, int rows, string source)
    {
        if (!_supported)
            throw new SmartTerminalException("pty_unsupported", "当前系统不支持 ConPTY 真终端（需 Windows 10 1809+）", 400);
        if (CountAlive() >= MaxSessions)
            throw SmartTerminalException.Conflict("pty_limit", $"PTY 会话数已达上限 {MaxSessions}，请先关闭旧会话");

        var profile = ResolveShell(shellId);
        var workingDirectory = StStartDir.Resolve(cwd);
        var id = "p" + Guid.NewGuid().ToString("N")[..10];
        var displayTitle = string.IsNullOrWhiteSpace(title)
            ? $"{profile.DisplayName} · PTY"
            : title!.Trim();

        PtySession session;
        try
        {
            session = PtySession.Start(
                id, displayTitle, profile.Id, profile.Kind, profile.Executable,
                InteractiveArgs(profile.Kind), workingDirectory,
                Math.Clamp(cols, 1, 500), Math.Clamp(rows, 1, 200), source);
        }
        catch (SmartTerminalException) { throw; }
        catch (Exception ex)
        {
            throw new SmartTerminalException("pty_spawn_failed", "真终端启动失败: " + ex.Message, 400);
        }

        session.OnExited = (s, code) =>
        {
            _sessions.TryRemove(s.Id, out _);
            Audit("pty_exit", s, code, $"alive={(int)(DateTime.UtcNow - s.CreatedAt.UtcDateTime).TotalSeconds}s");
        };
        _sessions[id] = session;
        Audit("pty_open", session, null, $"shell={profile.Id};cols={session.Cols};rows={session.Rows};pid={session.ProcessId}");
        return session;
    }

    /// <summary>签发一次性接入 ticket（浏览器 WS 握手不能带 Authorization 头，用短时效票据替代）。</summary>
    public string IssueTicket(string sessionId)
    {
        var session = Require(sessionId);
        var ticket = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        // 同会话旧 ticket 作废，避免堆积
        foreach (var kv in _tickets)
            if (kv.Value.SessionId == sessionId) _tickets.TryRemove(kv.Key, out _);
        _tickets[ticket] = new TicketEntry(sessionId, DateTime.UtcNow + TicketTtl);
        return ticket;
    }

    /// <summary>消费 ticket：一次性；无效/过期/会话不符返回 false。</summary>
    public bool TryConsumeTicket(string sessionId, string? ticket)
    {
        if (string.IsNullOrEmpty(ticket)) return false;
        if (!_tickets.TryRemove(ticket, out var entry)) return false;
        if (entry.ExpiresUtc < DateTime.UtcNow) return false;
        return string.Equals(entry.SessionId, sessionId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>REST 侧 resize（无 WS 连接时也可校准；WS 内 resize 为权威路径）。</summary>
    public void Resize(string sessionId, int cols, int rows) => Require(sessionId).Resize(cols, rows);

    public void Close(string sessionId)
    {
        if (!_sessions.TryRemove(sessionId, out var session))
            throw SmartTerminalException.Conflict("pty_not_found", "PTY 会话不存在或已退出");
        // 先摘 OnExited 回调避免与 Remove 双写审计
        session.OnExited = null;
        var wasAlive = session.IsAlive;
        session.Dispose();
        Audit("pty_close", session, wasAlive ? null : session.ExitCode, $"exit={session.ExitCode}");
    }

    public void Dispose()
    {
        _reaper.Dispose();
        foreach (var s in _sessions.Values)
        {
            try { s.Dispose(); } catch { /* 尽力 */ }
        }
        _sessions.Clear();
        _tickets.Clear();
    }

    private int CountAlive()
    {
        var n = 0;
        foreach (var s in _sessions.Values)
            if (s.IsAlive) n++;
        return n;
    }

    public PtySession Require(string sessionId)
        => Find(sessionId) ?? throw SmartTerminalException.Conflict("pty_not_found", "PTY 会话不存在或已退出");

    private ShellProfileDto ResolveShell(string? shellId)
    {
        if (!string.IsNullOrWhiteSpace(shellId))
        {
            var byId = _shells.Find(shellId!)
                ?? throw new SmartTerminalException("invalid_shell", "壳不存在: " + shellId, 400);
            if (!byId.Available)
                throw new SmartTerminalException("shell_unavailable", "壳当前不可用: " + byId.DisplayName, 400);
            return byId;
        }
        // 省略壳 = 系统默认终端：必须与 DefaultShellId/meta.defaultShellId 同源（PreferDefaultShellId）。
        // 直接按检测列表顺序回落会选中排前的 cmd，与前端下拉「默认」标记不一致（2026-12-03 用户实测纠偏）。
        var preferredId = _shells.PreferDefaultShellId();
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            var preferred = _shells.Find(preferredId!);
            if (preferred is { Available: true }) return preferred;
        }
        var fallback = _shells.ListProfiles()
            .FirstOrDefault(p => p.Available && (p.Kind == "pwsh" || p.Kind == "powershell" || p.Kind == "cmd"))
            ?? _shells.ListProfiles().FirstOrDefault(p => p.Available);
        return fallback ?? throw new SmartTerminalException("shell_unavailable", "未检测到可用本机壳", 400);
    }

    /// <summary>壳的交互启动参数（PTY 下不加 -Command/-c，直接进交互提示符）。</summary>
    internal static string? InteractiveArgs(string kind) => kind switch
    {
        "cmd" => null, // cmd.exe 无参即交互
        "powershell" or "pwsh" => "-NoLogo",
        "bash" or "zsh" or "sh" or "dash" => "-i",
        "fish" => null,
        _ => null,
    };

    private void Reap()
    {
        try
        {
            var now = DateTime.UtcNow;
            foreach (var kv in _tickets)
                if (kv.Value.ExpiresUtc < now) _tickets.TryRemove(kv.Key, out _);
            foreach (var s in _sessions.Values)
            {
                if (s.HasExited) { _sessions.TryRemove(s.Id, out _); continue; }
                if (!s.IsAttached && now - s.LastActivityUtc > DetachRetention)
                {
                    if (_sessions.TryRemove(s.Id, out var dead))
                    {
                        dead.OnExited = null;
                        dead.Dispose();
                        Audit("pty_reap", dead, null, "detach 超时回收");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[smart-terminal] PTY reaper 异常: {0}", ex.Message);
        }
    }

    private void Audit(string kind, PtySession s, int? exitCode, string detail)
    {
        try
        {
            _audit.Append(new AuditEventDto
            {
                EventId = "evt" + Guid.NewGuid().ToString("N")[..10],
                Time = DateTimeOffset.UtcNow,
                Kind = kind,
                SessionId = s.Id,
                ShellId = s.ShellId,
                Cwd = s.Cwd,
                Decision = "allow",
                MatchedRule = "pty-interactive",
                ExitCode = exitCode,
                Detail = detail,
            });
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[smart-terminal] PTY 审计写入失败: {0}", ex.Message);
        }
    }

    private sealed record TicketEntry(string SessionId, DateTime ExpiresUtc);
}
