using System.Text;
using FluentAssertions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.SmartTerminalTests;

/// <summary>
/// PTY 真终端（ConPTY）回归：走真实 cmd.exe 伪终端进程，验证交互式输入输出、
/// ticket 一次性鉴权、resize 生效与钳制、close/exit 生命周期、按会话粒度审计。
/// 非 Windows 或无 ConPTY 导出时整体跳过（服务层以 pty_unsupported 优雅降级，
/// 由 非Windows_能力探测降级 用例覆盖降级面）。
/// </summary>
public class PtyTerminalTests
{
    private sealed class StubShells : IShellProfileDetector
    {
        private static readonly ShellProfileDto Cmd = new()
        {
            Id = "cmd",
            DisplayName = "Command Prompt",
            Executable = "cmd.exe",
            ArgumentsTemplate = "/d /c {command}",
            Kind = "cmd",
            Available = true,
        };

        public IReadOnlyList<ShellProfileDto> ListProfiles() => new[] { Cmd };

        public ShellProfileDto? Find(string shellId) =>
            string.Equals(shellId, Cmd.Id, StringComparison.OrdinalIgnoreCase) ? Cmd : null;

        public string? PreferDefaultShellId() => Cmd.Id;
    }

    private sealed class MemoryAudit : IAuditLogStore
    {
        private readonly List<AuditEventDto> _events = new();
        public void Append(AuditEventDto evt) => _events.Add(evt);
        public IReadOnlyList<AuditEventDto> Query(string? sessionId = null, string? kind = null, string? agentId = null, int take = 100, int skip = 0) =>
            _events.Where(e => (sessionId == null || e.SessionId == sessionId) && (kind == null || e.Kind == kind))
                .Skip(skip).Take(take).ToList();
    }

    private sealed class RecordingSink : IPtySink
    {
        private readonly StringBuilder _sb = new();
        public int ExitCode { get; private set; } = int.MinValue;
        public string Text { get { lock (_sb) return _sb.ToString(); } }
        public Task SendOutputAsync(byte[] data, int count, CancellationToken ct)
        {
            lock (_sb) _sb.Append(Encoding.UTF8.GetString(data, 0, count));
            return Task.CompletedTask;
        }
        public Task SendExitAsync(int exitCode, CancellationToken ct)
        {
            ExitCode = exitCode;
            return Task.CompletedTask;
        }
    }

    private readonly record struct Harness(PtySessionService Service, MemoryAudit Audit);

