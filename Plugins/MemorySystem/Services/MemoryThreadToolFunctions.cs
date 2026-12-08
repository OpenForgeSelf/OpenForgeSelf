using System.Diagnostics;
using System.Text.Json;
using ForgeSelf.Abstractions;

namespace ForgeSelf.Api.Plugins.MemorySystem.Services;

internal static class ThreadToolJson
{
    public static string Ok(object data) => JsonSerializer.Serialize(new { success = true, data }, ForgeJson.Default);
    public static string Fail(string error) => JsonSerializer.Serialize(new { success = false, error }, ForgeJson.Default);
}

public sealed class MemoryThreadOpenToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadOpenToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
            var r = doc.RootElement;
            var req = new OpenMemoryThreadRequest
            {
                Title = r.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
                SubjectKey = ReadOptionalString(r, "subjectKey"),
                WorkspacePath = ReadOptionalString(r, "workspacePath"),
                Hypothesis = ReadOptionalString(r, "hypothesis")
            };
            var svc = CreateMemoryService();
            var data = await svc.OpenThreadAsync(req);
            return ThreadToolJson.Ok(data);
        }
        catch (Exception ex)
        {
            return ThreadToolJson.Fail(ex.Message);
        }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_open", sw.ElapsedMilliseconds); }
    }
}

public sealed class MemoryThreadSearchToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadSearchToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
            var r = doc.RootElement;
            var req = new MemoryThreadSearchRequest
            {
                Keyword = ReadOptionalString(r, "keyword") ?? ReadOptionalString(r, "query"),
                SubjectKey = ReadOptionalString(r, "subjectKey"),
                WorkspacePath = ReadOptionalString(r, "workspacePath"),
                Page = r.TryGetProperty("page", out var p) && p.TryGetInt32(out var pn) ? pn : 1,
                PageSize = r.TryGetProperty("pageSize", out var ps) && ps.TryGetInt32(out var psz) ? psz : 20
            };
            if (ReadOptionalString(r, "status") is { } st
                && Enum.TryParse<MemoryThreadStatus>(st, true, out var parsed))
                req.Status = parsed;
            var data = await CreateMemoryService().SearchThreadsAsync(req);
            return ThreadToolJson.Ok(data);
        }
        catch (Exception ex) { return ThreadToolJson.Fail(ex.Message); }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_search", sw.ElapsedMilliseconds); }
    }
}

public sealed class MemoryThreadGetToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadGetToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var id = doc.RootElement.GetProperty("threadId").GetInt64();
            var data = await CreateMemoryService().GetThreadAsync(id);
            return data == null ? ThreadToolJson.Fail($"脉络 id={id} 不存在") : ThreadToolJson.Ok(data);
        }
        catch (Exception ex) { return ThreadToolJson.Fail(ex.Message); }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_get", sw.ElapsedMilliseconds); }
    }
}

public sealed class MemoryThreadAddClipToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadAddClipToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var r = doc.RootElement;
            var req = new AddMemoryThreadClipRequest
            {
                ThreadId = r.GetProperty("threadId").GetInt64(),
                SourceKind = r.GetProperty("sourceKind").GetString() ?? "note",
                Ref = ReadOptionalString(r, "ref"),
                Excerpt = r.GetProperty("excerpt").GetString() ?? "",
                Note = ReadOptionalString(r, "note")
            };
            var data = await CreateMemoryService().AddThreadClipAsync(req);
            return ThreadToolJson.Ok(data);
        }
        catch (Exception ex) { return ThreadToolJson.Fail(ex.Message); }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_add_clip", sw.ElapsedMilliseconds); }
    }
}

public sealed class MemoryThreadSettleToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadSettleToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var r = doc.RootElement;
            var req = new SettleMemoryThreadRequest
            {
                ThreadId = r.GetProperty("threadId").GetInt64(),
                Conclusion = r.GetProperty("conclusion").GetString() ?? "",
                WriteToMemory = !r.TryGetProperty("writeToMemory", out var w) || w.ValueKind != JsonValueKind.False,
                BotId = ReadOptionalString(r, "botId"),
                ProjectId = ReadOptionalString(r, "projectId"),
                WorkspacePath = ReadOptionalString(r, "workspacePath")
            };
            var data = await CreateMemoryService().SettleThreadAsync(req);
            return ThreadToolJson.Ok(data);
        }
        catch (Exception ex) { return ThreadToolJson.Fail(ex.Message); }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_settle", sw.ElapsedMilliseconds); }
    }
}

public sealed class MemoryThreadLinkToolFunction : MemoryToolFunctionBase
{
    public MemoryThreadLinkToolFunction(IServiceProvider? sp) : base(sp) { }
    public override async Task<string> ExecuteAsync(string parameters)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var r = doc.RootElement;
            var req = new LinkMemoryThreadRequest
            {
                ThreadId = r.GetProperty("threadId").GetInt64(),
                MemoryId = r.TryGetProperty("memoryId", out var m) && m.TryGetInt64(out var mid) ? mid : null,
                TodoTaskKey = ReadOptionalString(r, "todoTaskKey")
            };
            var data = await CreateMemoryService().LinkThreadAsync(req);
            return ThreadToolJson.Ok(data);
        }
        catch (Exception ex) { return ThreadToolJson.Fail(ex.Message); }
        finally { sw.Stop(); await RecordUsageAsync("memory_thread_link", sw.ElapsedMilliseconds); }
    }
}