namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>
/// unknown tool 的「最相近注册名」计算（v2.10.0，面板 #100）：编辑距离（Levenshtein）top-1。
/// 与 <see cref="ToolSearchScorer"/>（打分检索）职责不同：score 检索服务「先搜索再调用」的发现流，
/// 本类只服务报错时的单个最相近建议——不进打分单源（t_20bc15cf D7 的单源边界是打分检索，不含编辑距离）。
/// </summary>
/// <remarks>
/// 距离取 <c>min(全名距离, 末段距离)</c>：外部工具候选是 <c>mcp.&lt;id&gt;.&lt;name&gt;</c> 全名，
/// 模型常见笔误是漏前缀（面板实例：裸 <c>stardust_node_detail</c> → 应提示 <c>mcp.stardust.stardust_node_detail</c>，
/// 全名距离 13 会被阈值拦掉，末段距离 0 才是真实相似度）。
/// 阈值 <c>clamp(min(len)/2, 2, 8)</c>：下限 2 保住短名互拍（x↔y），上限 8 防长名滥配（20+ 距离的"最相近"是噪音）。
/// </remarks>
internal static class ToolNameSimilarity
{
    /// <summary>最相近候选（top-1）：Name 为候选名，Distance 为编辑距离（越小越近）。</summary>
    public sealed record ClosestMatch(string Name, int Distance);

    /// <summary>
    /// 返回与 <paramref name="unknown"/> 最相近的候选（top-1）；无可信相近（超阈值）或候选为空返回 null。
    /// 确定性排序：距离升序 → 候选名 OrdinalIgnoreCase 升序（同距离稳定输出，测试可锚定）。
    /// </summary>
    public static ClosestMatch? FindClosest(string unknown, IEnumerable<string> candidates)
    {
        if (string.IsNullOrWhiteSpace(unknown) || candidates == null) return null;

        ClosestMatch? best = null;
        foreach (var raw in candidates)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var candidate = raw.Trim();
            if (candidate.Equals(unknown.Trim(), StringComparison.OrdinalIgnoreCase)) continue; // 精确同名不作为"相近"建议

            var d = Distance(unknown, candidate);
            var threshold = Math.Clamp(Math.Min(unknown.Length, candidate.Length) / 2, 2, 8);
            if (d > threshold) continue;

            if (best == null
                || d < best.Distance
                || (d == best.Distance && string.Compare(candidate, best.Name, StringComparison.OrdinalIgnoreCase) < 0))
            {
                best = new ClosestMatch(candidate, d);
            }
        }
        return best;
    }

    /// <summary>比较距离（internal 供单测直测）：大小写不敏感，取「全名距离」与「末段距离」的较小值
    /// （双方都无点时两值相等，min 无副作用）。</summary>
    internal static int Distance(string a, string b)
    {
        var full = Levenshtein(a.ToLowerInvariant(), b.ToLowerInvariant());
        var segment = Levenshtein(LastSegment(a).ToLowerInvariant(), LastSegment(b).ToLowerInvariant());
        return Math.Min(full, segment);
    }

    /// <summary>取最后一个 '.' 之后的段（无点返回原串引用）。</summary>
    private static string LastSegment(string s)
    {
        var idx = s.LastIndexOf('.');
        return idx < 0 ? s : s[(idx + 1)..];
    }

    /// <summary>标准 Levenshtein（两行滚动数组，工具名均为短串，O(len) 空间足够）。</summary>
    internal static int Levenshtein(string source, string target)
    {
        if (source.Length == 0) return target.Length;
        if (target.Length == 0) return source.Length;

        var previous = new int[target.Length + 1];
        var current = new int[target.Length + 1];
        for (var j = 0; j <= target.Length; j++) previous[j] = j;

        for (var i = 1; i <= source.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= target.Length; j++)
            {
                var substitution = previous[j - 1] + (source[i - 1] == target[j - 1] ? 0 : 1);
                var insertion = current[j - 1] + 1;
                var deletion = previous[j] + 1;
                current[j] = Math.Min(substitution, Math.Min(insertion, deletion));
            }
            (previous, current) = (current, previous);
        }
        return previous[target.Length];
    }
}
