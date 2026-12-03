using System.Text.Json;

namespace ForgeSelf.Api.Plugins.AgentHub.Services;

/// <summary>持久化 JSON 的长度保护：截断内容，不截断 JSON 语法。</summary>
internal static class AgentJsonPayloadTruncation
{
    /// <summary>超长 JSON 包装为带前缀与原始长度的合法对象；非 JSON 文本保持历史纯文本截断语义。</summary>
    public static (String Payload, Boolean Truncated) Truncate(
        String? raw,
        Int32 maxLength,
        Int32? originalLength = null)
    {
        if (String.IsNullOrEmpty(raw) || raw.Length <= maxLength) return (raw!, false);
        if (!IsValidJson(raw)) return (raw[..maxLength], true);

        var sourceLength = originalLength ?? raw.Length;
        var payload = TruncateWithPrefix(raw, maxLength,
            prefix => JsonSerializer.Serialize(new
            {
                text = prefix,
                truncated = true,
                originalLength = sourceLength
            }));
        return (payload, true);
    }

    /// <summary>产物 JSON 保持数组形状，超限时用一条 Meta 截断标记替代，避免消费侧解析失败。</summary>
    public static String TruncateArray(String raw, Int32 maxLength)
    {
        if (raw.Length <= maxLength) return raw;
        return TruncateWithPrefix(raw, maxLength,
            prefix => JsonSerializer.Serialize(new[]
            {
                new
                {
                    type = "Meta",
                    tool = (String?)null,
                    text = prefix,
                    truncated = true,
                    originalLength = raw.Length
                }
            }));
    }

    private static String TruncateWithPrefix(String raw, Int32 maxLength, Func<String, String> serialize)
    {
        // JSON 转义会让前缀的序列化长度大于原字符数；二分查找最长可容纳前缀。
        var low = 0;
        var high = Math.Min(raw.Length, maxLength);
        var best = serialize(String.Empty);
        while (low <= high)
        {
            var mid = low + (high - low) / 2;
            var candidate = serialize(mid == 0 ? String.Empty : raw[..mid]);
            if (candidate.Length <= maxLength)
            {
                best = candidate;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }
        return best;
    }

    private static Boolean IsValidJson(String raw)
    {
        try
        {
            using var _ = JsonDocument.Parse(raw);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
