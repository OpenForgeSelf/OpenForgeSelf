using ForgeSelf.Api.Plugins.Sems.Services;
using ForgeSelf.Abstractions;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// GitBranchService 进程级集成测试（需求 04-git-branches）：真实 git 仓库上验证
/// 列出 / 创建（含立即切换）/ 切换 / 安全删除 主链路，以及非法名、重名、删当前分支、非 git 目录。
/// 风格对齐 GitStatusServiceIntegrationTests。
/// </summary>
public class GitBranchServiceIntegrationTests : IDisposable
{
    private readonly string _root;
    private readonly string _dbDir;

    public GitBranchServiceIntegrationTests()
    {
        _dbDir = Path.Combine(Path.GetTempPath(), "sems-git-branch-it", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dbDir);
        _root = Path.Combine(_dbDir, "repo");
        Directory.CreateDirectory(_root);
        RunGit("init", "-q", "-b", "main");
        RunGit("config", "user.email", "t@t");
        RunGit("config", "user.name", "t");
        // 首次提交，main 成为真实分支
        File.WriteAllText(Path.Combine(_root, "a.txt"), "v1\n");
        RunGit("add", "a.txt");
        RunGit("commit", "-qm", "init");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dbDir, recursive: true); } catch { /* 清理失败不判失败 */ }
    }

    /// <summary>在仓库根跑 git（git 失败直接抛，测试环境 git 缺失时立刻暴露）。</summary>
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

    private GitBranchService NewService()
    {
        var projects = new Mock<IProjectService>();
        projects.Setup(x => x.GetProjects()).Returns(
        [
            new ProjectInfo { Id = 1, Root = _root, Name = "repo" },
            new ProjectInfo { Id = 2, Root = Path.Combine(_dbDir, "plain"), Name = "plain" },
        ]);
        // N+1 修复（S8）：分支服务按 id 直取项目（不再走 GetProjects 全表 + 每项目一次 GetCommands）
        projects.Setup(x => x.GetProject(1)).Returns(new ProjectInfo { Id = 1, Root = _root, Name = "repo" });
        projects.Setup(x => x.GetProject(2)).Returns(new ProjectInfo { Id = 2, Root = Path.Combine(_dbDir, "plain"), Name = "plain" });
        return new GitBranchService(projects.Object);
    }

    [Fact]
    public void ListBranches_ShowsCurrentMain()
    {
        var svc = NewService();
        var result = svc.ListBranches(1);

        Assert.True(result.Success, result.Error);
        Assert.Single(result.Data!.Branches);
        Assert.Equal("main", result.Data.Branches[0].Name);
        Assert.True(result.Data.Branches[0].Current);
        Assert.NotNull(result.Data.Branches[0].Head);
        Assert.False(result.Data.Detached);
    }

    [Fact]
    public void Create_ThenSwitch_ThenDelete_FullLoop()
    {
        var svc = NewService();

        // 创建（不切换）：仍停留在 main
        var created = svc.CreateBranch(1, "dev", checkout: false);
        Assert.True(created.Success, created.Error);
        Assert.Equal(2, created.Data!.Branches.Count);
        Assert.True(created.Data.Branches.Single(b => b.Name == "main").Current);
        Assert.False(created.Data.Branches.Single(b => b.Name == "dev").Current);

        // 切换：dev 变当前
        var switched = svc.SwitchBranch(1, "dev");
        Assert.True(switched.Success, switched.Error);
        Assert.True(switched.Data!.Branches.Single(b => b.Name == "dev").Current);

        // 删除 main（非当前，已合并到 dev——dev 从 main 切出且无新提交）
        var deleted = svc.DeleteBranch(1, "main");
        Assert.True(deleted.Success, deleted.Error);
        Assert.Equal(["dev"], deleted.Data!.Branches.Select(b => b.Name).ToArray());
    }

    [Fact]
    public void CreateWithCheckout_SwitchesAtomically()
    {
        var svc = NewService();
        var result = svc.CreateBranch(1, "feature/x", checkout: true);

        Assert.True(result.Success, result.Error);
        Assert.True(result.Data!.Branches.Single(b => b.Name == "feature/x").Current);
    }

    [Fact]
    public void Create_InvalidName_ReturnsInvalid400()
    {
        var svc = NewService();
        var result = svc.CreateBranch(1, "bad name", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Equal(400, result.StatusCode);
    }

    [Fact]
    public void Create_Duplicate_Conflict409()
    {
        var svc = NewService();
        var result = svc.CreateBranch(1, "main", checkout: false);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Conflict, result.Status);
        Assert.Contains("已存在", result.Error);
    }

    [Fact]
    public void Switch_CurrentBranch_SucceedsAsNoop()
    {
        var svc = NewService();
        var result = svc.SwitchBranch(1, "main");
        Assert.True(result.Success, result.Error);
    }

    [Fact]
    public void Switch_Nonexistent_NotFound()
    {
        var svc = NewService();
        var result = svc.SwitchBranch(1, "nope");
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
    }

    [Fact]
    public void Delete_CurrentBranch_ConflictWithReadableReason()
    {
        var svc = NewService();
        var result = svc.DeleteBranch(1, "main");

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Conflict, result.Status);
        Assert.Contains("当前", result.Error);
    }

    [Fact]
    public void Delete_NotFullyMerged_ConflictKeepsBranch()
    {
        // 建 dev 并切过去提交，回 main 后删 dev → git 拒绝（未合并），分支仍在
        var svc = NewService();
        Assert.True(svc.CreateBranch(1, "dev", checkout: true).Success);
        File.WriteAllText(Path.Combine(_root, "only-on-dev.txt"), "x\n");
        RunGit("add", "only-on-dev.txt");
        RunGit("commit", "-qm", "on dev");
        RunGit("switch", "-q", "main");

        var result = svc.DeleteBranch(1, "dev");

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.Conflict, result.Status);
        Assert.Contains("未合并", result.Error);
        Assert.Contains(svc.ListBranches(1).Data!.Branches, b => b.Name == "dev");
    }

    [Fact]
    public void ListBranches_NonGitDir_GitUnavailableButHttp200()
    {
        var plain = Path.Combine(_dbDir, "plain");
        Directory.CreateDirectory(plain);
        // 让该目录「确定不是任何仓库」：放一个指向不存在路径的 .git 文件。
        // 不这么做的话，若临时目录恰好落在某个 git 仓库内（CI/沙箱都可能），
        // git 会向上找到那个仓库并成功返回，测试就误判成「可用」。
        File.WriteAllText(Path.Combine(plain, ".git"), "gitdir: " + Path.Combine(plain, "no-such-gitdir"));

        var svc = NewService();
        var result = svc.ListBranches(2);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.GitUnavailable, result.Status);
        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public void ListBranches_UnknownProject_ReturnsNotFound()
    {
        var svc = NewService();
        var result = svc.ListBranches(999);
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
    }

    /* ---------------- 提交分页（需求 04 追加） ---------------- */

    /// <summary>在当前分支追加空提交（--allow-empty，专供分页用例造历史）。</summary>
    private void AddCommits(int count)
    {
        for (var i = 1; i <= count; i++)
            RunGit("commit", "--allow-empty", "-qm", $"c{i:D3}");
    }

    [Fact]
    public void ListCommits_Paginates_FiftyThenRest()
    {
        AddCommits(55); // 含 init 共 56 条

        var svc = NewService();
        var page1 = svc.ListCommits(1, "main", skip: 0, take: 50);

        Assert.True(page1.Success, page1.Error);
        Assert.Equal(50, page1.Data!.Commits.Count);
        Assert.True(page1.Data.HasMore);
        // 从新到旧：最新一条排第一
        Assert.Equal("c055", page1.Data.Commits[0].Subject);
        Assert.All(page1.Data.Commits, c =>
        {
            Assert.Equal(7, c.Sha.Length);
            Assert.Equal("t", c.Author);
            Assert.NotNull(c.Date);
        });

        var page2 = svc.ListCommits(1, "main", skip: 50, take: 50);
        Assert.True(page2.Success, page2.Error);
        Assert.Equal(6, page2.Data!.Commits.Count);
        Assert.False(page2.Data.HasMore);
        Assert.Equal("init", page2.Data.Commits[^1].Subject);
    }

    [Fact]
    public void ListCommits_SkipBeyondHistory_ReturnsEmpty()
    {
        var svc = NewService();
        var result = svc.ListCommits(1, "main", skip: 100, take: 50);

        Assert.True(result.Success, result.Error);
        Assert.Empty(result.Data!.Commits);
        Assert.False(result.Data.HasMore);
    }

    [Fact]
    public void ListCommits_ZeroTake_UsesDefaultPageSize()
    {
        AddCommits(60); // 共 61 条，take=0 应回退默认 50

        var svc = NewService();
        var result = svc.ListCommits(1, "main", skip: 0, take: 0);

        Assert.True(result.Success, result.Error);
        Assert.Equal(50, result.Data!.Commits.Count);
        Assert.True(result.Data.HasMore);
    }

    [Fact]
    public void ListCommits_UnknownBranch_NotFound404()
    {
        var svc = NewService();
        var result = svc.ListCommits(1, "nope", skip: 0, take: 50);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public void ListCommits_InvalidName_ReturnsInvalid400()
    {
        var svc = NewService();
        var result = svc.ListCommits(1, "bad name", skip: 0, take: 50);

        Assert.Equal(SemsOpStatus.Invalid, result.Status);
        Assert.Equal(400, result.StatusCode);
    }
}
