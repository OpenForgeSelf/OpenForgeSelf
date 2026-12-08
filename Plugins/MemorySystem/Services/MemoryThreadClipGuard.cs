using System.Text.RegularExpressions;

namespace ForgeSelf.Api.Plugins.MemorySystem.Services;

internal static class MemoryThreadClipGuard
{
    public const int MaxExcerptLength = 2000;

    private static readonly Regex SecretPatterns =
        new(@"(password|passwd|token|api[_-]?key|secret|私钥|Bearer\s+)\s*[=:]\s*\S+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string SanitizeAndTruncate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var s = SecretPatterns.Replace(text, "$1=****");
        s = s.Replace("-----BEGIN", "----[REDACTED]", StringComparison.OrdinalIgnoreCase);
        if (s.Length <= MaxExcerptLength) return s;
        return s[..MaxExcerptLength] + "…";
    }
}