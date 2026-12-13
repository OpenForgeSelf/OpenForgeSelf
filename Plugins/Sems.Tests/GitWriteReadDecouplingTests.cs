using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.Sems.Services;
using ForgeSelf.Core;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// S4「写成功却报失败」+ S8「后端健壮性」回归（S4 / S8 收口）：
/// ① 写成功但状态回读失败 → 仍 success=true，且操作真实落地；
/// ② 重试同一写操作 → 409 + 「已存在」文案（不是「创建失败」）；
/// ③ 非 Win32Exception 异常 → 200 + success=false + 中文原因（不是 500 空体）；
/// ④ skip 超限 → 明确提示（不长阻塞）；
/// ⑤ 项目查询数不随项目总数线性增长（N+1）；
/// ⑥ 写操作留审计行（操作人 / 项目 / 分支 / 结果 / 耗时）。
/// </summary>
public class GitWriteReadDecouplingTests : IDisposable
{
    private readonly string _root;

    public GitWriteReadDecouplingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sems-s4s8", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        RunGit("init", "-q", "-b", "main");
        RunGit("config", "user.email", "t@t");
        RunGit("config", "user.name", "t");
        File.WriteAllText(Path.Combine(_root, "a.txt"), "v1\n");
        RunGit("add", "a.txt");
        RunGit("commit", "-qm", "init");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* 清理失败不判失败 */ }
    }

    // ------------------------------------------------------------------ ① 写成功 + 回读失败

    [Fact]
    public void CreateBranch_ReadBackFails_StillSuccess_AndBranchReallyExists()
    {
        // 桩：写命令照常跑真 git，只有 for-each-ref（列表回读）失败 —— 复刻「写成功却报失败」
        var runner = new StubGitRunner();
        runner.Override = args => args.Contains("for-each-ref")
            ? GitExecResult.Fault("git 列表回读失败（模拟 for-each-ref 不可用）")
            : null;

        var svc = NewService(runner: runner);
        var result = svc.CreateBranch(1, "dev", checkout: false);

        // 写操作仍报成功
        Assert.True(result.Success, result.Error);
        Assert.True(result.RefreshFailed);
        Assert.NotNull(result.RefreshMessage);
        Assert.Contains("状态刷新失败", result.RefreshMessage);

        // data 里也带同一信号（前端只看 data 时同样能区分）
        Assert.NotNull(result.Data);
        Assert.True(result.Data!.RefreshFailed);
        Assert.NotNull(result.Data.RefreshMessage);

        // 分支真的落地了（真 git 复核）
        Assert.Contains("dev", RunGitOut("branch", "--list"));
    }

    [Fact]
    public void SwitchBranch_ReadBackFails_StillSuccess_AndHeadMoved()
    {
        RunGit("branch", "dev");

        var runner = new StubGitRunner();
        runner.Override = args => args.Contains("for-each-ref")
            ? GitExecResult.Fault("git 列表回读失败（模拟 for-each-ref 不可用）")
            : null;

        var svc = NewService(runner: runner);
        var result = svc.SwitchBranch(1, "dev");

        Assert.True(result.Success, result.Error);
        Assert.True(result.RefreshFailed);
        Assert.Equal("dev", RunGitOut("rev-parse", "--abbrev-ref", "HEAD").Trim());
    }

    // ------------------------------------------------------------------ ② 重试 → 409 + 「已存在」

    [Fact]
    public void CreateBranch_RetrySameName_Returns409_AlreadyExists()
    {
        var svc = NewService();
        var first = svc.CreateBranch(1, "dev", checkout: false);
        Assert.True(first.Success, first.Error);

        var retry = svc.CreateBranch(1, "dev", checkout: false);

        Assert.False(retry.Success);
        Assert.Equal(SemsOpStatus.Conflict, retry.Status);
        Assert.Equal(409, retry.StatusCode);
        Assert.Contains("已存在", retry.Error);
        // 文案必须落在「已存在」语义，而不是「创建失败」
        Assert.DoesNotContain("创建失败", retry.Error);
    }

    [Fact]
    public void CreateBranch_WithCheckout_RetrySameName_Returns409_AlreadyExists()
    {
        var svc = NewService();
        Assert.True(svc.CreateBranch(1, "dev", checkout: true).Success);

        var retry = svc.CreateBranch(1, "dev", checkout: true);

        Assert.False(retry.Success);
        Assert.Equal(SemsOpStatus.Conflict, retry.Status);
        Assert.Contains("已存在", retry.Error);
    }

    // ------------------------------------------------------------------ ③ 异常兜底

    [Fact]
    public void NonWin32Exception_BecomesFailWithChineseReason_NotThrow()
    {
        // 注入式故障：子进程层报「非 Win32Exception 的异常」→ 服务层必须转成可读失败，不许逃逸
        var runner = new StubGitRunner
        {
            Override = _ => GitExecResult.Fault("git 子进程启动失败（InvalidOperationException）：模拟故障"),
        };

        var svc = NewService(runner: runner);
        var result = svc.CreateBranch(1, "dev", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.GitUnavailable, result.Status);
        Assert.Equal(200, result.StatusCode); // 设计内不可用 → HTTP 200 + success=false
        Assert.NotNull(result.Error);
        Assert.Contains("异常", result.Error);
    }

    [Fact]
    public void RunnerThrowingUnexpectedException_IsCaughtByService_NotThrow()
    {
        // 注入式故障：执行器直接抛异常（模拟进程启动/IO 的意外异常）
        var runner = new StubGitRunner
        {
            Override = _ => throw new InvalidOperationException("模拟非 Win32Exception 异常"),
        };

        var svc = NewService(runner: runner);
        var result = svc.CreateBranch(1, "dev", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.Contains("InvalidOperationException", result.Error);
    }

    [Fact]
    public void CancelledOperation_HasItsOwnMessage_DifferentFromTimeout()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var runner = new StubGitRunner();
        var svc = NewService(runner: runner);
        var result = svc.CreateBranch(1, "dev", checkout: false, cancellationToken: cts.Token);

        Assert.False(result.Success);
        Assert.Contains("取消", result.Error);
        // 取消 ≠ 超时：两处文案必须不同
        Assert.DoesNotContain("超时", result.Error);
    }

    // ------------------------------------------------------------------ ④ skip 上限

    [Fact]
    public void ListCommits_SkipBeyondLimit_ReturnsExplicitHint()
    {
        var svc = NewService();
        var result = svc.ListCommits(1, "main", skip: 999999, take: 50);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Contains("skip", result.Error);
        Assert.Contains(GitBranchService.MaxCommitSkip.ToString(), result.Error);
    }

    [Fact]
    public void ListCommits_SkipAtLimit_StillAllowed()
    {
        var svc = NewService();
        var result = svc.ListCommits(1, "main", skip: GitBranchService.MaxCommitSkip, take: 50);

        Assert.True(result.Success, result.Error);
    }

    // ------------------------------------------------------------------ ⑤ N+1

    [Fact]
    public void ProjectLookup_DoesNotScaleWithProjectCount()
    {
        // 100 个项目：单次请求的注册表调用数必须与项目总数无关
        var registry = new CountingProjectRegistry();
        for (var i = 1; i <= 100; i++)
            registry.Add(new ProjectInfo { Id = i, Root = _root, Name = $"p{i}" });

        var ctx = new Mock<IContext>();
        ctx.Setup(c => c.Get<IProjectRegistry>()).Returns(registry);
        var projects = new ProjectService(ctx.Object, Mock.Of<IRunnerService>());

        var svc = new GitBranchService(projects);
        var result = svc.ListBranches(50);

        Assert.True(result.Success, result.Error);
        // 直取单条：GetAll 0 次、GetCommands 0 次、Get 1 次（旧实现是 1 + 100 次）
        Assert.Equal(0, registry.GetAllCalls);
        Assert.Equal(0, registry.GetCommandsCalls);
        Assert.Equal(1, registry.GetCalls);
    }

    // ------------------------------------------------------------------ ⑥ 审计留痕

    [Fact]
    public void WriteOperations_EmitAuditLine()
    {
        var logger = new CapturingLogger<GitBranchService>();
        var svc = NewService(logger: logger);

        svc.CreateBranch(1, "dev", checkout: false, actor: "测试员");

        var line = Assert.Single(logger.Lines);
        Assert.Contains("审计", line);
        Assert.Contains("操作人=测试员", line);
        Assert.Contains("操作=创建分支", line);
        Assert.Contains("项目=1:repo", line);
        Assert.Contains("分支=dev", line);
        Assert.Contains("结果=成功", line);
        Assert.Contains("耗时=", line);
    }

    [Fact]
    public void FailedWriteOperations_AlsoEmitAuditLine()
    {
        var logger = new CapturingLogger<GitBranchService>();
        var svc = NewService(logger: logger);

        svc.CreateBranch(1, "dev", checkout: false, actor: "测试员");
        svc.CreateBranch(1, "dev", checkout: false, actor: "测试员"); // 重名 → 409

        Assert.Equal(2, logger.Lines.Count);
        Assert.Contains("结果=失败", logger.Lines[1]);
    }

    // ------------------------------------------------------------------ 分支名语义（S8）

    [Fact]
    public void SwitchBranch_ToHead_Rejected()
    {
        var svc = NewService();
        var result = svc.SwitchBranch(1, "HEAD");

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Contains("HEAD", result.Error);
    }

    [Fact]
    public void SwitchBranch_ToRemoteTrackingName_Rejected()
    {
        RunGit("remote", "add", "origin", "https://example.invalid/x.git");
        var svc = NewService();
        var result = svc.SwitchBranch(1, "origin/main");

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
        Assert.Contains("不是既有本地分支", result.Error);
    }

    [Fact]
    public void SwitchBranch_ToFileName_Rejected()
    {
        var svc = NewService();
        var result = svc.SwitchBranch(1, "a.txt");

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
        Assert.Contains("不是既有本地分支", result.Error);
    }

    [Fact]
    public void CreateBranch_NamedAfterExistingFile_Rejected()
    {
        var svc = NewService();
        var result = svc.CreateBranch(1, "a.txt", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Contains("同名", result.Error);
    }

    [Fact]
    public void CreateBranch_NamedAsRemoteTrackingBranch_Rejected()
    {
        RunGit("remote", "add", "origin", "https://example.invalid/x.git");
        RunGit("update-ref", "refs/remotes/origin/main", "HEAD");

        var svc = NewService();
        var result = svc.CreateBranch(1, "origin/main", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Contains("远端跟踪分支", result.Error);
    }

    // ------------------------------------------------------------------ 脚手架

    private GitBranchService NewService(
        IGitCommandRunner? runner = null,
        ILogger<GitBranchService>? logger = null)
    {
        var projects = new Mock<IProjectService>();
        projects.Setup(x => x.GetProject(1)).Returns(new ProjectInfo { Id = 1, Root = _root, Name = "repo" });
        projects.Setup(x => x.GetProject(2)).Returns(new ProjectInfo { Id = 2, Root = Path.Combine(_root, "plain"), Name = "plain" });
        return new GitBranchService(projects.Object, timeout: null, logger: logger, runner: runner);
    }

    private void RunGit(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git")
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(' ', args)} 失败: {p.StandardError.ReadToEnd()}");
    }

    private string RunGitOut(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git")
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(' ', args)} 失败: {p.StandardError.ReadToEnd()}");
        return p.StandardOutput.ReadToEnd();
    }
}

