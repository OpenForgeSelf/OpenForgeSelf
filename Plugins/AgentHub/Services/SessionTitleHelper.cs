/**
 * 后端权威实现：首条用户输入 → 会话标题（前 20 字）。
 * 纯静态、零项目内依赖。AgentHubSession 没有标题列，列表展示的是 Agent 显示名，
 * 任务标题已由 prompt 截取，因此这里没有生产调用点；规则与 AIAgent 的同名助手保持一致。
 *
 * 截取口径为码点（中文/表情各自算 1 字），不会把代理对（如 🚀）截成半字符。
 */
using System;

namespace ForgeSelf.Api.Plugins.AgentHub.Services;

public static class SessionTitleHelper
{
    public const int MaxLength = 20;

    /// <summary>与前端 sessionTitle.ts 的 SESSION_TITLE_DEFAULT 一致，未命名会话的默认标题。</summary>
    public const string DefaultTitle = "新会话";

    /// <summary>
    /// 仅当当前标题仍是占位（空 / 默认「新会话」）时，返回由首条输入派生的标题。
    /// 已是自定义标题，或输入为空，返回 null（调用方保持原标题）。
    /// 本插件会话实体没有标题列，此方法暂无生产调用点，规则与 AIAgent 保持一致。
    /// </summary>
    public static string? Resolve(string? currentTitle, string? firstInput)
    {
        if (!IsPlaceholder(currentTitle)) return null;
        return TryDerive(firstInput);
    }

    /// <summary>
    /// 从首条输入派生标题：trim → 折叠空白为单空格 → 按码点取前 20 字 → 尾部 trim。
    /// 输入空/纯空白返回 null（表示保持默认标题）。
    /// </summary>
    public static string? TryDerive(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        // 1) 折叠空白：Split(null) 按任意空白切分并去空项，再以单空格连接
        var normalized = string.Join(' ', input.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (normalized.Length == 0) return null;

        // 2) 按码点截取前 MaxLength 个（按 Utf16SequenceLength 累计，避免切断代理对）
        var codePoints = 0;
        var sliceLen = 0;
        foreach (var rune in normalized.EnumerateRunes())
        {
            if (codePoints >= MaxLength) break;
            sliceLen += rune.Utf16SequenceLength;
            codePoints++;
        }
        var title = normalized[..sliceLen].Trim();

        return title.Length > 0 ? title : null;
    }

    private static bool IsPlaceholder(string? title) =>
        string.IsNullOrWhiteSpace(title)
        || string.Equals(title.Trim(), DefaultTitle, StringComparison.Ordinal);
}
