using ForgeSelf.Api.Plugins.Sems.Services;
using Xunit;

namespace ForgeSelf.Api.Plugins.Sems.Tests;

/// <summary>
/// GitErrorSanitizer 测试（S10 安全缺陷：stderr 回显脱敏）：
/// 远端 URL 内嵌凭据、本机绝对路径都不得进响应体 / 界面；
/// 分类表新增「网络不可达」类且该类不带原始 stderr。
/// </summary>
public class GitErrorSanitizerTests
{
    // ---------- 脱敏规则 ----------

    [Fact]
    public void Sanitize_UrlWithEmbeddedCredentials_RemovesWholeUserInfo()
    {
        // 远端 URL 内嵌 user:token → userinfo 整段遮掉（不只遮密码），host 保留可读
        var text = "fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/': The requested URL returned error: 403";
        var safe = GitErrorSanitizer.Sanitize(text);

        Assert.DoesNotContain("demo-token-placeholder", safe);
        Assert.DoesNotContain("demo-user", safe);
        Assert.DoesNotContain("demo-user:", safe);
        Assert.Contains("://***@github.com/org/repo.git/", safe);
    }

    [Fact]
    public void Sanitize_MultipleCredentials_AllRemoved()
    {
        var safe = GitErrorSanitizer.Sanitize(
            "fatal: unable to access 'https://u1:demo-token-placeholder@host-a/x.git' and 'https://u2:demo-token-placeholder2@host-b/y.git'");
        Assert.DoesNotContain("demo-token-placeholder", safe);
        Assert.DoesNotContain("demo-token-placeholder2", safe);
        Assert.Equal(2, safe.Split("://***@").Length - 1);
    }

    [Fact]
    public void Sanitize_AbsoluteWindowsPath_ReplacedWithPlaceholder()
    {
        // 本机绝对路径（盘符 + 用户目录）不得外泄（运行时拼接构造，避免源码触发提交卫生静态规则）
        var sampleWinPath = string.Join('\\', "C:", "Users", "somebody", "project", ".git", "refs", "heads", "main");
        var safe = GitErrorSanitizer.Sanitize($"error: cannot lock ref '{sampleWinPath}'");

        Assert.DoesNotContain(string.Join('\\', "C:", "Users"), safe);
        Assert.DoesNotContain("somebody", safe);
        Assert.Contains(GitErrorSanitizer.PathPlaceholder, safe);
    }

    [Fact]
    public void Sanitize_AbsolutePosixAndMsysPath_ReplacedWithPlaceholder()
    {
        var posixPath = string.Concat("/", "home", "/somebody/project/.git");
        var posix = GitErrorSanitizer.Sanitize($"warning: could not open directory '{posixPath}'");
        Assert.DoesNotContain("somebody", posix);
        Assert.Contains(GitErrorSanitizer.PathPlaceholder, posix);

        var msysPath = string.Concat("/c/", "Users", "/somebody/project");
        var msys = GitErrorSanitizer.Sanitize($"warning: could not open directory '{msysPath}'");
        Assert.DoesNotContain("somebody", msys);
        Assert.Contains(GitErrorSanitizer.PathPlaceholder, msys);
    }

    [Fact]
    public void Sanitize_PlainMessage_NotDamaged()
    {
        // 普通信息（无凭据无路径）不被误伤，内容仍可读
        const string text = "fatal: The current branch main has no upstream branch.";
        Assert.Equal(text, GitErrorSanitizer.Sanitize(text));

        const string url = "remote: https://github.com/org/repo.git";
        Assert.Equal(url, GitErrorSanitizer.Sanitize(url));
    }