/// <summary>可注入的 git 执行器桩：按命令关键字注入故障（S4/S8 故障路径必须可复现）。</summary>
public sealed class StubGitRunner : IGitCommandRunner
{
    private readonly GitCommandRunner _inner = new();

    /// <summary>返回非 null 即视为「强制这次执行的结果」；抛异常即模拟执行器自身炸掉。</summary>
    public Func<IReadOnlyList<string>, GitExecResult?>? Override { get; set; }

    /// <summary>已执行的命令（便于断言调用序列）。</summary>
    public List<string> Calls { get; } = new();

    public GitExecResult Run(string workingDirectory, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Calls.Add(string.Join(' ', args));
        var forced = Override?.Invoke(args);
        return forced ?? _inner.Run(workingDirectory, args, timeout, cancellationToken);
    }
}

/// <summary>捕获日志行的 ILogger（审计留痕断言用）。</summary>
public sealed class CapturingLogger<T> : ILogger<T>
{
    public List<string> Lines { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Lines.Add(formatter(state, exception));
}

/// <summary>计数用的项目注册表桩（N+1 断言：GetAll / GetCommands 调用次数）。</summary>
public sealed class CountingProjectRegistry : IProjectRegistry
{
    private readonly Dictionary<int, ProjectInfo> _items = new();

    public int GetAllCalls { get; private set; }

    public int GetCalls { get; private set; }

    public int GetCommandsCalls { get; private set; }

    public void Add(ProjectInfo project) => _items[project.Id] = project;

    public List<ProjectInfo> GetAll()
    {
        GetAllCalls++;
        return _items.Values.ToList();
    }

    public ProjectInfo? Get(int id)
    {
        GetCalls++;
        return _items.TryGetValue(id, out var item) ? item : null;
    }

    public List<RunCommandInfo> GetCommands(int projectId)
    {
        GetCommandsCalls++;
        return new List<RunCommandInfo>();
    }

    public bool Register(string root, out string? error) => Register(root, null, out error);

    public bool Register(string root, string? source, out string? error)
    {
        error = null;
        return true;
    }

    public bool Update(int id, ProjectUpdate update) => false;

    public bool Remove(int id, out string? error)
    {
        error = null;
        return false;
    }

    public int AddCommand(int projectId, RunCommandInfo command) => 0;

    public bool UpdateCommand(int commandId, RunCommandUpdate update) => false;

    public bool DeleteCommand(int commandId) => false;
}
