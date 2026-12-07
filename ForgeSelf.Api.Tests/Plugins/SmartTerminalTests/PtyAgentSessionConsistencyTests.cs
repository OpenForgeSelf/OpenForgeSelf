using System.Text.Json;
using FluentAssertions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using ForgeSelf.Api.Plugins.SmartTerminal.Services;
using ForgeSelf.Core;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ForgeSelf.Api.Tests.Plugins.SmartTerminalTests;

/// <summary>
/// PTY 真终端（id 形如 p + 10 位十六进制）与 st_* 三接口必须认同一份会话。
/// 复现：界面「打开终端」只登记 PtySessionService，st_list_sessions / st_run_command / st_get_output
/// 却只查 V2 内存表，于是列表为空、查输出 not_found，而命令路由有时仍能入队。
/// </summary>
public class PtyAgentSessionConsistencyTests
{
    private readonly ITestOutputHelper _out;
    public PtyAgentSessionConsistencyTests(ITestOutputHelper output) => _out = output;

    private sealed class PsShells : IShellProfileDetector
    {
        private readonly ShellProfileDto _ps;
        public PsShells()
        {
            var exe = ShellProfileDetector.LocateShell("powershell")
                      ?? ShellProfileDetector.LocateShell("pwsh")
                      ?? "powershell.exe";
            var kind = exe.Contains("pwsh", StringComparison.OrdinalIgnoreCase) ? "pwsh" : "powershell";
            _ps = new ShellProfileDto
            {
                Id = kind,
                DisplayName = "PowerShell",
                Executable = exe,
                Kind = kind,
                Available = true
            };
        }

        public IReadOnlyList<ShellProfileDto> ListProfiles() => new[] { _ps };
        public ShellProfileDto? Find(string shellId) =>
            string.Equals(shellId, _ps.Id, StringComparison.OrdinalIgnoreCase) ? _ps : null;
        public string? PreferDefaultShellId() => _ps.Id;
    }

    private sealed class MemoryAudit : IAuditLogStore
    {
        public void Append(AuditEventDto evt) { }
        public IReadOnlyList<AuditEventDto> Query(string? sessionId = null, string? kind = null, string? agentId = null, int take = 100, int skip = 0)
            => Array.Empty<AuditEventDto>();
    }

