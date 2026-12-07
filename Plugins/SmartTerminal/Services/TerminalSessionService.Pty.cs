using System.Text.RegularExpressions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

public sealed partial class TerminalSessionService
{
    private static readonly Regex AnsiCsi = new(@"\x1B\[[0-?]*[ -/]*[@-~]", RegexOptions.Compiled);
    private static readonly Regex AnsiOsc = new(@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", RegexOptions.Compiled);

    /// <summary>
    /// 活着的 PTY 与 V2 会话共用这一条判断：三接口要么都认识这个 id，要么都报 not_found。
    /// 已退出或未登记的 PTY 不算存在。
    /// </summary>
    private bool TryLivePty(string? sessionId, out PtySession session)
    {
        session = null!;
        if (_pty == null || string.IsNullOrWhiteSpace(sessionId)) return false;
        var found = _pty.Find(sessionId);
        if (found is not { IsAlive: true }) return false;
        session = found;
        return true;
    }

    private PtyMirror MirrorOf(PtySession pty)
        => _ptyMirrors.GetOrAdd(pty.Id, _ => new PtyMirror { Cwd = pty.Cwd, UpdatedAt = pty.CreatedAt });

    private SessionDto ToPtyDto(PtySession pty)
    {
        var cwd = pty.Cwd;
        var updated = pty.CreatedAt;
        if (_ptyMirrors.TryGetValue(pty.Id, out var mirror))
        {
            if (!string.IsNullOrWhiteSpace(mirror.Cwd)) cwd = mirror.Cwd;
            updated = mirror.UpdatedAt;
        }
        return new SessionDto
        {
            Id = pty.Id,
            SessionId = pty.Id,
            Title = pty.Title,
            Kind = "pty",
            ShellId = pty.ShellId,
            Cwd = cwd,
            Status = pty.IsAlive ? "connected" : "disconnected",
            PermissionMode = GetGlobalPermissionMode(),
            ProcessAlive = pty.IsAlive,
            PasswordProvided = false,
            Prompt = cwd + " $ ",
            CreatedAt = pty.CreatedAt,
            UpdatedAt = updated,
            Source = string.IsNullOrWhiteSpace(pty.Source) ? "ui" : pty.Source
        };
    }

    private SubmitCommandResponse SubmitPtyCommand(PtySession pty, SubmitCommandRequest request, string source)
    {
        var command = request.Command ?? string.Empty;
        if (string.IsNullOrWhiteSpace(command))
            throw SmartTerminalException.Invalid("command 不能为空");
        if (!pty.IsAlive)
            throw SmartTerminalException.NotFound("会话不存在");

        var mirror = MirrorOf(pty);
        lock (mirror.Gate)
        {
            if (mirror.Busy || mirror.Blocks.Any(b => b.Status == "running"))
                throw SmartTerminalException.Conflict("command_busy", "当前会话已有命令在执行");

            var clientSource = source == "agent" ? "agent" : NormalizeCommandSource(request.Source, source);
            var classify = _classifier.Classify(command, GetGlobalPermissionMode());
            var risk = StRiskNames.Risk(classify.Risk);
            var decision = StRiskNames.Decision(classify.Decision);
            var redacted = SecretRedactor.Redact(command);
            var cwd = string.IsNullOrWhiteSpace(mirror.Cwd) ? pty.Cwd : mirror.Cwd!;

            if (classify.Decision == ApprovalDecision.Deny)
            {
                var denied = AppendPtyBlock(mirror, redacted, classify.Reason, 1, "rejected", clientSource, command);
                AuditPty("command_deny", pty, redacted, classify.Reason, clientSource);
                throw new SmartTerminalException("rejected_hard", classify.Reason, 400, new Dictionary<string, object?> { ["risk"] = risk, ["block"] = ToBlockDto(denied) });
            }

            if (classify.Decision == ApprovalDecision.Ask)
            {
                var waiting = AppendPtyBlock(mirror, redacted, "", null, "awaiting_approval", clientSource, command);
                var approvalId = PublicId("ap");
                var now = DateTimeOffset.UtcNow;
                var approval = new ApprovalDto
                {
                    Id = approvalId,
                    SessionId = pty.Id,
                    Command = redacted,
                    Risk = risk,
                    Mode = StRiskNames.Mode(GetGlobalPermissionMode()),
                    Status = "pending",
                    Source = clientSource,
                    CreatedAt = now,
                    ExpiresAt = now.AddMinutes(30)
                };
                _v2Approvals[approvalId] = new V2Approval
                {
                    Dto = approval,
                    Session = new SessionState { SessionId = pty.Id, Cwd = cwd, Kind = "pty", Title = pty.Title, Source = clientSource },
                    Block = waiting,
                    RawCommand = command,
                    ExpiresAt = approval.ExpiresAt!.Value,
                    Pty = pty
                };
                AuditPty("approval_ask", pty, redacted, classify.MatchedRule, clientSource);
                return new SubmitCommandResponse
                {
                    Status = "awaiting_approval",
                    Decision = decision,
                    Risk = risk,
                    Block = ToBlockDto(waiting),
                    Approval = approval,
                    Cwd = cwd,
                    Prompt = cwd + " $ "
                };
            }

            mirror.Busy = true;
            var running = AppendPtyBlock(mirror, redacted, "", null, "running", clientSource, command);
            AuditPty("command_run", pty, redacted, classify.MatchedRule, clientSource);
            try
            {
                var result = ExecuteOnPty(pty, command, cwd);
                running.Output = SecretRedactor.Redact(result.Output);
                running.ExitCode = result.ExitCode;
                running.Status = "done";
                running.EndedAt = DateTimeOffset.UtcNow;
                if (!string.IsNullOrWhiteSpace(result.Cwd))
                {
                    mirror.Cwd = result.Cwd;
                    cwd = result.Cwd;
                }
            }
            catch (Exception ex) when (ex is not SmartTerminalException)
            {
                running.Output = SecretRedactor.Redact(ex.Message);
                running.Status = "error";
                running.ExitCode = 1;
                running.EndedAt = DateTimeOffset.UtcNow;
            }
            finally
            {
                mirror.Busy = false;
                mirror.UpdatedAt = DateTimeOffset.UtcNow;
            }

            return new SubmitCommandResponse
            {
                Status = running.Status == "done" ? "done" : running.Status,
                Decision = decision,
                Risk = risk,
                Block = ToBlockDto(running),
                Cwd = cwd,
                Prompt = cwd + " $ "
            };
        }
    }

    private BlockListDto ListPtyBlocks(PtySession pty, int afterSeq)
    {
        var mirror = MirrorOf(pty);
        var cwd = string.IsNullOrWhiteSpace(mirror.Cwd) ? pty.Cwd : mirror.Cwd!;
        lock (mirror.Gate)
        {
            var items = mirror.Blocks.Where(b => b.Seq > afterSeq).OrderBy(b => b.Seq).Select(ToBlockDto).ToList();
            return new BlockListDto
            {
                Prompt = cwd + " $ ",
                Cwd = cwd,
                Status = pty.IsAlive ? "connected" : "disconnected",
                Items = items
            };
        }
    }

    private SubmitCommandResponse FinishPtyApproval(V2Approval pending, bool approve, string source)
    {
        var pty = pending.Pty ?? throw SmartTerminalException.NotFound("会话不存在");
        var block = pending.Block;
        var mirror = MirrorOf(pty);
        if (!pty.IsAlive)
        {
            block.Status = "error";
            block.Output = "会话不存在";
            block.EndedAt = DateTimeOffset.UtcNow;
            throw SmartTerminalException.NotFound("会话不存在");
        }

        var cwd = string.IsNullOrWhiteSpace(mirror.Cwd) ? pty.Cwd : mirror.Cwd!;
        if (!approve)
        {
            block.Status = "rejected";
            block.EndedAt = DateTimeOffset.UtcNow;
            block.Output = "用户已拒绝";
            mirror.UpdatedAt = DateTimeOffset.UtcNow;
            AuditPty("approval_deny", pty, block.Command, null, source);
            return new SubmitCommandResponse
            {
                Status = "rejected",
                Decision = "deny",
                Risk = pending.Dto.Risk,
                Block = ToBlockDto(block),
                Approval = pending.Dto,
                Cwd = cwd,
                Prompt = cwd + " $ "
            };
        }

        lock (mirror.Gate)
        {
            mirror.Busy = true;
            block.Status = "running";
            block.Output = "";
            AuditPty("approval_grant", pty, block.Command, null, source);
            try
            {
                // 批准不得改写命令：执行入队时的原文。
                var result = ExecuteOnPty(pty, pending.RawCommand, cwd);
                block.Output = SecretRedactor.Redact(result.Output);
                block.ExitCode = result.ExitCode;
                block.Status = "done";
                block.EndedAt = DateTimeOffset.UtcNow;
                if (!string.IsNullOrWhiteSpace(result.Cwd))
                {
                    mirror.Cwd = result.Cwd;
                    cwd = result.Cwd;
                }
            }
            catch (Exception ex) when (ex is not SmartTerminalException)
            {
                block.Output = SecretRedactor.Redact(ex.Message);
                block.Status = "error";
                block.ExitCode = 1;
                block.EndedAt = DateTimeOffset.UtcNow;
            }
            finally
            {
                mirror.Busy = false;
                mirror.UpdatedAt = DateTimeOffset.UtcNow;
            }

            return new SubmitCommandResponse
            {
                Status = block.Status == "done" ? "done" : block.Status,
                Decision = "allow",
                Risk = pending.Dto.Risk,
                Block = ToBlockDto(block),
                Cwd = cwd,
                Prompt = cwd + " $ "
            };
        }
    }

    private readonly record struct PtyRun(string Output, int ExitCode, string Cwd);

    private PtyRun ExecuteOnPty(PtySession pty, string command, string fallbackCwd)
    {
        if (!pty.IsAlive)
            throw SmartTerminalException.NotFound("会话不存在");
        WaitForPtyReady(pty);
        var core = "STEND" + Guid.NewGuid().ToString("N")[..8];
        var marker = "::" + core + "::";
        // 标记由片段拼出，回显行不含连续标记；用户命令原样写在前一行，不改引号和分号。
        var trailer = PtyTrailer(pty.ShellKind, core);
        var mark = pty.OutputMark;
        pty.WriteInput(command + "\r" + trailer + "\r");

        var deadline = DateTime.UtcNow.AddSeconds(20);
        var snap = "";
        while (DateTime.UtcNow < deadline)
        {
            snap = StripAnsi(pty.SnapshotSince(mark));
            if (snap.Contains(marker, StringComparison.Ordinal)) break;
            if (!pty.IsAlive) break;
            Thread.Sleep(120);
        }
        return ParsePty(snap, marker, fallbackCwd);
    }

    private static void WaitForPtyReady(PtySession pty)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (!pty.IsAlive)
                throw SmartTerminalException.Conflict("session_disconnected", "会话未连接");
            var text = StripAnsi(pty.SnapshotText());
            if (text.Contains('>') || text.Contains("PS ", StringComparison.Ordinal) || text.Contains("Microsoft", StringComparison.Ordinal))
                return;
            Thread.Sleep(120);
        }
    }

    private static string PtyTrailer(string kind, string core)
    {
        if (kind is "cmd")
        {
            var head = core[..5];
            var tail = core[5..];
            return $"set STMK=::{head}& echo %STMK%{tail}::%ERRORLEVEL%::%CD%";
        }
        if (kind is "powershell" or "pwsh")
        {
            return $"$__st='::'+'{core}'+'::'; Write-Output ($__st + [int]$LASTEXITCODE + '::' + (Get-Location).Path)";
        }
        return $"__st=$(printf '::%s::' '{core}'); printf '%s\\n' \"$__st$?::$(pwd)\"";
    }

    private static PtyRun ParsePty(string snap, string marker, string fallbackCwd)
    {
        var idx = snap.LastIndexOf(marker, StringComparison.Ordinal);
        if (idx < 0)
        {
            var tail = snap.Length > 4000 ? snap[^4000..] : snap;
            return new PtyRun(tail.Trim(), 1, fallbackCwd);
        }

        var before = snap[..idx].Trim();
        var trailerAt = IndexOfAny(before, "$__st=", "set STMK=", "__st=$(printf");
        if (trailerAt > 0) before = before[..trailerAt].Trim();
        if (before.Length > 8000) before = before[^8000..];
        var line = snap[(idx + marker.Length)..].Split('\r', '\n')[0].Trim();
        var exit = 0;
        var cwd = fallbackCwd;
        var sep = line.IndexOf("::", StringComparison.Ordinal);
        if (sep >= 0)
        {
            int.TryParse(line[..sep].Trim(), out exit);
            var path = line[(sep + 2)..].Trim();
            if (!string.IsNullOrWhiteSpace(path)) cwd = path;
        }
        else if (int.TryParse(new string(line.TakeWhile(char.IsDigit).ToArray()), out var n))
        {
            exit = n;
        }
        return new PtyRun(before, exit, cwd);
    }

    private static int IndexOfAny(string text, params string[] needles)
    {
        var at = -1;
        foreach (var needle in needles)
        {
            var i = text.IndexOf(needle, StringComparison.Ordinal);
            if (i >= 0 && (at < 0 || i < at)) at = i;
        }
        return at;
    }

    private static string StripAnsi(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var stripped = AnsiOsc.Replace(AnsiCsi.Replace(text, ""), "");
        return stripped.Replace("\0", "", StringComparison.Ordinal);
    }

    private BlockState AppendPtyBlock(PtyMirror mirror, string? command, string output, int? exit, string status, string source, string raw)
    {
        var block = new BlockState
        {
            Id = PublicId("b"),
            Seq = mirror.NextSeq++,
            Kind = "command",
            Command = command,
            RawCommand = raw,
            Output = output ?? "",
            ExitCode = exit,
            Status = status,
            StartedAt = DateTimeOffset.UtcNow,
            EndedAt = status is "done" or "rejected" or "error" ? DateTimeOffset.UtcNow : null,
            Source = source
        };
        mirror.Blocks.Add(block);
        mirror.UpdatedAt = DateTimeOffset.UtcNow;
        return block;
    }

    private void AuditPty(string kind, PtySession pty, string? command, string? detail, string source)
    {
        try
        {
            _audit.Append(new AuditEventDto
            {
                EventId = NewId("evt"),
                Time = DateTimeOffset.UtcNow,
                Kind = kind,
                SessionId = pty.Id,
                ShellId = pty.ShellId,
                Cwd = pty.Cwd,
                CommandRedacted = command,
                Decision = source,
                Detail = detail
            });
        }
        catch
        {
            // 审计失败不得阻断命令路径
        }
    }
}
