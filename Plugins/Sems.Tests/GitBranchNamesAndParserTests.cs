using ForgeSelf.Api.Plugins.Sems.Services;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// 分支名纯校验 + for-each-ref 解析单测（需求 04-git-branches；不依赖 git 进程）。
/// </summary>
public class GitBranchNamesAndParserTests
{
    [Theory]
    [InlineData("main")]
    [InlineData("feature/login")]
    [InlineData("fix/中文-1.0")]
    [InlineData("release_2026")]
    [InlineData("v1.2.3")]
    public void Validate_LegalNames_ReturnNull(string name)
    {
        Assert.Null(GitBranchNames.Validate(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-rf")]              // 会被 git 当参数
    [InlineData("a b")]              // 含空格
    [InlineData("a\\b")]             // 反斜杠
    [InlineData("a~b")]
    [InlineData("a^b")]
    [InlineData("a:b")]
    [InlineData("a?b")]
    [InlineData("a*b")]
    [InlineData("a[b]")]
    [InlineData("a..b")]             // 连续点
    [InlineData("a@{b}")]
    [InlineData("/a")]
    [InlineData("a/")]
    [InlineData("a//b")]
    [InlineData("a.")]
    [InlineData("a.lock")]
    [InlineData(".hidden")]          // 段以 . 开头
    [InlineData("a/.hidden")]
    public void Validate_IllegalNames_ReturnChineseReason(string? name)
    {
        var error = GitBranchNames.Validate(name);
        Assert.NotNull(error);
        Assert.Contains("分支名", error);
    }

    [Fact]
    public void Validate_TooLong_ReturnsReason()
    {
        Assert.NotNull(GitBranchNames.Validate(new string('x', GitBranchNames.MaxLength + 1)));
    }

    [Fact]
    public void Parse_RealForEachRefOutput_MarksCurrentAndSorts()
    {
        // git for-each-ref 输出按字典序，这里故意乱序喂入，验证排序与 HEAD 标记
        // （%(HEAD) 为单字符 * 或空格，紧接 NUL）
        var raw = string.Join('\n',
            " \0develop\0" + new string('a', 40),
            "*\0main\0" + new string('b', 40),
            " \0feature/x\0" + new string('c', 40),
            "");

        var data = GitBranchListParser.Parse(raw);

        Assert.False(data.Detached);
        Assert.Equal(3, data.Branches.Count);
        Assert.Equal(["develop", "feature/x", "main"], data.Branches.Select(b => b.Name).ToArray());
        Assert.True(data.Branches.Single(b => b.Name == "main").Current);
        Assert.False(data.Branches.Single(b => b.Name == "develop").Current);
        // 短哈希截断到 7 位
        Assert.Equal("aaaaaaa", data.Branches.Single(b => b.Name == "develop").Head);
    }

    [Fact]
    public void Parse_EmptyRepo_ReturnsEmptyListNotDetached()
    {
        var data = GitBranchListParser.Parse(string.Empty);
        Assert.Empty(data.Branches);
        Assert.False(data.Detached);
    }

    [Fact]
    public void Parse_NoHeadStar_DetectsDetached()
    {
        var raw = string.Join('\n',
            " \0main\0" + new string('a', 40),
            " \0dev\0" + new string('b', 40),
            "");
        var data = GitBranchListParser.Parse(raw);
        Assert.True(data.Detached);
        Assert.Equal(2, data.Branches.Count);
    }
}

/// <summary>git stderr → (状态, 中文说明) 分类（纯函数）。</summary>
public class GitBranchErrorsTests
{
    [Fact]
    public void Classify_NotARepo_GitUnavailable()
    {
        var (status, message) = GitBranchErrors.Classify("切换分支",
            "fatal: not a git repository (or any of the parent directories): .git");
        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Contains("不是 Git 仓库", message);
    }

    [Fact]
    public void Classify_AlreadyExists_Conflict()
    {
        var (status, message) = GitBranchErrors.Classify("创建分支",
            "fatal: a branch named 'main' already exists");
        Assert.Equal(SemsOpStatus.Conflict, status);
        Assert.Contains("分支已存在", message);
    }

    [Fact]
    public void Classify_DeleteCurrent_ConflictWithSwitchHint()
    {
        var (status, message) = GitBranchErrors.Classify("删除分支",
            "error: Cannot delete branch 'main' checked out at './repo'");
        Assert.Equal(SemsOpStatus.Conflict, status);
        Assert.Contains("当前", message);
    }

    [Fact]
    public void Classify_NotFullyMerged_Conflict()
    {
        var (status, message) = GitBranchErrors.Classify("删除分支",
            "error: The branch 'dev' is not fully merged.");
        Assert.Equal(SemsOpStatus.Conflict, status);
        Assert.Contains("未合并", message);
    }

    [Fact]
    public void Classify_WouldBeOverwritten_Conflict()
    {
        var (status, message) = GitBranchErrors.Classify("切换分支",
            "error: Your local changes to the following files would be overwritten by checkout: a.txt");
        Assert.Equal(SemsOpStatus.Conflict, status);
        Assert.Contains("未提交改动", message);
    }

    [Fact]
    public void Classify_UnknownBranch_NotFound()
    {
        var (status, _) = GitBranchErrors.Classify("切换分支", "fatal: invalid reference: nope");
        Assert.Equal(SemsOpStatus.NotFound, status);
    }

    [Fact]
    public void Classify_LogUnknownRevision_NotFound()
    {
        // git log 对不存在分支的真实 stderr 措辞（2026-12-02 scratch 仓探测）
        var (status, _) = GitBranchErrors.Classify("读取提交历史",
            "fatal: ambiguous argument 'nope': unknown revision or path not in the working tree.");
        Assert.Equal(SemsOpStatus.NotFound, status);
    }

    [Fact]
    public void Classify_UnknownError_GitUnavailableWithDetail()
    {
        var (status, message) = GitBranchErrors.Classify("创建分支", "fatal: weird git failure");
        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Contains("weird git failure", message);
    }
}

/// <summary>GitCommitListParser 单测：git log --format=%h%x00%an%x00%aI%x00%s 解析 + take+1 探测 hasMore。</summary>
public class GitCommitListParserTests
{
    /// <summary>构造一条日志记录行（字段 NUL 分隔）。</summary>
    private static string Row(string sha, string author, string date, string subject) =>
        $"{sha}\0{author}\0{date}\0{subject}";

    [Fact]
    public void Parse_RealLogOutput_FieldsAndOrder()
    {
        var raw = string.Join('\n',
            Row("a1b2c3d", "张三", "2026-12-02T10:00:00+08:00", "feat: 页签化"),
            Row("9f8e7d6", "lily", "2026-12-01T18:30:00+08:00", "fix(sems): 修一个 bug"));

        var data = GitCommitListParser.Parse(raw, take: 50);

        Assert.False(data.HasMore);
        Assert.Equal(2, data.Commits.Count);
        Assert.Equal("a1b2c3d", data.Commits[0].Sha);
        Assert.Equal("张三", data.Commits[0].Author);
        Assert.Equal("2026-12-02T10:00:00+08:00", data.Commits[0].Date);
        Assert.Equal("feat: 页签化", data.Commits[0].Subject);
        Assert.Equal("fix(sems): 修一个 bug", data.Commits[1].Subject);
    }

    [Fact]
    public void Parse_ExactlyTakeRecords_NoPhantomMore()
    {
        var raw = string.Join('\n', Enumerable.Range(0, 50)
            .Select(i => Row($"sha{i}", "a", "2026-12-01T00:00:00+08:00", $"c{i}")));

        var data = GitCommitListParser.Parse(raw, take: 50);

        Assert.Equal(50, data.Commits.Count);
        Assert.False(data.HasMore);
    }

    [Fact]
    public void Parse_TakePlusOne_TruncatesAndFlagsMore()
    {
        var raw = string.Join('\n', Enumerable.Range(0, 51)
            .Select(i => Row($"sha{i}", "a", "2026-12-01T00:00:00+08:00", $"c{i}")));

        var data = GitCommitListParser.Parse(raw, take: 50);

        Assert.Equal(50, data.Commits.Count);
        Assert.True(data.HasMore);
    }

    [Fact]
    public void Parse_EmptyAndNull_ReturnsEmpty()
    {
        Assert.Empty(GitCommitListParser.Parse(null, 50).Commits);
        var d = GitCommitListParser.Parse(string.Empty, 50);
        Assert.Empty(d.Commits);
        Assert.False(d.HasMore);
    }

    [Fact]
    public void Parse_SubjectWithTabsAndUnicode_Preserved()
    {
        var raw = Row("abc1234", "by", "2026-01-01T00:00:00Z", "feat: 中文\ttab 与 :冒号: 都保留");
        var c = Assert.Single(GitCommitListParser.Parse(raw, 50).Commits);
        Assert.Equal("feat: 中文\ttab 与 :冒号: 都保留", c.Subject);
    }

    [Fact]
    public void Parse_MissingDateField_DateIsNull()
    {
        var raw = $"abc1234\0by\0\0empty date";
        var c = Assert.Single(GitCommitListParser.Parse(raw, 50).Commits);
        Assert.Null(c.Date);
    }

    [Fact]
    public void Parse_ShortRecordSkipped()
    {
        // 字段不足 4 列的残行跳过（防御异常 git 输出）
        var raw = "garbage-no-nul\n" + Row("abc1234", "by", "2026-01-01T00:00:00Z", "ok");
        var data = GitCommitListParser.Parse(raw, 50);
        Assert.Single(data.Commits);
        Assert.False(data.HasMore);
    }
}
