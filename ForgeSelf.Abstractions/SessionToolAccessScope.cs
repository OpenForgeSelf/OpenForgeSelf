using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ForgeSelf.Abstractions;

/// <summary>
/// 当前会话可见工具范围（权限档位 ∩ 勾选/toolScope 收窄后的结果）。
/// 由智能体会话在执行工具前压入；未压入时不做额外限制，以免改动 MCP 网关等无会话调用的对外契约。
/// 万能工具转发与 list_tools / search_tools 共用这一份，避免经网关扩权。
/// </summary>
public static class SessionToolAccessScope
{
    private static readonly AsyncLocal<IReadOnlySet<string>?> Allowed = new();

    /// <summary>
    /// 压入本回合允许直接调用的工具名（含外部 MCP 全名）。传入 null 表示本回合不额外限制。
    /// </summary>
    public static IDisposable Push(IEnumerable<string>? allowed)
    {
        var previous = Allowed.Value;
        if (allowed is null)
        {
            Allowed.Value = null;
        }
        else
        {
            Allowed.Value = new HashSet<string>(
                allowed.Where(n => !string.IsNullOrWhiteSpace(n)),
                StringComparer.OrdinalIgnoreCase);
        }
        return new Pop(previous);
    }

    /// <summary>当前是否处于会话范围之内。</summary>
    public static bool HasScope => Allowed.Value is not null;

    /// <summary>无范围时一律允许；有范围时仅允许名单内的工具名。</summary>
    public static bool IsAllowed(string? toolName)
    {
        var set = Allowed.Value;
        if (set is null) return true;
        return !string.IsNullOrWhiteSpace(toolName) && set.Contains(toolName);
    }

    /// <summary>按工具名过滤；无范围时原样返回。</summary>
    public static IEnumerable<T> Filter<T>(IEnumerable<T> items, Func<T, string?> nameSelector)
    {
        var set = Allowed.Value;
        if (set is null) return items;
        return items.Where(item => nameSelector(item) is { } name && set.Contains(name));
    }

    private sealed class Pop : IDisposable
    {
        private readonly IReadOnlySet<string>? _previous;
        private bool _disposed;

        public Pop(IReadOnlySet<string>? previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed) return;
            Allowed.Value = _previous;
            _disposed = true;
        }
    }
}
