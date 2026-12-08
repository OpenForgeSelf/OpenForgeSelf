namespace ForgeSelf.Abstractions;

/// <summary>工作脉络状态（第二大脑内置）。</summary>
public enum MemoryThreadStatus
{
    Open = 0,
    Active = 1,
    Settled = 2,
    Archived = 3
}

public static class MemoryThreadClipKinds
{
    public const string Terminal = "terminal";
    public const string Git = "git";
    public const string Monitor = "monitor";
    public const string Todo = "todo";
    public const string Note = "note";
    public const string Chat = "chat";

    public static bool IsKnown(string? kind) =>
        kind is Terminal or Git or Monitor or Todo or Note or Chat;
}

public class MemoryThreadDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? SubjectKey { get; set; }
    public string? WorkspacePath { get; set; }
    public MemoryThreadStatus Status { get; set; }
    public string? Hypothesis { get; set; }
    public string? Conclusion { get; set; }
    public long? MemoryId { get; set; }
    public string? TodoTaskKey { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ArchivedAt { get; set; }
}

public class MemoryThreadBriefDto
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? SubjectKey { get; set; }
    public string? WorkspacePath { get; set; }
    public MemoryThreadStatus Status { get; set; }
    public string? Conclusion { get; set; }
    public string? Hypothesis { get; set; }
}

public class MemoryThreadClipDto
{
    public long Id { get; set; }
    public long ThreadId { get; set; }
    public string SourceKind { get; set; } = string.Empty;
    public string? Ref { get; set; }
    public string Excerpt { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MemoryThreadDetailDto : MemoryThreadDto
{
    public List<MemoryThreadClipDto> Clips { get; set; } = new();
}

public class OpenMemoryThreadRequest
{
    public string Title { get; set; } = string.Empty;
    public string? SubjectKey { get; set; }
    public string? WorkspacePath { get; set; }
    public string? Hypothesis { get; set; }
}

public class MemoryThreadSearchRequest
{
    public string? Keyword { get; set; }
    public string? SubjectKey { get; set; }
    public string? WorkspacePath { get; set; }
    public MemoryThreadStatus? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class MemoryThreadSearchResult
{
    public List<MemoryThreadDto> Items { get; set; } = new();
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public class AddMemoryThreadClipRequest
{
    public long ThreadId { get; set; }
    public string SourceKind { get; set; } = string.Empty;
    public string? Ref { get; set; }
    public string Excerpt { get; set; } = string.Empty;
    public string? Note { get; set; }
}

public class SettleMemoryThreadRequest
{
    public long ThreadId { get; set; }
    public string Conclusion { get; set; } = string.Empty;
    public bool WriteToMemory { get; set; } = true;
    public string? BotId { get; set; }
    public string? ProjectId { get; set; }
    public string? WorkspacePath { get; set; }
}

public class LinkMemoryThreadRequest
{
    public long ThreadId { get; set; }
    public long? MemoryId { get; set; }
    public string? TodoTaskKey { get; set; }
}

/// <summary>统一开场上下文：事实 + 脉络简报。</summary>
public class MemoryContextPromptDto
{
    public string? FactsBlock { get; set; }
    public string? ThreadsBlock { get; set; }
}