using System.Text;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.MemorySystem.Entities;
using NewLife.Data;
using XCode;

namespace ForgeSelf.Api.Plugins.MemorySystem.Services;

public partial class MemoryServiceXCode
{
    public Task<MemoryThreadDto> OpenThreadAsync(OpenMemoryThreadRequest request, CancellationToken ct = default)
    {
        var title = (request.Title ?? string.Empty).Trim();
        if (title.Length == 0) throw new ArgumentException("标题不能为空");

        var now = DateTime.Now;
        var entity = new ContextThread
        {
            Title = title.Length > 200 ? title[..200] : title,
            SubjectKey = NormalizeOptional(request.SubjectKey, 200),
            WorkspacePath = NormalizeWorkspace(request.WorkspacePath),
            Status = (int)MemoryThreadStatus.Open,
            Hypothesis = NormalizeOptional(request.Hypothesis, 2000),
            CreatedAt = now,
            UpdatedAt = now
        };
        entity.Insert();
        return Task.FromResult(ToThreadDto(entity));
    }

    public Task<MemoryThreadSearchResult> SearchThreadsAsync(MemoryThreadSearchRequest request, CancellationToken ct = default)
    {
        var exp = new WhereExpression();
        if (request.Status.HasValue)
            exp &= ContextThread._.Status == (int)request.Status.Value;
        if (!string.IsNullOrWhiteSpace(request.SubjectKey))
            exp &= ContextThread._.SubjectKey == request.SubjectKey.Trim();
        var ws = NormalizeWorkspace(request.WorkspacePath);
        if (ws != null)
            exp &= ContextThread._.WorkspacePath == ws;
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var kw = request.Keyword.Trim();
            exp &= (ContextThread._.Title.Contains(kw)
                    | ContextThread._.Hypothesis.Contains(kw)
                    | ContextThread._.Conclusion.Contains(kw));
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var pageParam = new PageParameter
        {
            PageIndex = page - 1,
            PageSize = pageSize,
            RetrieveTotalCount = true,
            OrderBy = "UpdatedAt DESC"
        };
        var list = ContextThread.FindAll(exp, pageParam);

        return Task.FromResult(new MemoryThreadSearchResult
        {
            Items = list.Select(ToThreadDto).ToList(),
            Total = (int)pageParam.TotalCount,
            Page = page,
            PageSize = pageSize
        });
    }

    public Task<MemoryThreadDetailDto?> GetThreadAsync(long id, CancellationToken ct = default)
    {
        var entity = ContextThread.FindById(id);
        if (entity == null) return Task.FromResult<MemoryThreadDetailDto?>(null);
        var clips = ThreadClip.FindAll(ThreadClip._.ThreadId == id, new PageParameter { PageSize = 500, OrderBy = "Id DESC" });
        var dto = ToThreadDetailDto(entity);
        dto.Clips = clips.Select(ToClipDto).ToList();
        return Task.FromResult<MemoryThreadDetailDto?>(dto);
    }

    public Task<MemoryThreadClipDto> AddThreadClipAsync(AddMemoryThreadClipRequest request, CancellationToken ct = default)
    {
        if (!MemoryThreadClipKinds.IsKnown(request.SourceKind))
            throw new ArgumentException($"未知片段来源种类：{request.SourceKind}");
        var thread = ContextThread.FindById(request.ThreadId)
                     ?? throw new ArgumentException($"脉络 id={request.ThreadId} 不存在");

        var excerpt = MemoryThreadClipGuard.SanitizeAndTruncate(request.Excerpt);
        if (excerpt.Length == 0) throw new ArgumentException("摘录不能为空");

        var clip = new ThreadClip
        {
            ThreadId = request.ThreadId,
            SourceKind = request.SourceKind.Trim(),
            Ref = NormalizeOptional(request.Ref, 500),
            Excerpt = excerpt,
            Note = NormalizeOptional(request.Note, 1000),
            CreatedAt = DateTime.Now
        };
        clip.Insert();

        if (thread.Status == (int)MemoryThreadStatus.Open)
        {
            thread.Status = (int)MemoryThreadStatus.Active;
            thread.UpdatedAt = DateTime.Now;
            thread.Update();
        }

        return Task.FromResult(ToClipDto(clip));
    }

