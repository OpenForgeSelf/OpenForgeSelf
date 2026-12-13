using System.Text.RegularExpressions;

namespace ForgeSelf.Api.Plugins.Sems.Services;

/// <summary>
/// git stderr 脱敏（单一实现点，S10 安全缺陷）：远端 URL 内嵌凭据
/// （<c>https://user:token@host/x.git</c>）与本机绝对路径不得进响应体 / 界面 / 日志。
/// 纯函数、无副作用：GitRemoteService 与 GitBranchService 共用，单测直锁。
/// </summary>
public static class GitErrorSanitizer
{
    /// <summary>URL 凭据段占位：userinfo 整段替换（不只遮密码）。</summary>
    public const string CredentialPlaceholder = "***";

    /// <summary>本机绝对路径占位（避免泄漏盘符与用户名）。</summary>
    public const string PathPlaceholder = "<项目根>";

    /// <summary>stderr 为空时的兜底文案。</summary>
    public const string UnknownError = "未知错误";

    /// <summary>
    /// URL 内嵌凭据：<c>scheme://&lt;userinfo&gt;@</c> → <c>scheme://***@</c>。
    /// userinfo 整段（user:password）替换，不只遮密码。
    /// </summary>
    private static readonly Regex UrlUserInfo = new(@"(?<=://)[^\s/@'""<>]+@", RegexOptions.Compiled);

    /// <summary>
    /// Windows 盘符绝对路径（如 &lt;盘符&gt;:\&lt;路径&gt;）。
    /// 前一个字符非字母数字下划线，避免命中 URL 里的 <c>https://</c> 这类 scheme 尾巴。
    /// </summary>
    private static readonly Regex WindowsDrivePath = new(@"(?<![A-Za-z0-9_])[A-Za-z]:[\\/][^\r\n'""<>]*", RegexOptions.Compiled);

    /// <summary>UNC 路径（双反斜杠主机名开头）。</summary>
    private static readonly Regex UncPath = new(@"(?<![A-Za-z0-9_\\])\\\\[^\r\n'""<>]*", RegexOptions.Compiled);

    /// <summary>
    /// POSIX / MSYS 绝对路径（斜杠起始的多段系统目录）。
    /// 前一个字符非字母数字下划线与 <c>:/</c>，避免命中 URL 的路径段。
    /// </summary>
    private static readonly Regex PosixPath = new(@"(?<![A-Za-z0-9_:/\\])/(?:[^\s/""'<>\\]+/)+[^\r\n'""<>]*", RegexOptions.Compiled);

    /// <summary>
    /// 脱敏一段文本：URL 内嵌凭据 → <c>***@</c>；本机绝对路径 → <c>&lt;项目根&gt;</c>；其余原样保留（不误伤普通信息）。
    /// </summary>
    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var s = UrlUserInfo.Replace(text, CredentialPlaceholder + "@");
        s = WindowsDrivePath.Replace(s, PathPlaceholder);
        s = UncPath.Replace(s, PathPlaceholder);
        s = PosixPath.Replace(s, PathPlaceholder);
        return s;
    }

    /// <summary>取 stderr 首行（多行 stderr 只回一行，避免整段外泄）。</summary>
    public static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var idx = text.IndexOf('\n');
        var line = idx >= 0 ? text[..idx] : text;
        return line.Trim();
    }

    /// <summary>
    /// 兜底文案：<c>git {op} 执行失败（退出码 {exit}）：{脱敏首行}</c>。
    /// 退出码缺失时省略括号段；stderr 为空时用「未知错误」。
    /// </summary>
    public static string FallbackMessage(string operation, int? exitCode, string? stderr)
    {
        var safe = Sanitize(FirstLine(stderr));
        if (safe.Length == 0) safe = UnknownError;
        var exit = exitCode.HasValue ? $"（退出码 {exitCode.Value}）" : string.Empty;
        return $"git {operation} 执行失败{exit}：{safe}";
    }
}
