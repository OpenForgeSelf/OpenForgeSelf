using System.Text.Json;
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

    // ---------- 深目录折叠（2026-12-10 线上 bug：≥14 段路径击穿宿主出参序列化上限） ----------
    // 上限来源：ASP.NET Core MVC 的 MvcJsonOptions.JsonSerializerOptions.MaxDepth 默认 32，
    // **不是** System.Text.Json 库默认（库侧 MaxDepth=0 → 生效 64）——实测依据见下方 MvcEnvelopeOptions 注释。

    private const string Header = "# branch.oid 1234567890abcdef\n# branch.head main";

    [Fact]
    public void BuildTree_PathAtExactlyMaxDepth_FullNestingNotCollapsed()
    {
        // 恰好 12 段（= MaxTreeDepth）不折叠，完整建树
        var p12 = "a/b/c/d/e/f/g/h/i/j/k/l";
        var data = Parse(Header + "\0? " + p12 + "\0");
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        var n = Assert.Single(unstaged.Tree);
        for (var i = 1; i < 12; i++)
        {
            Assert.Equal("dir", n.Type);
            n = Assert.Single(n.Children!);
        }
        Assert.Equal("file", n.Type);
        Assert.Equal("l", n.Name);
        Assert.Equal(p12, n.Path);
    }

    [Fact]
    public void BuildTree_PathBeyondMaxDepth_FoldsAtMaxDepthDir()
    {
        // 复刻线上毒数据形状：IOC_API Tools/dotnet-counters/.store/** 深层 untracked（14 段）
        var deep = "a/b/c/d/e/f/g/h/i/j/k/l/m/n.txt";
        var data = Parse(Header + "\0? " + deep + "\0");
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        // 前 12 段正常建树
        var n = Assert.Single(unstaged.Tree);
        for (var i = 1; i < 12; i++)
        {
            Assert.Equal("dir", n.Type);
            n = Assert.Single(n.Children!);
        }
        // 第 12 层目录标记 folded：深层子目录不返回（2026-12-10 拍板：用户不会看这么深）
        Assert.Equal("dir", n.Type);
        Assert.True(n.Folded);
        Assert.Equal(1, n.FoldedCount);
        Assert.Equal(1, n.Count);  // 折叠条目计入 count
        Assert.Null(n.Children);   // 深层子目录不返回
        Assert.Null(n.Status);     // 折叠条目的状态不落目录节点（不当假文件）
    }

    [Fact]
    public void BuildTree_DeepFolded_NodeCountStillAggregates()
    {
        // 两个同点折叠的深层条目 + 一个浅层文件：折叠不影响目录 count 聚合（G-AC3.1）
        var data = Parse(Header + "\0" +
            "? a/b/c/d/e/f/g/h/i/j/k/l/m/x.ts\0" +
            "? a/b/c/d/e/f/g/h/i/j/k/l/m/y.ts\0" +
            "? top.txt\0");
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        Assert.Equal(3, unstaged.Count); // 组 count 来自条目数，与树折叠无关
        var top = unstaged.Tree.Single(t => t.Name == "top.txt");
        Assert.Equal("file", top.Type);
        var dir = unstaged.Tree.Single(t => t.Name == "a");
        Assert.Equal(2, dir.Count); // 折叠条目计入祖先目录 count
        // 下钻到第 12 层：目录折叠，深层条目数由 foldedCount 说明
        var n = dir;
        for (var i = 1; i < 12; i++) n = Assert.Single(n.Children!);
        Assert.True(n.Folded);
        Assert.Equal(2, n.FoldedCount);
        Assert.Null(n.Children);
    }

    [Fact]
    public void BuildTree_FoldedDir_CoexistsWithShallowFileLeaf()
    {
        // 第 11 层目录下：折叠目录（深层 14 段）与 12 段文件叶共存，count 与排序不受影响
        var data = Parse(Header + "\0" +
            "? a/b/c/d/e/f/g/h/i/j/k/l/m/n.txt\0" + // 14 段 → l 折叠
            "? a/b/c/d/e/f/g/h/i/j/k/z.txt\0");     // 12 段 → k 下文件叶
        var unstaged = data.Groups.Single(g => g.Key == "unstaged");
        var k = unstaged.Tree.Single(t => t.Name == "a");
        for (var i = 1; i < 11; i++) k = Assert.Single(k.Children!);
        // k 的子节点：文件叶 z.txt 与折叠目录 l，按 Ordinal 排序
        Assert.Equal(["l", "z.txt"], k.Children!.Select(c => c.Name));
        var l = k.Children![0];
        Assert.Equal("dir", l.Type);
        Assert.True(l.Folded);
        Assert.Equal(1, l.FoldedCount);
        Assert.Equal(2, k.Count); // 1 折叠条目 + 1 浅文件叶
    }

    // ---------- 出参序列化上限守卫（2026-12-12 S11：修「假阳性、永远绿」的折叠守卫） ----------

    /// <summary>
    /// 宿主出参序列化的**生效**深度上限 = 32。
    /// <para>
    /// 来源：ASP.NET Core MVC 的 <c>MvcJsonOptions.JsonSerializerOptions.MaxDepth</c> 默认值，
    /// **不是** System.Text.Json 库默认（库侧 <c>MaxDepth</c> 默认 0 → 生效 64）。
    /// 宿主 <c>ForgeSelf.Api/AppBuilder.cs</c> 的 <c>AddJsonOptions</c> 只改了 Encoder、未改 MaxDepth。
    /// </para>
    /// <para>
    /// 实测依据（隔离探针 <c>.temp/s12-depthprobe/run.log</c>，本机 .NET 10.0.12 读数）：
    /// 反射读数 <c>Microsoft.AspNetCore.Mvc.JsonOptions.JsonSerializerOptions.MaxDepth = 32</c>；
    /// 同一包络形状下 MVC 选项与显式 <c>MaxDepth=32</c> 读数**完全一致**
    /// （最大成功树层级 13、首个失败树层级 14）；库侧默认选项读数为
    /// 最大成功树层级 29、首个失败树层级 30 → **14/15 段深路径都不抛错**，
    /// 这正是此前那条「反模式回归」用裸 <c>JsonSerializer.Serialize</c> 写法**永远绿、锁不住根因**的原因。
    /// </para>
    /// </summary>
    private static readonly JsonSerializerOptions MvcEnvelopeOptions = new() { MaxDepth = 32 };

    /// <summary>
    /// 反模式形状的树层数：未折叠的深树占 JSON 深度 2k+4、其标量属性落在 2k+5。
    /// 14 层 → 标量属性落在 33 &gt; 32 → 在 MVC 生效上限下**必抛** JsonException；
    /// 同时 14 层远低于库侧上限 64 → 一旦把上限写回 64/裸序列化，本守卫立刻红（证明它不是假阳性）。
    /// </summary>
    private const int UnfoldedAntipatternLevels = 14;

    /// <summary>
    /// 构造「未折叠」的深树（反模式形状）：节点 1 = 顶层目录，节点 k+1 = 节点 k 的唯一子节点，
    /// 末节点为文件叶。形状与生产 DTO（<see cref="GitTreeNode"/> / <see cref="GitStatusGroup"/> /
    /// <see cref="GitStatusData"/>）一致，故 JSON 深度与真实出参一致。
    /// </summary>
    private static GitStatusData BuildUnfoldedTree(int nodeLevels)
    {
        GitTreeNode node = new() { Type = "file", Name = "leaf.txt", Path = "leaf.txt", Status = "?" };
        for (var k = nodeLevels; k >= 2; k--)
        {
            node = new GitTreeNode
            {
                Type = "dir",
                Name = "d" + (k - 1),
                Path = "d" + (k - 1),
                Count = 1,
                Children = [node],
            };
        }

        return new GitStatusData
        {
            IsGitRepo = true,
            Branch = "main",
            Head = "1234567",
            Groups =
            [
                new GitStatusGroup { Key = "unstaged", Label = "更改", Count = 1, Tree = [node] },
            ],
        };
    }

    [Fact]
    public void Parse_DeepPaths_HttpEnvelope_SerializesWithinMvcMaxDepth32()
    {
        // 折叠后的树在宿主 MVC 生效上限 32 下必须序列化成功：
        // 修复前（不折叠）14 段路径的树占 JSON 深度 32、其标量属性落在 33 → 序列化中途抛 JsonException，
        // 此时响应头已发出、连接被掐 → 前端拿到半截 JSON。
        // 本用例即「折叠不可回退」的守卫：一旦去掉折叠，序列化在此抛错 → 用例红。
        var deep14 = "a/b/c/d/e/f/g/h/i/j/k/l/m/n.txt";
        var deep15 = deep14 + "/o.ts";
        var data = Parse(Header + "\0? " + deep14 + "\0? " + deep15 + "\0");

        var json = JsonSerializer.Serialize(new { success = true, data }, MvcEnvelopeOptions);

        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("success").GetBoolean());

        // 折叠确实发生：下钻到第 12 层应是 folded 目录（否则说明折叠回退，本用例的守卫已失效）
        var node = doc.RootElement.GetProperty("data").GetProperty("groups")[0].GetProperty("tree")[0];
        for (var i = 1; i < 12; i++) node = node.GetProperty("children")[0];
        Assert.True(node.GetProperty("folded").GetBoolean());
    }

    [Fact]
    public void Unfolded_DeepTree_ExceedsMvcMaxDepth32_Throws_JsonException()
    {
        // 反模式守卫（2026-12-12 S11 修「假阳性」）：此前本用例用裸 JsonSerializer.Serialize
        // （库侧生效上限 64）→ 14/15 段深路径**都不抛错** → 守卫永远绿、锁不住根因。
        // 现按宿主 MVC 的生效上限 32 复刻「未折叠」的深树：未折叠的 14 层树占 JSON 深度 32、
        // 其标量属性落在 33 > 32 → **必抛** JsonException。
        // 反证：把上限写回 64（或改回裸序列化）→ 14 层树不再抛错 → 本用例立刻红。
        var unfolded = BuildUnfoldedTree(UnfoldedAntipatternLevels);

        var ex = Assert.Throws<JsonException>(
            () => JsonSerializer.Serialize(new { success = true, data = unfolded }, MvcEnvelopeOptions));
        Assert.Contains("depth", ex.Message, StringComparison.OrdinalIgnoreCase);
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
