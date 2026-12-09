using ForgeSelf.Api.Plugins.Sems.Services;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// Git 面板解析器单测（需求 03-git-panel，直接喂 porcelain v2 -z 原文，不依赖 git 可执行文件）。
/// AC 落点：G-AC1.1 恰两组、G-AC2.1 中文/空格路径、G-AC2.2 同文件两组各现一次、G-AC2.3 重命名、
/// G-AC2.5 空仓库、G-AC3.1 目录 count、G-AC9.4 截断 500。
/// </summary>
public class GitStatusParserTests
{
    private static GitStatusData Parse(string raw, int maxChanges = 500) => GitStatusParser.Parse(raw, maxChanges);

    private static string Joined(params string[] records) => string.Join('\0', records) + "\0";

    // ---------- G-AC1.1 恰两组 ----------

    [Fact]
    public void Parse_AlwaysReturns_ExactlyTwoGroups_InFixedOrder()
    {
        var data = Parse(Joined("# branch.oid 1234567890abcdef", "# branch.head main"));
        Assert.Equal(2, data.Groups.Count);
        Assert.Equal(["unstaged", "staged"], data.Groups.Select(g => g.Key));
        Assert.Equal(["更改", "暂存的更改"], data.Groups.Select(g => g.Label));
        Assert.True(data.IsGitRepo);
        Assert.Equal("main", data.Branch);
        Assert.Equal("1234567", data.Head);
        Assert.False(data.Truncated);
    }

    // ---------- G-AC2.1 中文 / 空格路径 ----------

