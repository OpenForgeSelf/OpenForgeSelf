namespace ForgeSelf.Api.Plugins.AIAgent.Models;

/// <summary>
/// 智能体会话的默认工具范围：未传 toolScope 时挂本插件 + 记忆/设计/智能终端，
/// 并在 pluginId=ai-agent 时额外挂 list_files / read_file / write_file（write_file 仍走审批），
/// 以及 MCP 中心的三件万能工具（universal_tool / list_tools / search_tools）。
/// 不把整个 mcp-center 插件加入默认范围，也不默认挂 run_terminal_command 等其余公共工具，
/// 避免撑爆本地小模型上下文或扩大默认权限。
/// </summary>
public static class AgentDefaultToolScope
{
    public const string AgentPluginId = "ai-agent";

    public static readonly string[] ExtraFileTools = ["list_files", "read_file", "write_file"];

    /// <summary>所有 Agent 默认能力包：MCP 中心万能工具三件，按名挂载，不挂整个插件。</summary>
    public static readonly string[] UniversalTools = ["universal_tool", "list_tools", "search_tools"];

    /// <summary>MCP 中心未启用或不可用时，调用三件万能工具返回的中文说明（不是「未知工具」）。</summary>
    public const string McpCenterUnavailableMessage =
        "MCP 中心未启用或暂时不可用，无法使用万能工具（universal_tool / list_tools / search_tools）。请在插件管理中启用 MCP 中心后再试。";

    public static IReadOnlyCollection<string> PluginIds(string ownPluginId) =>
        [ownPluginId, "memory-system", "design-system", "smart-terminal"];

    public static bool IncludesExtraFileTools(string? pluginId) =>
        string.Equals(pluginId, AgentPluginId, StringComparison.OrdinalIgnoreCase);

    public static bool IsExtraFileTool(string? pluginId, string? toolName) =>
        IncludesExtraFileTools(pluginId)
        && !string.IsNullOrWhiteSpace(toolName)
        && ExtraFileTools.Contains(toolName, StringComparer.OrdinalIgnoreCase);

    public static bool IsUniversalTool(string? toolName) =>
        !string.IsNullOrWhiteSpace(toolName)
        && UniversalTools.Contains(toolName, StringComparer.OrdinalIgnoreCase);

    public static bool IsSpecialLoopTool(string? name) =>
        name is "submit_plan" or "complete_step" or "request_help" or "task_complete";

    /// <summary>未传 toolScope 时的可见工具名。无注册表时，ai-agent 至少返回文件三件套与三件万能工具名。</summary>
    public static IReadOnlyList<string> ResolveNames(ForgeSelf.Abstractions.IToolRegistry? registry, string pluginId)
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (IncludesExtraFileTools(pluginId))
        {
            foreach (var name in ExtraFileTools)
                names.Add(name);
        }

        foreach (var name in UniversalTools)
            names.Add(name);

        if (registry == null)
            return names.ToList();

        var allowed = new HashSet<string>(PluginIds(pluginId), StringComparer.OrdinalIgnoreCase);
        foreach (var tool in registry.GetAllTools())
        {
            if (IsSpecialLoopTool(tool.Name)) continue;
            if (allowed.Contains(tool.PluginId) || IsExtraFileTool(pluginId, tool.Name) || IsUniversalTool(tool.Name))
                names.Add(tool.Name);
        }

        return names.ToList();
    }
}
