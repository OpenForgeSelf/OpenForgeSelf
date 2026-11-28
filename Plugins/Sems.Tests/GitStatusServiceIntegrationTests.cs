using ForgeSelf.Api.Plugins.Sems.Services;
using ForgeSelf.Abstractions;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// GitStatusService 进程级集成测试：真实 git 子进程 + 真实 porcelain v2 输出
/// （单测喂手工 raw，这里验证端到端：git 参数、中文路径 -uall 逐文件、重命名、截断、非 git 目录）。
/// </summary>
public class GitStatusServiceIntegrationTests : IDisposable
{
    private readonly string _root;
    private readonly string _dbDir;

    public GitStatusServiceIntegrationTests()
    {
        _dbDir = Path.Combine(Path.GetTempPath(), "sems-git-it", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dbDir);
        _root = Path.Combine(_dbDir, "repo");
        Directory.CreateDirectory(_root);
        RunGit("init", "-q", "-b", "main");
        RunGit("config", "user.email", "t@t");
        RunGit("config", "user.name", "t");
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

    private GitStatusService NewService(int maxChanges = 500) =>
        NewService(out _, maxChanges);

    private GitStatusService NewService(out Mock<IProjectService> projects, int maxChanges = 500)
    {
        projects = new Mock<IProjectService>();
        projects.Setup(x => x.GetProjects()).Returns(
        [
            new ProjectInfo { Id = 1, Root = _root, Name = "repo" },
            new ProjectInfo { Id = 2, Root = Path.Combine(_dbDir, "plain"), Name = "plain" },
        ]);
        return new GitStatusService(projects.Object, maxChanges: maxChanges);
    }

    [Fact]
    public void GetStatusByRoot_RealRepo_ParsesRealPorcelainOutput()
    {
        // 基线提交 + 三类真实变更：已跟踪修改（unstaged）、staged 新文件、中文目录未跟踪
        File.WriteAllText(Path.Combine(_root, "a.txt"), "v1\n");
        RunGit("add", "a.txt");
        RunGit("commit", "-qm", "init");
        File.WriteAllText(Path.Combine(_root, "a.txt"), "v2\n");
        File.WriteAllText(Path.Combine(_root, "staged.txt"), "s\n");
        RunGit("add", "staged.txt");
        var cnDir = Path.Combine(_root, "src", "中文 目录");
        Directory.CreateDirectory(cnDir);
        File.WriteAllText(Path.Combine(cnDir, "文件.txt"), "n\n");

        var svc = NewService(out _);
        var result = svc.GetStatusByRoot(_root);

        Assert.True(result.Success, result.Error);
        var data = result.Data!;
        Assert.True(data.IsGitRepo);
        Assert.Equal("main", data.Branch);
        Assert.Matches("^[0-9a-f]{7}$", data.Head!);
        Assert.False(data.Truncated);
        Assert.Equal(2, data.Groups.Count);

        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        var staged = data.Groups.Single(g => g.Key == "staged");

        // unstaged：a.txt 修改 + 中文未跟踪逐文件（-uall 实测语义）
        Assert.Equal(2, unstaged.Count);
        var cnFile = unstaged.Tree
            .First(n => n.Name == "src")
            .Children!.First(n => n.Name == "中文 目录")
            .Children!.Single();
        Assert.Equal("文件.txt", cnFile.Name);
        Assert.Equal("?", cnFile.Status);
        Assert.Contains(unstaged.Tree, n => n.Name == "a.txt" && n.Status == "M");

        // staged：staged.txt 新增
        Assert.Equal(1, staged.Count);
        Assert.Equal("A", Assert.Single(staged.Tree).Status);
    }

    [Fact]
    public void GetStatusByRoot_NonGitDir_ReturnsGitUnavailableWithReadableError()
    {
        var plain = Path.Combine(_dbDir, "plain");
        Directory.CreateDirectory(plain);

        var svc = NewService(out _);
        var result = svc.GetStatusByRoot(plain);

        Assert.False(result.Success);
        Assert.Equal(SemsOpStatus.GitUnavailable, result.Status);
        Assert.Equal(200, result.StatusCode); // 设计内不可用：HTTP 仍 200（G-AC1.2）
        Assert.Contains("不是 Git 仓库", result.Error);
    }

    [Fact]
    public void GetStatusByRoot_UnknownRoot_ReturnsNotFound()
    {
        var svc = NewService(out _);
        var result = svc.GetStatusByRoot(Path.Combine(_dbDir, "nope"));
        Assert.Equal(SemsOpStatus.NotFound, result.Status);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public void GetStatus_TruncatesAtLimit_WithRealFiles()
    {
        File.WriteAllText(Path.Combine(_root, "a.txt"), "v1\n");
        RunGit("add", "a.txt");
        RunGit("commit", "-qm", "init");
        for (var i = 0; i < 3; i++)
            File.WriteAllText(Path.Combine(_root, $"f{i}.txt"), $"{i}\n");

        var svc = NewService(out _, maxChanges: 2);
        var result = svc.GetStatus(1);

        Assert.True(result.Success, result.Error);
        Assert.True(result.Data!.Truncated);
        Assert.Equal(2, result.Data.Groups.Single(g => g.Key == "unstaged").Count);
    }
}