    [Fact]
    public void Parse_UntrackedChinesePath_KeptVerbatim_InUnstagedGroup()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? 中文 目录/文件.txt"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, unstaged.Count);
        var leaf = Assert.Single(unstaged.Tree);
        Assert.Equal("中文 目录", leaf.Name);
        Assert.Equal("文件.txt", Assert.Single(leaf.Children!).Name);
        Assert.Equal("?", leaf.Children![0].Status);
    }

    [Fact]
    public void Parse_PathWithSpaces_LastFieldIsFullPath()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "1 .M N... 100644 100644 100644 abc def docs/my note.md"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        var leaf = Assert.Single(unstaged.Tree);
        Assert.Equal("docs", leaf.Name);
        Assert.Equal("my note.md", Assert.Single(leaf.Children!).Name);
    }

    // ---------- G-AC2.2 同一路径两组各出现一次 ----------

    [Fact]
    public void Parse_ModifiedInBothIndexAndWorktree_AppearsOncePerGroup()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "1 MM N... 100644 100644 100644 abc def src/App.ts"));
        var staged = data.Groups.Single(g => g.Key == "staged");
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, staged.Count);
        Assert.Equal(1, unstaged.Count);
        var stagedLeaf = staged.Tree[0].Children![0];
        Assert.Equal("M", stagedLeaf.Status);
        var unstagedLeaf = unstaged.Tree[0].Children![0];
        Assert.Equal("M", unstagedLeaf.Status);
    }

    // ---------- G-FR4 归组语义 ----------

    [Fact]
    public void Parse_UntrackedGoesTo_UnstagedGroup()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? new.txt"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, unstaged.Count);
        Assert.Equal(0, data.Groups.Single(g => g.Key == "staged").Count);
    }

    [Fact]
    public void Parse_UnmergedGoesTo_UnstagedGroup_WithStatusU()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "u AA N... 000000 000000 000000 000000 000 000 000 conflict.txt"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, unstaged.Count);
        Assert.Equal("U", Assert.Single(unstaged.Tree).Status);
    }

    [Fact]
    public void Parse_WorktreeOnlyChange_GoesToUnstaged_WithYBitCode()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "1 .M N... 100644 100644 100644 abc def a.txt"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, unstaged.Count);
        Assert.Equal(0, data.Groups.Single(g => g.Key == "staged").Count);
        Assert.Equal("M", Assert.Single(unstaged.Tree).Status);
    }

    // ---------- G-AC2.3 重命名 ----------

    [Fact]
    public void Parse_RenameRecord_ConsumesOrigPath_AndSetsOldPath()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "2 R. N... 100644 100644 100644 abc def R100 new-name.ts",
            "old-name.ts"));
        var staged = data.Groups.Single(g => g.Key == "staged");
        Assert.Equal(1, staged.Count);
        var leaf = Assert.Single(staged.Tree);
        Assert.Equal("new-name.ts", leaf.Name);
        Assert.Equal("R", leaf.Status);
        Assert.Equal("old-name.ts", leaf.OldPath);
        // origPath 段不能被误当成下一条记录
        Assert.Equal(0, data.Groups.Single(g => g.Key == "unstaged").Count);
    }

    // ---------- G-AC2.5 空仓库 / 无变更 ----------

    [Fact]
    public void Parse_CleanRepo_TwoEmptyGroups()
    {
        var data = Parse(Joined("# branch.oid 1234567890abcdef", "# branch.head main"));
        Assert.All(data.Groups, g =>
        {
            Assert.Equal(0, g.Count);
            Assert.Empty(g.Tree);
        });
    }

    [Fact]
    public void Parse_UnbornHead_HeadIsNull_BranchKept()
    {
        var data = Parse(Joined("# branch.oid (initial)", "# branch.head main"));
        Assert.Null(data.Head);
        Assert.Equal("main", data.Branch);
    }

    [Fact]
    public void Parse_DetachedHead_BranchIsNull()
    {
        var data = Parse(Joined("# branch.oid 1234567890abcdef", "# branch.head (detached)"));
        Assert.Null(data.Branch);
        Assert.Equal("1234567", data.Head);
    }

    // ---------- G-AC3.1 目录树与 count ----------

    [Fact]
    public void BuildTree_NestedFiles_DirectoryCountAggregates()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? a/b/c.ts",
            "? a/d.ts",
            "? e.ts"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        // 根层混排：a/ 与 e.ts，Ordinal 升序
        Assert.Equal(2, unstaged.Tree.Count);
        var dir = unstaged.Tree[0];
        Assert.Equal("a", dir.Name);
        Assert.Equal("dir", dir.Type);
        Assert.Equal(2, dir.Count); // a/b/c.ts + a/d.ts（G-AC3.1）
        var b = dir.Children![0];
        Assert.Equal("b", b.Name);
        Assert.Equal(1, b.Count);
        var dLeaf = dir.Children![1];
        Assert.Equal("d.ts", dLeaf.Name);
        Assert.Equal("?", dLeaf.Status);
        var file = unstaged.Tree[1];
        Assert.Equal("file", file.Type);
        Assert.Null(file.Count);
        Assert.Equal("e.ts", file.Name);
        Assert.Equal("?", file.Status);
    }

    [Fact]
    public void BuildTree_SameGroupDuplicatePath_Deduplicated()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? dup.txt"));
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(1, unstaged.Count); // 同组同路径去重，只出现一次
        Assert.Equal("dup.txt", Assert.Single(unstaged.Tree).Name);
    }

    // ---------- G-AC9.4 截断 ----------

    [Fact]
    public void Parse_ExceedingMaxChanges_TruncatesAndFlags()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? a.txt", "? b.txt", "? c.txt"), maxChanges: 2);
        Assert.True(data.Truncated);
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(2, unstaged.Count);
        Assert.Equal(["a.txt", "b.txt"], unstaged.Tree.Select(n => n.Name));
    }

    [Fact]
    public void Parse_AtExactlyMaxChanges_NoTruncation()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "? a.txt", "? b.txt"), maxChanges: 2);
        Assert.False(data.Truncated);
    }

    // ---------- G-AC2.4 文案 ----------

    [Fact]
    public void Describe_NotARepo_ProducesReadableChinese()
    {
        var msg = GitStatusText.Describe("not-a-repo", "fatal: not a git repository");
        Assert.Contains("不是 Git 仓库", msg);
        Assert.Contains("git init", msg);
    }

    [Fact]
    public void Describe_GitError_AppendsDetail()
    {
        var msg = GitStatusText.Describe("git-error", "fatal: bad object");
        Assert.StartsWith("git status 执行失败：", msg);
        Assert.Contains("bad object", msg);
    }

    [Fact]
    public void ClassifyGitError_NotARepo_DetectedFromStderr()
    {
        Assert.Equal("not-a-repo", GitStatusText.ClassifyGitError("fatal: not a git repository (or any of the parent directories): .git"));
        Assert.Equal("git-error", GitStatusText.ClassifyGitError("fatal: something else"));
        Assert.Equal("git-error", GitStatusText.ClassifyGitError(null));
    }

    [Fact]
    public void GitMissingMessage_IsTheFixedText()
    {
        // G-AC9.1 硬性文案
        Assert.Equal("未检测到 git，请安装后重试", GitStatusText.GitMissingMessage);
    }

    // ---------- 需求 05-git-remote：branch.upstream / branch.ab 头解析 ----------

    [Fact]
    public void Parse_BranchAbHeader_MapsUpstreamAheadBehind()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "# branch.upstream origin/main",
            "# branch.ab +2 -3"));
        Assert.Equal("origin/main", data.Upstream);
        Assert.Equal(2, data.Ahead);
        Assert.Equal(3, data.Behind);
    }

    [Fact]
    public void Parse_NoUpstream_RemoteFieldsStayNull()
    {
        // 未设置上游时 porcelain 不输出 branch.upstream / branch.ab，契约字段保持 null（前端据此隐藏 ↑↓）
        var data = Parse(Joined("# branch.oid 1234567890abcdef", "# branch.head main"));
        Assert.Null(data.Upstream);
        Assert.Null(data.Ahead);
        Assert.Null(data.Behind);
    }

    [Fact]
    public void Parse_DetachedHead_BranchAndUpstreamNull()
    {
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head (detached)"));
        Assert.Null(data.Branch);
        Assert.Null(data.Upstream);
        Assert.Null(data.Ahead);
    }

    [Fact]
    public void Parse_EvenCounts_AheadZeroBehindZero()
    {
        // 与上游一致时 git 输出 +0 -0，ahead/behind 为 0（不是 null）
        var data = Parse(Joined(
            "# branch.oid 1234567890abcdef",
            "# branch.head main",
            "# branch.upstream origin/main",
            "# branch.ab +0 -0"));
        Assert.Equal(0, data.Ahead);
        Assert.Equal(0, data.Behind);
    }
}
