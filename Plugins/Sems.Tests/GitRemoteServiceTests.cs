using ForgeSelf.Api.Plugins.Sems.Services;
using ForgeSelf.Abstractions;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// GitRemoteService 测试（需求 05-git-remote）：
/// 纯函数层（push 两步决策、错误全分类表）+ 进程级集成测试
/// （bare 远端 + 双 clone 走真实 git 子进程，验证 fetch/push/pull 端到端语义）。
/// </summary>
public class GitRemoteServiceTests : IDisposable
{
    private readonly string _dbDir;
    private readonly string _remote;  // bare 远端（模拟 origin）
    private readonly string _root;    // 被测仓库（clone 自 bare，origin / upstream 就绪）
    private readonly string _writer;  // 模拟「别人往远端推新提交」的另一 clone

    public GitRemoteServiceTests()
    {
        _dbDir = Path.Combine(Path.GetTempPath(), "sems-git-remote-it", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dbDir);
        _remote = Path.Combine(_dbDir, "remote.git");
        _root = Path.Combine(_dbDir, "repo");
        _writer = Path.Combine(_dbDir, "writer");

        RunGit(_dbDir, "init", "-q", "--bare", "-b", "main", "remote.git");
        // writer 先 clone 空仓库做首个提交并发布；随后 repo 再 clone（自动带上 origin 与 upstream）
        RunGit(_dbDir, "clone", "-q", _remote, "writer");
        RunGit(_writer, "config", "user.email", "t@t");
        RunGit(_writer, "config", "user.name", "t");
        File.WriteAllText(Path.Combine(_writer, "base.txt"), "base\n");
        RunGit(_writer, "add", "-A");
        RunGit(_writer, "commit", "-qm", "base");
        RunGit(_writer, "push", "-qu", "origin", "main");

        RunGit(_dbDir, "clone", "-q", _remote, "repo");
        RunGit(_root, "config", "user.email", "t@t");
        RunGit(_root, "config", "user.name", "t");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dbDir, recursive: true); } catch { /* 清理失败不判失败 */ }
    }

    // ---------- 进程级集成：fetch / push / pull 真实回路 ----------

    [Fact]
    public void Fetch_RemoteHasNewCommit_BehindBecomesFresh()
    {
        // 推远端后本地 status.behind 仍 0（远端追踪分支未刷新）；fetch 后变 1——验证「fetch 刷新远端认知」
        WriterCommitAndPush("v2\n");
        var projects = NewProjectsMock();
        var status = new GitStatusService(projects.Object);
        Assert.Equal(0, status.GetStatus(1).Data!.Behind);

        var svc = new GitRemoteService(projects.Object, status);
        var result = svc.Fetch(1);

        Assert.True(result.Success, result.Error);
        Assert.Equal(1, result.Data!.Behind);
        Assert.Equal("origin/main", result.Data.Upstream);
    }

    [Fact]
    public void Push_NoUpstream_AutoPublishesWithSetUpstream()
    {
        // 首推场景：unset upstream 后裸推必报 has no upstream，服务应自动 push -u origin HEAD 重试并回填 upstream
        LocalCommit("local\n");
        RunGit(_root, "branch", "--unset-upstream", "main");

        var svc = NewService(out _);
        var result = svc.Push(1);

        Assert.True(result.Success, result.Error);
        Assert.Equal(0, result.Data!.Ahead);
        Assert.Equal("origin/main", result.Data.Upstream);
    }

    [Fact]
    public void Push_NonFastForward_RejectedWithPullGuidance()
    {
        // 远端先有新提交，本地不知情直接推 → 被拒，文案引导先拉取
        WriterCommitAndPush("remote\n");
        LocalCommit("local\n");

        var svc = NewService(out _);
        var result = svc.Push(1);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Conflict, result.Status);
        Assert.Contains("先拉取", result.Error);
    }

    [Fact]
    public void Pull_FastForward_UpdatesWorkingCopyAndClearsBehind()
    {
        WriterCommitAndPush("v2\n");
        var svc = NewService(out _);

        var result = svc.Pull(1);

        Assert.True(result.Success, result.Error);
        Assert.Equal(0, result.Data!.Behind);
        // 快进真落地：工作区文件内容同步为远端版本（Windows 下 git checkout 会做 CRLF 转换，去行尾再比）
        Assert.Equal("v2", File.ReadAllText(Path.Combine(_root, "base.txt")).TrimEnd('\r', '\n'));
    }

    [Fact]
    public void Pull_Diverged_RejectsWithoutCreatingMergeCommit()
    {
        // 本地与远端各有一个提交 → --ff-only 拒绝；不产生合并提交、本地 HEAD 不动
        WriterCommitAndPush("remote\n");
        LocalCommit("local\n");
        var headBefore = RunGitOut(_root, "rev-parse", "HEAD");

        var svc = NewService(out _);
        var result = svc.Pull(1);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Conflict, result.Status);
        Assert.Contains("分叉", result.Error);
        Assert.Equal("0", RunGitOut(_root, "rev-list", "--count", "--merges", "HEAD"));
        Assert.Equal(headBefore, RunGitOut(_root, "rev-parse", "HEAD"));
    }

    [Fact]
    public void Operations_UnknownProject_ReturnNotFound()
    {
        var svc = NewService(out _);
        Assert.Equal(SemsOpStatus.NotFound, svc.Fetch(99).Status);
        Assert.Equal(SemsOpStatus.NotFound, svc.Push(99).Status);
        Assert.Equal(SemsOpStatus.NotFound, svc.Pull(99).Status);
    }

    // ---------- 测试脚手架 ----------

    /// <summary>在指定目录跑 git；失败直接抛（测试环境 git 异常要立刻暴露，不静默）。</summary>
    private static void RunGit(string cwd, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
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

    /// <summary>跑 git 并取 stdout（合并提交数、HEAD 指纹等只读检查用）。</summary>
    private static string RunGitOut(string cwd, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git")
        {
            WorkingDirectory = cwd,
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
        return p.StandardOutput.ReadToEnd().Trim();
    }

    private Mock<IProjectService> NewProjectsMock()
    {
        var projects = new Mock<IProjectService>();
        projects.Setup(x => x.GetProjects()).Returns(
        [
            new ProjectInfo { Id = 1, Root = _root, Name = "repo" },
        ]);
        // N+1 修复（S8）：远端服务按 id 直取项目
        projects.Setup(x => x.GetProject(1)).Returns(new ProjectInfo { Id = 1, Root = _root, Name = "repo" });
        return projects;
    }

    private GitRemoteService NewService(out Mock<IProjectService> projects)
    {
        projects = NewProjectsMock();
        return new GitRemoteService(projects.Object, new GitStatusService(projects.Object));
    }

    /// <summary>writer 提交并推远端（模拟远端出现新提交）。</summary>
    private void WriterCommitAndPush(string content)
    {
        File.WriteAllText(Path.Combine(_writer, "base.txt"), content);
        RunGit(_writer, "commit", "-qam", "w");
        RunGit(_writer, "push", "-q", "origin", "main");
    }

    /// <summary>repo 本地提交（不推，制造 ahead / 分叉）。</summary>
    private void LocalCommit(string content)
    {
        File.WriteAllText(Path.Combine(_root, "base.txt"), content);
        RunGit(_root, "commit", "-qam", "l");
    }
}

/// <summary>GitRemoteOps.NextPushArgs：push 两步决策边界直锁（需求 05-git-remote）。</summary>
public class GitRemoteOpsTests
{
    [Fact]
    public void NoUpstreamStderr_ReturnsSetUpstreamRetryArgs()
    {
        var args = GitRemoteOps.NextPushArgs("fatal: The current branch main has no upstream branch.");
        Assert.NotNull(args);
        Assert.Equal(new[] { "push", "-u", "origin", "HEAD" }, args);
    }

    [Theory]
    [InlineData("fatal: Authentication failed for 'https://x'")]
    [InlineData("! [rejected]        main -> main (non-fast-forward)")]
    [InlineData(null)]
    public void OtherFailures_DoNotTriggerRetry(string? stderr)
    {
        // 只有「无上游」才触发两步重试；认证失败 / 被拒 / 空 stderr 一律按普通失败分类，绝不盲目重试
        Assert.Null(GitRemoteOps.NextPushArgs(stderr));
    }
}

/// <summary>GitRemoteErrors.Classify 全分类表：git stderr → (状态, 中文文案)。</summary>
public class GitRemoteErrorClassifyTests
{
    [Theory]
    [InlineData("fatal: not a git repository (or any of the parent directories): .git",
        SemsOpStatus.GitUnavailable, "不是 Git 仓库")]
    [InlineData("git 执行超时（上限 60 秒），请稍后重试", SemsOpStatus.GitUnavailable, "超时")]
    [InlineData("fatal: Not possible to fast-forward, aborting.", SemsOpStatus.Conflict, "分叉")]
    [InlineData("! [rejected]        main -> main (non-fast-forward)", SemsOpStatus.Conflict, "先拉取")]
    [InlineData("error: Your local changes to the following files would be overwritten by merge:",
        SemsOpStatus.Conflict, "覆盖")]
    [InlineData("fatal: The current branch dev has no upstream branch.", SemsOpStatus.Conflict, "上游")]
    [InlineData("fatal: No configured push destination.", SemsOpStatus.NotFound, "远端仓库")]
    [InlineData("fatal: could not read Username for 'https://x': terminal prompts disabled",
        SemsOpStatus.GitUnavailable, "认证")]
    [InlineData("fatal: Couldn't find remote ref refs/heads/feature", SemsOpStatus.NotFound, "找不到对应分支")]
    [InlineData("fatal: something brand new", SemsOpStatus.GitUnavailable, "something brand new")]
    public void Classify_MapsKnownFailures(string stderr, SemsOpStatus expected, string keyword)
    {
        var (status, message) = GitRemoteErrors.Classify("push", stderr);
        Assert.Equal(expected, status);
        Assert.Contains(keyword, message);
    }

    [Fact]
    public void Classify_NullStderr_FallsBackToReadableMessage()
    {
        // 兜底文案带操作名，不给出空白错误
        var (status, message) = GitRemoteErrors.Classify("fetch", null);
        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Contains("fetch", message);
    }
}
