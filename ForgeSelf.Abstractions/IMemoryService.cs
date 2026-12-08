namespace ForgeSelf.Abstractions;

/// <summary>
/// 长期记忆服务契约（实现：ForgeSelf.Api.Plugins.MemorySystem.Services.MemoryServiceXCode）。
/// 由 MemorySystem 插件在 <c>Apply</c> 中 eager 构造并 <c>ctx.Register&lt;IMemoryService&gt;(instance)</c>
/// 写入共享服务表；兄弟插件（如 AIAgent）经 <c>ctx.Get&lt;IMemoryService&gt;()</c> 消费，
/// 契约与 DTO 均在 Abstractions，避免插件直接依赖 MemorySystem 程序集。
/// </summary>
public interface IMemoryService
{
    Task<MemorySearchResult> SearchAsync(SearchMemoryRequest request);
    Task<MemoryDto?> GetByIdAsync(long id);
    Task<MemoryDto> CreateAsync(CreateMemoryRequest request);
    Task<MemoryDto?> UpdateAsync(long id, UpdateMemoryRequest request);

    /// <summary>纠正一条长期记忆的标题或内容。不接收整段聊天记录。</summary>
    Task<MemoryDto?> CorrectAsync(long id, CorrectMemoryRequest request);

    Task<bool> DeleteAsync(long id);
    Task<bool> IncrementAccessAsync(long id);
    Task<List<MemoryCategoryDto>> GetCategoriesAsync();
    Task<MemoryCategoryDto> CreateCategoryAsync(CreateMemoryCategoryRequest request);
    Task<MemoryCategoryDto?> UpdateCategoryAsync(long id, UpdateMemoryCategoryRequest request);
    Task<bool> DeleteCategoryAsync(long id);
    Task<MemoryStatsDto> GetStatsAsync();
    Task<List<MemoryDto>> GetRelevantMemoriesAsync(string query, int limit = 10, double minScore = 0.1, string? botId = null, string? projectId = null, string? workspacePath = null);
    Task<int> ImportMemoriesAsync(ImportMemoryRequest request);
    Task<List<MemoryDto>> ExportMemoriesAsync(long? categoryId = null, MemoryType? type = null, string? botId = null, string? projectId = null, string? workspacePath = null);

    void SetShortTermMemory(string sessionId, string key, string value, TimeSpan? ttl = null);
    string? GetShortTermMemory(string sessionId, string key);
    Dictionary<string, string> GetAllShortTermMemories(string sessionId);
    void RemoveShortTermMemory(string sessionId, string key);
    void ClearShortTermMemory(string sessionId);
    void CleanupExpiredShortTerm();

    #region 工作脉络（第二大脑内置，与事实同库）

    Task<MemoryThreadDto> OpenThreadAsync(OpenMemoryThreadRequest request, CancellationToken ct = default);
    Task<MemoryThreadSearchResult> SearchThreadsAsync(MemoryThreadSearchRequest request, CancellationToken ct = default);
    Task<MemoryThreadDetailDto?> GetThreadAsync(long id, CancellationToken ct = default);
    Task<MemoryThreadClipDto> AddThreadClipAsync(AddMemoryThreadClipRequest request, CancellationToken ct = default);
    Task<MemoryThreadDto> SettleThreadAsync(SettleMemoryThreadRequest request, CancellationToken ct = default);
    Task<MemoryThreadDto> LinkThreadAsync(LinkMemoryThreadRequest request, CancellationToken ct = default);
    Task<MemoryThreadDto?> ArchiveThreadAsync(long id, CancellationToken ct = default);

    /// <summary>相关脉络简报（不含片段全文），供开场注入。</summary>
    Task<IReadOnlyList<MemoryThreadBriefDto>> GetRelevantThreadBriefsAsync(
        string query,
        string? workspacePath = null,
        int limit = 3,
        CancellationToken ct = default);

    /// <summary>组装开场用记忆上下文：事实块 + 脉络块（均可空）。</summary>
    Task<MemoryContextPromptDto> BuildContextPromptAsync(
        string query,
        string? botId = null,
        string? projectId = null,
        string? workspacePath = null,
        int memoryLimit = 5,
        int threadLimit = 3,
        CancellationToken ct = default);

    #endregion
}