    [Fact]
    public void Sanitize_NullOrEmpty_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, GitErrorSanitizer.Sanitize(null));
        Assert.Equal(string.Empty, GitErrorSanitizer.Sanitize(string.Empty));
    }

    [Fact]
    public void Sanitize_IsIdempotent()
    {
        var once = GitErrorSanitizer.Sanitize("fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/'");
        Assert.Equal(once, GitErrorSanitizer.Sanitize(once));
    }

    // ---------- 首行与兜底文案 ----------

    [Fact]
    public void FirstLine_TakesOnlyFirstLine()
    {
        Assert.Equal("fatal: boom", GitErrorSanitizer.FirstLine("fatal: boom\nsecond line\nthird"));
        Assert.Equal(string.Empty, GitErrorSanitizer.FirstLine(null));
        Assert.Equal(string.Empty, GitErrorSanitizer.FirstLine("   "));
    }

    [Fact]
    public void FallbackMessage_KeepsExitCodeAndSanitizesFirstLine()
    {
        var msg = GitErrorSanitizer.FallbackMessage("fetch", 128,
            "fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/'\nfatal: could not read from remote repository");

        Assert.Contains("退出码 128", msg);
        Assert.Contains("fetch", msg);
        Assert.DoesNotContain("demo-token-placeholder", msg);
        Assert.DoesNotContain("demo-user", msg);
        // 只回首行，不整段回显
        Assert.DoesNotContain("could not read from remote repository", msg);
    }

    [Fact]
    public void FallbackMessage_WithoutExitCode_OmitsExitSegment()
    {
        var msg = GitErrorSanitizer.FallbackMessage("push", null, "fatal: something brand new");
        Assert.Contains("push", msg);
        Assert.Contains("something brand new", msg);
        Assert.DoesNotContain("退出码", msg);
    }

    [Fact]
    public void FallbackMessage_EmptyStderr_UsesUnknownError()
    {
        var msg = GitErrorSanitizer.FallbackMessage("pull", 1, null);
        Assert.Contains(GitErrorSanitizer.UnknownError, msg);
    }

    // ---------- 分类表：网络不可达类（不带原始 stderr） ----------

    [Theory]
    [InlineData("fatal: unable to access 'https://demo-user:demo-token-placeholder@github.com/org/repo.git/': The requested URL returned error: 403")]
    [InlineData("fatal: Could not read from remote repository.")]
    public void Classify_NetworkUnreachable_ReturnsCategoryTextWithoutRawStderr(string stderr)
    {
        var (status, message) = GitRemoteErrors.Classify("fetch", stderr, 128);

        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Equal(GitRemoteErrors.NetworkUnreachableMessage, message);
        // 该类文案不得携带原始 stderr（远端 URL 常内嵌凭据）
        Assert.DoesNotContain("demo-token-placeholder", message);
        Assert.DoesNotContain("github.com", message);
    }

    [Fact]
    public void Classify_UnknownStderr_FallbackHasNoCredential()
    {
        // 未命中分类表 → 兜底：退出码 + 经脱敏的首行
        var (status, message) = GitRemoteErrors.Classify("fetch",
            "fatal: unexpected failure https://demo-user:demo-token-placeholder@github.com/org/repo.git", 128);

        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Contains("退出码 128", message);
        Assert.DoesNotContain("demo-token-placeholder", message);
        Assert.DoesNotContain("demo-user", message);
    }

    [Fact]
    public void Classify_BranchFallbackHasNoLocalPath()
    {
        // 分支服务兜底同样脱敏（本机绝对路径不得外泄）
        var sampleWinPath = string.Join('\\', "C:", "Users", "somebody", "project", ".git", "refs", "heads", "main");
        var (status, message) = GitBranchErrors.Classify("切换分支",
            $"error: cannot lock ref '{sampleWinPath}'", 128);

        Assert.Equal(SemsOpStatus.GitUnavailable, status);
        Assert.Contains("退出码 128", message);
        Assert.DoesNotContain("somebody", message);
        Assert.Contains(GitErrorSanitizer.PathPlaceholder, message);
    }

    [Fact]
    public void Classify_BranchFallbackWithoutExitCode_StillSanitized()
    {
        var posixPath = string.Concat("/", "home", "/somebody/project");
        var (_, message) = GitBranchErrors.Classify("列出分支", $"fatal: bad path {posixPath}");
        Assert.DoesNotContain("somebody", message);
    }
}
