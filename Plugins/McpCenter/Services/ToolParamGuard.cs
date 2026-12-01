using System.Text.Json;

namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>
/// 目标工具参数 schema 守卫（v2.10.0，面板 #103 AC3）：把「传入但未被目标工具 schema 声明」的参数键
/// 显式列为 dropped 告警，替代静默丢弃（同款纪律见面板 t_79df6581 AC2：参数静默丢弃不得静默）。
/// </summary>
/// <remarks>
/// 判定从保守（宁漏报不误报）：
/// ① schema 缺失/解析失败/无 properties 声明 → 不判（无法证伪）；
/// ② schema 显式 <c>additionalProperties: true</c> → 不判（声明接受额外键）；
/// ③ 仅比对 <c>parameters</c> 为对象时的顶层键（嵌套对象内的键归属目标工具自身，网关不越权）。
/// 告警措辞用「可能被忽略」而非「已被忽略」：schema 未声明 ≠ 一定不读（工具可越 schema 取参），诚实表述。
/// </remarks>
internal static class ToolParamGuard
{
    /// <summary>
    /// 返回 <paramref name="parameters"/>（须为对象，其他形态返回空）中未被 <paramref name="schemaJson"/>
    /// properties 声明的顶层键名（按传入顺序，不排序——告警回显原始输入序）。
    /// </summary>
    public static List<string> FindUndeclaredParameters(string? schemaJson, JsonElement parameters)
    {
        var declared = DeclaredPropertyNames(schemaJson);
        if (declared.Count == 0 || parameters.ValueKind != JsonValueKind.Object) return [];

        var result = new List<string>();
        foreach (var prop in parameters.EnumerateObject())
        {
            if (!declared.Contains(prop.Name))
            {
                result.Add(prop.Name);
            }
        }
        return result;
    }

    /// <summary>schema 的 properties 键集合；schema 不可判读或声明接受额外键时返回空（= 不判）。</summary>
    private static HashSet<string> DeclaredPropertyNames(string? schemaJson)
    {
        if (string.IsNullOrWhiteSpace(schemaJson)) return [];
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return [];

            if (root.TryGetProperty("additionalProperties", out var ap)
                && ap.ValueKind == JsonValueKind.True)
            {
                return []; // 显式接受额外键：未知键不算 dropped
            }

            if (!root.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in props.EnumerateObject())
            {
                names.Add(p.Name);
            }
            return names;
        }
        catch (JsonException)
        {
            return []; // schema 本身坏了：守卫保持沉默，不因守卫引入新故障面
        }
    }
}