    private static PermissionClassifier RulesFromDefault()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SmartTerminalTests", "pty-agent-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var bundled = Path.Combine(AppContext.BaseDirectory, "Data", "permission-rules.default.json");
        if (!File.Exists(bundled))
        {
            bundled = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                "Plugins", "SmartTerminal", "Data", "permission-rules.default.json"));
        }
        File.Copy(bundled, Path.Combine(dir, "permission-rules.json"), overwrite: true);
        return new PermissionClassifier(dir);
    }

    [Fact]
    public void 路由层不截断引号与分号_afterIndex是afterSeq别名()
    {
        var (id, command) = StToolArgs.ReadRun(
            "{\"SessionId\":\"p04bbf97810\",\"command\":\"Write-Output \\\"terminal-test\\\"; Write-Output \\\"quote;kept\\\"\"}");
        id.Should().Be("p04bbf97810");
        command.Should().Be("Write-Output \"terminal-test\"; Write-Output \"quote;kept\"");

        var (sid, after) = StToolArgs.ReadOutput("{\"sessionId\":\"p04bbf97810\",\"afterIndex\":3}");
        sid.Should().Be("p04bbf97810");
        after.Should().Be(3);

        var (_, seq) = StToolArgs.ReadOutput("{\"sessionId\":\"p04bbf97810\",\"afterSeq\":0,\"afterIndex\":9}");
        seq.Should().Be(0);
    }

    [Fact(Timeout = 90000)]
    public async Task PTY会话_三接口同时认识_只读命令能读到回显_写命令仍须人工审批()
    {
        if (!OperatingSystem.IsWindows()) return;
        var audit = new MemoryAudit();
        var shells = new PsShells();
        using var pty = new PtySessionService(shells, audit);
        if (!pty.IsSupported)
        {
            pty.Dispose();
            return;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var v2 = new TerminalSessionService(shells, RulesFromDefault(), audit, new StMemoryCatalog(), pty: pty);
        var host = new ServiceCollection().AddSingleton<ISmartTerminalV2>(v2).BuildServiceProvider();
        using var root = new Context();
        root.Register(typeof(IServiceProvider), host);
        var listTool = new StListSessionsToolFunction("smart-terminal", root);
        var runTool = new StRunCommandToolFunction("smart-terminal", root);
        var getTool = new StGetOutputToolFunction("smart-terminal", root);

        var missing = "pdeadbeef00";
        var missingList = await listTool.ExecuteAsync("{}");
        var missingRun = await runTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = missing, command = "Get-Location" }));
        var missingGet = await getTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = missing, afterSeq = 0 }));
        _out.WriteLine("missing list: " + missingList);
        _out.WriteLine("missing run: " + missingRun);
        _out.WriteLine("missing get: " + missingGet);
        AssertNotFoundTogether(missingList, missingRun, missingGet, missing);

        PtySession session;
        try
        {
            session = pty.Create(shells.PreferDefaultShellId(), home, "agent-pty", 100, 30, "ui");
        }
        catch (SmartTerminalException)
        {
            return;
        }

        try
        {
            var listed = await listTool.ExecuteAsync("{}");
            _out.WriteLine("list: " + listed);
            SessionIds(listed).Should().Contain(session.Id);

            var readCmd = "Get-Location; $PSVersionTable.PSVersion";
            var ran = await runTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, command = readCmd }));
            _out.WriteLine("run read: " + ran);
            using (var doc = JsonDocument.Parse(ran))
            {
                doc.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
                var data = doc.RootElement.GetProperty("data");
                data.GetProperty("status").GetString().Should().Be("done");
                data.GetProperty("decision").GetString().Should().Be("allow");
                data.GetProperty("block").GetProperty("command").GetString().Should().Be(readCmd);
                var echoed = data.GetProperty("block").GetProperty("output").GetString() ?? "";
                echoed.Should().Contain(home);
                echoed.Should().Contain("Major");
                (data.GetProperty("cwd").GetString() ?? "").Should().Contain(home);
            }

            var output = await getTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, afterSeq = 0 }));
            _out.WriteLine("get read: " + output);
            BlockText(output).Should().Contain(home);

            var quoted = "Write-Output \"terminal-test\"; Write-Output \"quote;kept\"";
            var ranQuoted = await runTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, command = quoted }));
            _out.WriteLine("run quoted: " + ranQuoted);
            using (var doc = JsonDocument.Parse(ranQuoted))
            {
                var block = doc.RootElement.GetProperty("data").GetProperty("block");
                block.GetProperty("command").GetString().Should().Be(quoted);
                var echoed = block.GetProperty("output").GetString() ?? "";
                echoed.Should().Contain("terminal-test").And.Contain("quote;kept");
            }

            var writePath = Path.Combine(Path.GetTempPath(), "st-no-write-" + Guid.NewGuid().ToString("N") + ".txt");
            var writeCmd = $"Set-Content -LiteralPath '{writePath}' -Value 'should-not-exist'";
            var ranWrite = await runTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, command = writeCmd }));
            _out.WriteLine("run write: " + ranWrite);
            using (var doc = JsonDocument.Parse(ranWrite))
            {
                doc.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
                var data = doc.RootElement.GetProperty("data");
                data.GetProperty("status").GetString().Should().Be("awaiting_approval");
                data.GetProperty("decision").GetString().Should().Be("ask");
            }
            File.Exists(writePath).Should().BeFalse("AskWrite 下写命令不得自动执行");

            var agentApprove = () => v2.ResolveApprovalV2("ap-nope", "approve", "agent", isAgent: true);
            agentApprove.Should().Throw<SmartTerminalException>().Which.Code.Should().Be("forbidden");

            var still = await listTool.ExecuteAsync("{}");
            SessionIds(still).Should().Contain(session.Id);
            var afterWrite = await getTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, afterIndex = 0 }));
            _out.WriteLine("get after write: " + afterWrite);
            afterWrite.Should().Contain("awaiting_approval");
            afterWrite.Should().NotContain("\"code\":\"not_found\"");
        }
        finally
        {
            try { pty.Close(session.Id); } catch { /* 已退出 */ }
            var goneList = await listTool.ExecuteAsync("{}");
            var goneRun = await runTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, command = "Get-Location" }));
            var goneGet = await getTool.ExecuteAsync(JsonSerializer.Serialize(new { sessionId = session.Id, afterSeq = 0 }));
            _out.WriteLine("gone list: " + goneList);
            _out.WriteLine("gone run: " + goneRun);
            _out.WriteLine("gone get: " + goneGet);
            AssertNotFoundTogether(goneList, goneRun, goneGet, session.Id);
        }
    }

    private static IEnumerable<string> SessionIds(string listJson)
    {
        using var doc = JsonDocument.Parse(listJson);
        foreach (var row in doc.RootElement.GetProperty("data").EnumerateArray())
            yield return row.GetProperty("id").GetString() ?? "";
    }

    private static string BlockText(string outputJson)
    {
        using var doc = JsonDocument.Parse(outputJson);
        var data = doc.RootElement.GetProperty("data");
        var sb = new System.Text.StringBuilder();
        foreach (var row in data.GetProperty("items").EnumerateArray())
            sb.AppendLine(row.GetProperty("output").GetString());
        if (data.TryGetProperty("cwd", out var cwd)) sb.Append(cwd.GetString());
        return sb.ToString();
    }

    private static void AssertNotFoundTogether(string listJson, string runJson, string getJson, string sessionId)
    {
        SessionIds(listJson).Should().NotContain(sessionId);
        using var run = JsonDocument.Parse(runJson);
        using var get = JsonDocument.Parse(getJson);
        run.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        get.RootElement.GetProperty("success").GetBoolean().Should().BeFalse();
        run.RootElement.GetProperty("code").GetString().Should().Be("not_found");
        get.RootElement.GetProperty("code").GetString().Should().Be("not_found");
        run.RootElement.GetProperty("error").GetString().Should().Be("会话不存在");
        get.RootElement.GetProperty("error").GetString().Should().Be("会话不存在");
    }
}