    public async Task<MemoryThreadDto> SettleThreadAsync(SettleMemoryThreadRequest request, CancellationToken ct = default)
    {
        var thread = ContextThread.FindById(request.ThreadId)
                     ?? throw new ArgumentException($"脉络 id={request.ThreadId} 不存在");
        var conclusion = (request.Conclusion ?? string.Empty).Trim();
        if (conclusion.Length == 0) throw new ArgumentException("收束结论不能为空");

        thread.Conclusion = conclusion.Length > 4000 ? conclusion[..4000] : conclusion;
        thread.Status = (int)MemoryThreadStatus.Settled;
        thread.UpdatedAt = DateTime.Now;

        if (request.WriteToMemory)
        {
            var ws = NormalizeWorkspace(request.WorkspacePath) ?? thread.WorkspacePath;
            var tags = new List<string>();
            if (!string.IsNullOrWhiteSpace(thread.SubjectKey))
                tags.Add($"subject:{thread.SubjectKey}");

            if (thread.MemoryId > 0)
            {
                var corrected = await CorrectAsync(thread.MemoryId, new CorrectMemoryRequest
                {
                    Content = conclusion,
                    Title = thread.Title,
                    Reason = "脉络收束更新"
                }).ConfigureAwait(false);
                if (corrected != null)
                    thread.MemoryId = corrected.Id;
            }
            else
            {
                var created = await CreateAsync(new CreateMemoryRequest
                {
                    Title = thread.Title,
                    Content = conclusion,
                    Type = MemoryType.Fact,
                    Importance = MemoryImportance.Medium,
                    Source = $"memory:thread:{thread.Id}",
                    Tags = tags,
                    BotId = request.BotId,
                    ProjectId = request.ProjectId,
                    WorkspacePath = ws
                }).ConfigureAwait(false);
                thread.MemoryId = created.Id;
            }
        }

        thread.Update();
        return ToThreadDto(thread);
    }

    public Task<MemoryThreadDto> LinkThreadAsync(LinkMemoryThreadRequest request, CancellationToken ct = default)
    {
        var thread = ContextThread.FindById(request.ThreadId)
                     ?? throw new ArgumentException($"脉络 id={request.ThreadId} 不存在");
        if (request.MemoryId is > 0)
            thread.MemoryId = request.MemoryId.Value;
        if (!string.IsNullOrWhiteSpace(request.TodoTaskKey))
            thread.TodoTaskKey = request.TodoTaskKey.Trim().Length > 100
                ? request.TodoTaskKey.Trim()[..100]
                : request.TodoTaskKey.Trim();
        thread.UpdatedAt = DateTime.Now;
        thread.Update();
        return Task.FromResult(ToThreadDto(thread));
    }

    public Task<MemoryThreadDto?> ArchiveThreadAsync(long id, CancellationToken ct = default)
    {
        var thread = ContextThread.FindById(id);
        if (thread == null) return Task.FromResult<MemoryThreadDto?>(null);
        thread.Status = (int)MemoryThreadStatus.Archived;
        thread.ArchivedAt = DateTime.Now;
        thread.UpdatedAt = DateTime.Now;
        thread.Update();
        return Task.FromResult<MemoryThreadDto?>(ToThreadDto(thread));
    }

    public Task<IReadOnlyList<MemoryThreadBriefDto>> GetRelevantThreadBriefsAsync(
        string query, string? workspacePath = null, int limit = 3, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 10);
        var exp = new WhereExpression();
        exp &= ContextThread._.Status != (int)MemoryThreadStatus.Archived;
        var ws = NormalizeWorkspace(workspacePath);
        if (ws != null)
            exp &= ContextThread._.WorkspacePath == ws | ContextThread._.WorkspacePath == null | ContextThread._.WorkspacePath == "";
        if (!string.IsNullOrWhiteSpace(query))
        {
            var kw = query.Trim();
            if (kw.Length > 200) kw = kw[..200];
            exp &= (ContextThread._.Title.Contains(kw)
                    | ContextThread._.Hypothesis.Contains(kw)
                    | ContextThread._.Conclusion.Contains(kw)
                    | ContextThread._.SubjectKey.Contains(kw));
        }