    /// <summary>仅在 Windows + ConPTY 可用时返回套件，否则 null（用例直接跳过）。</summary>
    private static Harness? OnWindows()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var audit = new MemoryAudit();
        var svc = new PtySessionService(new StubShells(), audit);
        if (!svc.IsSupported)
        {
            svc.Dispose();
            return null; // 老版本 Windows 无 ConPTY 导出，不误报失败
        }
        return new Harness(svc, audit);
    }

    private static async Task<string> WaitForAsync(Func<string> read, string needle, int timeoutMs = 20000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        string current;
        do
        {
            current = read();
            if (current.Contains(needle, StringComparison.OrdinalIgnoreCase)) return current;
            await Task.Delay(200);
        }
        while (DateTime.UtcNow < deadline);
        return current;
    }

    [Fact]
    public async Task Pty会话_输入echo_原始输出含回显()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "echo-test", 100, 30, "unit");
            var sink = new RecordingSink();
            session.Attach(sink, out _, out _);
            await WaitForAsync(() => sink.Text, "Microsoft Windows"); // 挂接完成再输入
            session.WriteInput("echo st-pty-echo-ok\r");
            // 断言出现 ≥2 次：一次是控制台回显（输入通路），一次是 ECHO 命令的真实输出（执行+输出通路）
            var deadline = DateTime.UtcNow.AddSeconds(20);
            int Occurrences() => System.Text.RegularExpressions.Regex.Matches(sink.Text, "st-pty-echo-ok").Count;
            while (DateTime.UtcNow < deadline && Occurrences() < 2)
                await Task.Delay(200);
            Occurrences().Should().BeGreaterThanOrEqualTo(2, "输入回显与命令输出都应到达");
        }
    }

    [Fact]
    public void Ticket_一次性且绑定会话()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "ticket-test", 100, 30, "unit");
            try
            {
                var ticket = h.Service.IssueTicket(session.Id);
                h.Service.TryConsumeTicket(session.Id, ticket).Should().BeTrue();
                h.Service.TryConsumeTicket(session.Id, ticket).Should().BeFalse("ticket 必须一次性");

                var other = h.Service.IssueTicket(session.Id);
                h.Service.TryConsumeTicket("p-nonexistent", other).Should().BeFalse("会话不符必须拒绝");
                h.Service.TryConsumeTicket(session.Id, null).Should().BeFalse();
                h.Service.Invoking(s => s.IssueTicket("p-nonexistent")).Should().Throw<SmartTerminalException>();
            }
            finally
            {
                h.Service.Close(session.Id);
            }
        }
    }

    [Fact]
    public void Resize_生效并钳制非法尺寸()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "resize-test", 100, 30, "unit");
            try
            {
                h.Service.Resize(session.Id, 120, 40);
                session.Cols.Should().Be(120);
                session.Rows.Should().Be(40);

                session.Resize(0, 9999);
                session.Cols.Should().Be(1);
                session.Rows.Should().Be(200);
            }
            finally
            {
                h.Service.Close(session.Id);
            }
        }
    }

    [Fact]
    public async Task 输入exit_会话判退出并从列表消失()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "exit-test", 100, 30, "unit");
            var sink = new RecordingSink();
            session.Attach(sink, out _, out _);
            // 等子进程真正挂接伪控制台（banner 出现）再输入，等价于真实用户操作时序；
            // 挂接前写入的按键字节会被控制台初始化重置，不做产品级补发（已知边界）。
            await WaitForAsync(() => sink.Text, "Microsoft Windows");
            session.WriteInput("exit\r");

            var deadline = DateTime.UtcNow.AddSeconds(25);
            while (DateTime.UtcNow < deadline && !session.HasExited)
                await Task.Delay(200);

            session.HasExited.Should().BeTrue();
            session.IsAlive.Should().BeFalse();
            h.Service.Find(session.Id).Should().BeNull("OnExited 回调应从服务列表移除");
            h.Audit.Query(session.Id, "pty_exit").Should().NotBeEmpty();
        }
    }

    [Fact]
    public void Close_后会话不可用且重复关闭报错()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "close-test", 100, 30, "unit");
            h.Service.Close(session.Id);
            session.IsAlive.Should().BeFalse();
            h.Service.Find(session.Id).Should().BeNull();
            h.Service.Invoking(s => s.Close(session.Id)).Should().Throw<SmartTerminalException>()
                .Which.Code.Should().Be("pty_not_found");
        }
    }

    [Fact]
    public void 无效壳_报invalid_shell()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            h.Service.Invoking(s => s.Create("no-such-shell", null, null, 100, 30, "unit"))
                .Should().Throw<SmartTerminalException>().Which.Code.Should().Be("invalid_shell");
        }
    }

    [Fact]
    public void 审计_记录pty_open与pty_close()
    {
        if (OnWindows() is not { } h) return;
        using (h.Service)
        {
            var session = h.Service.Create("cmd", null, "audit-test", 100, 30, "unit");
            h.Service.ListSessions().Should().ContainSingle(s => s.Id == session.Id);
            h.Audit.Query(session.Id, "pty_open").Should().NotBeEmpty();
            h.Service.Close(session.Id);
            h.Audit.Query(session.Id, "pty_close").Should().NotBeEmpty();
        }
    }

    [Fact]
    public void 非Windows或无ConPTY_能力探测降级()
    {
        if (OperatingSystem.IsWindows())
        {
            // Windows 上不断言降级（探测结果取决于系统版本），只验证 Create 报错形状与 IsSupported 一致。
            var svc = new PtySessionService(new StubShells(), new MemoryAudit());
            using (svc)
            {
                if (!svc.IsSupported)
                    svc.Invoking(s => s.Create("cmd", null, null, 100, 30, "unit"))
                        .Should().Throw<SmartTerminalException>().Which.Code.Should().Be("pty_unsupported");
            }
            return;
        }
        var posix = new PtySessionService(new StubShells(), new MemoryAudit());
        using (posix)
        {
            posix.IsSupported.Should().BeFalse();
            posix.Invoking(s => s.Create("cmd", null, null, 100, 30, "unit"))
                .Should().Throw<SmartTerminalException>().Which.Code.Should().Be("pty_unsupported");
        }
    }

    [Fact]
    public void 默认壳_跟随检测器且不支持时为null()
    {
        // 单一真源核对：DefaultShellId 必须等于检测器的 PreferDefaultShellId，
        // 且仅在支持 ConPTY 时有值——前端「+」一键直开与下拉「默认」标记依赖此契约。
        var svc = new PtySessionService(new StubShells(), new MemoryAudit());
        using (svc)
        {
            if (svc.IsSupported)
                svc.DefaultShellId.Should().Be("cmd", "支持时应回落检测器首选壳");
            else
                svc.DefaultShellId.Should().BeNull("不支持时前端应据 supported=false 隐藏入口，默认壳无意义");
        }
    }

    /// <summary>列表顺序与首选壳刻意不一致的桩：复现「meta 报 pwsh 但 Create(null) 实际开 cmd」的双默认源缺陷。</summary>
    private sealed class StubShellsOrderTrap : IShellProfileDetector
    {
        private static readonly ShellProfileDto Cmd = new()
        {
            Id = "cmd",
            DisplayName = "Command Prompt",
            Executable = "cmd.exe",
            ArgumentsTemplate = "/d /c {command}",
            Kind = "cmd",
            Available = true,
        };

        // 真实进程仍用 cmd.exe 承载（测试只断言壳选择逻辑，不关心语言）
        private static readonly ShellProfileDto Preferred = new()
        {
            Id = "pwsh",
            DisplayName = "PowerShell 7+ (stub)",
            Executable = "cmd.exe",
            ArgumentsTemplate = null,
            Kind = "cmd",
            Available = true,
        };

        public IReadOnlyList<ShellProfileDto> ListProfiles() => new[] { Cmd, Preferred };

        public ShellProfileDto? Find(string shellId) =>
            string.Equals(shellId, Cmd.Id, StringComparison.OrdinalIgnoreCase) ? Cmd
            : string.Equals(shellId, Preferred.Id, StringComparison.OrdinalIgnoreCase) ? Preferred
            : null;

        public string? PreferDefaultShellId() => Preferred.Id;
    }

    [Fact]
    public void Create_省略壳_用首选壳而非列表顺序()
    {
        if (!OperatingSystem.IsWindows()) return;
        var svc = new PtySessionService(new StubShellsOrderTrap(), new MemoryAudit());
        using (svc)
        {
            if (!svc.IsSupported) return;
            svc.DefaultShellId.Should().Be("pwsh", "meta 应报检测器首选壳");
            var session = svc.Create(null, null, "order-trap", 100, 30, "unit");
            try
            {
                // 回归守卫：缺省壳必须与 DefaultShellId 同源；按列表顺序回落会错选排前的 cmd
                session.ShellId.Should().Be("pwsh");
            }
            finally
            {
                svc.Close(session.Id);
            }
        }
    }
}