        var list = ContextThread.FindAll(exp, new PageParameter { PageSize = limit, OrderBy = "UpdatedAt DESC" });
        IReadOnlyList<MemoryThreadBriefDto> result = list.Select(ToBriefDto).ToList();
        return Task.FromResult(result);
    }

    public async Task<MemoryContextPromptDto> BuildContextPromptAsync(
        string query,
        string? botId = null,
        string? projectId = null,
        string? workspacePath = null,
        int memoryLimit = 5,
        int threadLimit = 3,
        CancellationToken ct = default)
    {
        var dto = new MemoryContextPromptDto();
        if (string.IsNullOrWhiteSpace(query))
            return dto;

        var memories = await GetRelevantMemoriesAsync(query, memoryLimit, 0.1, botId, projectId, workspacePath).ConfigureAwait(false);
        if (memories.Count > 0)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## 相关记忆（长期事实）");
            for (var i = 0; i < memories.Count; i++)
            {
                var m = memories[i];
                sb.AppendLine($"{i + 1}. **{m.Title}** — {m.Content}");
            }
            dto.FactsBlock = sb.ToString();
        }

        var threads = await GetRelevantThreadBriefsAsync(query, workspacePath, threadLimit, ct).ConfigureAwait(false);
        if (threads.Count > 0)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## 相关工作脉络");
            foreach (var t in threads)
            {
                var status = t.Status.ToString();
                var line = t.Status == MemoryThreadStatus.Settled && !string.IsNullOrWhiteSpace(t.Conclusion)
                    ? t.Conclusion
                    : t.Hypothesis ?? t.Title;
                sb.AppendLine($"- [{status}] {t.Title}（{t.SubjectKey ?? t.WorkspacePath ?? "未锚定"}）: {line}");
            }
            dto.ThreadsBlock = sb.ToString();
        }

        return dto;
    }

    private static MemoryThreadDto ToThreadDto(ContextThread e) => new()
    {
        Id = e.Id,
        Title = e.Title,
        SubjectKey = string.IsNullOrWhiteSpace(e.SubjectKey) ? null : e.SubjectKey,
        WorkspacePath = string.IsNullOrWhiteSpace(e.WorkspacePath) ? null : e.WorkspacePath,
        Status = (MemoryThreadStatus)e.Status,
        Hypothesis = string.IsNullOrWhiteSpace(e.Hypothesis) ? null : e.Hypothesis,
        Conclusion = string.IsNullOrWhiteSpace(e.Conclusion) ? null : e.Conclusion,
        MemoryId = e.MemoryId > 0 ? e.MemoryId : null,
        TodoTaskKey = string.IsNullOrWhiteSpace(e.TodoTaskKey) ? null : e.TodoTaskKey,
        CreatedAt = e.CreatedAt,
        UpdatedAt = e.UpdatedAt,
        ArchivedAt = e.ArchivedAt == DateTime.MinValue ? null : e.ArchivedAt
    };

    private static MemoryThreadBriefDto ToBriefDto(ContextThread e)
    {
        var d = ToThreadDto(e);
        return new MemoryThreadBriefDto
        {
            Id = d.Id,
            Title = d.Title,
            SubjectKey = d.SubjectKey,
            WorkspacePath = d.WorkspacePath,
            Status = d.Status,
            Conclusion = d.Conclusion,
            Hypothesis = d.Hypothesis
        };
    }

    private static MemoryThreadDetailDto ToThreadDetailDto(ContextThread e)
    {
        var d = ToThreadDto(e);
        return new MemoryThreadDetailDto
        {
            Id = d.Id,
            Title = d.Title,
            SubjectKey = d.SubjectKey,
            WorkspacePath = d.WorkspacePath,
            Status = d.Status,
            Hypothesis = d.Hypothesis,
            Conclusion = d.Conclusion,
            MemoryId = d.MemoryId,
            TodoTaskKey = d.TodoTaskKey,
            CreatedAt = d.CreatedAt,
            UpdatedAt = d.UpdatedAt,
            ArchivedAt = d.ArchivedAt
        };
    }

    private static MemoryThreadClipDto ToClipDto(ThreadClip c) => new()
    {
        Id = c.Id,
        ThreadId = c.ThreadId,
        SourceKind = c.SourceKind,
        Ref = string.IsNullOrWhiteSpace(c.Ref) ? null : c.Ref,
        Excerpt = c.Excerpt,
        Note = string.IsNullOrWhiteSpace(c.Note) ? null : c.Note,
        CreatedAt = c.CreatedAt
    };

    private static string? NormalizeOptional(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var t = value.Trim();
        return t.Length > maxLen ? t[..maxLen] : t;
    }
}