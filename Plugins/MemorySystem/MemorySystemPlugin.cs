using System.Diagnostics;
using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Core;
using ForgeSelf.Api.Plugins.MemorySystem.Data;
using ForgeSelf.Api.Plugins.MemorySystem.Entities;
using ForgeSelf.Api.Plugins.MemorySystem.Services;
using Microsoft.Extensions.DependencyInjection;
using NewLife.Data;
using NewLife.Log;
using XCode.DataAccessLayer;

namespace ForgeSelf.Api.Plugins.MemorySystem;

public class MemorySystemPlugin : IPlugin
{
    /// <summary>
    /// 插件数据目录（{数据根}/Plugins/{插件Id}），在 <see cref="Apply"/> 时由宿主数据位置服务解析。
    /// 本插件的 MemorySystem.db 与 AI 工具函数（MemoryToolFunctionBase.CreateMemoryService）共用此目录，
    /// 避免两处各自拼路径而产出两份互不可见的库。
    /// </summary>
    public static string DataDirectory { get; private set; }
        = Path.Combine(AppContext.BaseDirectory, "MemorySystemData");

    public List<IMenuExtension> MenuExtensions { get; private set; } = new();
    public List<IToolFunctionExtension> ToolExtensions { get; private set; } = new();

    public void Apply(IContext ctx)
    {
        var pluginId = ctx.Get<PluginMetadata>()?.Id ?? "";
        XTrace.Log.Info("[MemorySystem] 初始化记忆系统插件");

        DataDirectory = ctx.EnsurePluginDataDirectory();

        var services = ctx.Get<IServiceCollection>();
        services?.AddScoped<IMemoryService, MemoryServiceXCode>();
        services?.AddScoped<IMemoryIntegrationService>(sp =>
            new MemoryIntegrationService(sp.GetRequiredService<IMemoryService>(), ctx.GetPluginDataDirectory()));

        // L1 契约：eager 注册 IMemoryService 实例进共享服务表，供兄弟插件（如 AIAgent）
        // 经 ctx.Get<IMemoryService>() 跨插件消费（记忆面板 / 记忆检索），契约与 DTO 均在 Abstractions，
        // 避免兄弟插件直接依赖 MemorySystem 程序集。
        var pluginProvider = services?.BuildServiceProvider();
        if (pluginProvider != null)
        {
            var msScope = pluginProvider.CreateScope();
            ctx.Effect(() => msScope);
            var memSvc = msScope.ServiceProvider.GetRequiredService<IMemoryService>();
            ctx.Register<IMemoryService>(memSvc);
        }

        RegisterMenuExtensions(pluginId);
        // 工具基类内部 CreateScope() 需要 IServiceScopeFactory。IContext（ctx）不是 .NET
        // IServiceProvider，直接传 ctx 会报「No service for type 'IServiceScopeFactory'」。
        // 正确做法是传宿主根 IServiceProvider（ctx.Get<IServiceProvider>()，含 IServiceScopeFactory），
        // 与 SamplePlugin 一致；缺失时回退到本插件 scope 的 provider（同样具备 IServiceScopeFactory）。
        var hostServices = ctx.Get<IServiceProvider>();
        RegisterToolExtensions(pluginId, hostServices ?? (IServiceProvider)pluginProvider!);
        EnsureDatabaseCreated(DataDirectory);

        XTrace.Log.Info("[MemorySystem] 记忆系统插件初始化完成");
    }

    private void RegisterMenuExtensions(string pluginId)
    {
        MenuExtensions.Add(new MemorySystemMenuExtension
        {
            Id = "memorysystem.menu.main",
            Name = "记忆管理",
            PluginId = pluginId,
            Icon = "fa-brain",
            Path = "/memory",
            Order = 50,
            ParentId = null
        });

        XTrace.Log.Debug("[MemorySystem] 菜单扩展点注册完成，共 {0} 个菜单项", MenuExtensions.Count);
    }

    private void RegisterToolExtensions(string pluginId, IServiceProvider services)
    {
        ToolExtensions.Add(new GetRelevantMemoriesToolFunction(services)
        {
            Id = "memorysystem.tool.get_relevant_memories",
            Name = "memory_relevant",
            PluginId = pluginId,
            Description = "从长期记忆中按关键词检索与当前问题相关的记忆。传入 botId 后只返回该 Bot 的记忆和未标记 Bot 的共享记忆，不返回其他 Bot 的记忆。不使用向量库。",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""query"": {
            ""type"": ""string"",
            ""description"": ""查询关键词或问题描述，用于搜索相关记忆""
        },
        ""limit"": {
            ""type"": ""integer"",
            ""description"": ""返回结果最大数量，默认5条"",
            ""default"": 5
        },
        ""minScore"": {
            ""type"": ""number"",
            ""description"": ""最低相关度阈值，0-1之间，默认0.1"",
            ""default"": 0.1
        },
        ""botId"": {
            ""type"": ""string"",
            ""description"": ""按 Bot 隔离。传入后不返回其他 Bot 的记忆""
        },
        ""projectId"": {
            ""type"": ""string"",
            ""description"": ""按项目 ID 隔离""
        },
        ""workspacePath"": {
            ""type"": ""string"",
            ""description"": ""按工作区路径隔离，与 projectId 同属项目维度""
        }
    },
    ""required"": [""query""]
}"
        });

        ToolExtensions.Add(new AddMemoryToolFunction(services)
        {
            Id = "memorysystem.tool.add_memory",
            Name = "memory_add",
            PluginId = pluginId,
            Description = "添加一条提炼后的长期记忆。禁止把整段聊天记录写入。可带 botId 与 projectId 或 workspacePath。",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""title"": {
            ""type"": ""string"",
            ""description"": ""记忆标题，简洁概括记忆内容""
        },
        ""content"": {
            ""type"": ""string"",
            ""description"": ""记忆的详细内容""
        },
        ""type"": {
            ""type"": ""string"",
            ""description"": ""记忆类型：fact/preference/project/personal/workflow/skill/other"",
            ""default"": ""fact""
        },
        ""importance"": {
            ""type"": ""string"",
            ""description"": ""重要程度：low/medium/high/critical"",
            ""default"": ""medium""
        },
        ""tags"": {
            ""type"": ""array"",
            ""items"": { ""type"": ""string"" },
            ""description"": ""标签列表，便于分类和搜索""
        },
        ""source"": {
            ""type"": ""string"",
            ""description"": ""记忆来源，如对话ID。不要把整段聊天贴进 content""
        },
        ""botId"": {
            ""type"": ""string"",
            ""description"": ""所属 Bot""
        },
        ""projectId"": {
            ""type"": ""string"",
            ""description"": ""所属项目 ID""
        },
        ""workspacePath"": {
            ""type"": ""string"",
            ""description"": ""工作区路径。未提供 projectId 时作为项目维度""
        }
    },
    ""required"": [""title"", ""content""]
}"
        });

        ToolExtensions.Add(new SearchMemoriesToolFunction(services)
        {
            Id = "memorysystem.tool.search_memories",
            Name = "memory_search",
            PluginId = pluginId,
            Description = "按关键词搜索长期记忆，可按 Bot、项目或工作区过滤。传入 botId 后不返回其他 Bot 的记忆。",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""keyword"": {
            ""type"": ""string"",
            ""description"": ""搜索关键词""
        },
        ""type"": {
            ""type"": ""string"",
            ""description"": ""记忆类型筛选：fact/preference/project/personal/workflow/skill/other""
        },
        ""tag"": {
            ""type"": ""string"",
            ""description"": ""标签筛选""
        },
        ""page"": {
            ""type"": ""integer"",
            ""description"": ""页码，默认1"",
            ""default"": 1
        },
        ""pageSize"": {
            ""type"": ""integer"",
            ""description"": ""每页数量，默认20"",
            ""default"": 20
        },
        ""botId"": {
            ""type"": ""string"",
            ""description"": ""按 Bot 隔离""
        },
        ""projectId"": {
            ""type"": ""string"",
            ""description"": ""按项目 ID 隔离""
        },
        ""workspacePath"": {
            ""type"": ""string"",
            ""description"": ""按工作区路径隔离""
        }
    },
    ""required"": []
}"
        });

        ToolExtensions.Add(new UpdateMemoryToolFunction(services)
        {
            Id = "memorysystem.tool.update_memory",
            Name = "memory_update",
            PluginId = pluginId,
            Description = "更新已有的记忆条目",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""memoryId"": {
            ""type"": ""integer"",
            ""description"": ""要更新的记忆ID""
        },
        ""title"": {
            ""type"": ""string"",
            ""description"": ""新的标题（可选）""
        },
        ""content"": {
            ""type"": ""string"",
            ""description"": ""新的内容（可选）""
        },
        ""importance"": {
            ""type"": ""string"",
            ""description"": ""新的重要程度（可选）：low/medium/high/critical""
        },
        ""tags"": {
            ""type"": ""array"",
            ""items"": { ""type"": ""string"" },
            ""description"": ""新的标签列表（可选）""
        }
    },
    ""required"": [""memoryId""]
}"
        });

        ToolExtensions.Add(new GetMemoryStatsToolFunction(services)
        {
            Id = "memorysystem.tool.get_memory_stats",
            Name = "memory_stats",
            PluginId = pluginId,
            Description = "获取记忆系统的统计信息，包括记忆总数、分类统计、最近记忆等",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {},
    ""required"": []
}"
        });

        ToolExtensions.Add(new CorrectMemoryToolFunction(services)
        {
            Id = "memorysystem.tool.correct_memory",
            Name = "memory_correct",
            PluginId = pluginId,
            Description = "纠正一条已有长期记忆的结论。只写入修正后的事实，不要把聊天记录贴进去。",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""memoryId"": {
            ""type"": ""integer"",
            ""description"": ""要纠正的记忆 ID""
        },
        ""content"": {
            ""type"": ""string"",
            ""description"": ""纠正后的内容，一条可复用结论""
        },
        ""title"": {
            ""type"": ""string"",
            ""description"": ""纠正后的标题，可选""
        },
        ""reason"": {
            ""type"": ""string"",
            ""description"": ""纠正原因，可选""
        }
    },
    ""required"": [""memoryId"", ""content""]
}"
        });

        ToolExtensions.Add(new DeleteMemoryToolFunction(services)
        {
            Id = "memorysystem.tool.delete_memory",
            Name = "memory_delete",
            PluginId = pluginId,
            Description = "删除一条长期记忆（软删除，检索不再返回）。",
            ParametersJsonSchema = @"
{
    ""type"": ""object"",
    ""properties"": {
        ""memoryId"": {
            ""type"": ""integer"",
            ""description"": ""要删除的记忆 ID""
        }
    },
    ""required"": [""memoryId""]
}"
        });

        RegisterThreadToolExtensions(pluginId, services);

        XTrace.Log.Debug("[MemorySystem] AI工具函数扩展点注册完成，共 {0} 个工具函数", ToolExtensions.Count);
    }

    private void RegisterThreadToolExtensions(string pluginId, IServiceProvider services)
    {
        ToolExtensions.Add(new MemoryThreadOpenToolFunction(services)
        {
            Id = "memorysystem.tool.thread_open",
            Name = "memory_thread_open",
            PluginId = pluginId,
            Description = "打开一条工作脉络（内置第二大脑）。必填 title。可选 subjectKey、workspacePath、hypothesis。用于串起终端/Git/监控/待办等多轮取证。",
            ParametersJsonSchema = """{"type":"object","properties":{"title":{"type":"string"},"subjectKey":{"type":"string"},"workspacePath":{"type":"string"},"hypothesis":{"type":"string"}},"required":["title"]}"""
        });
        ToolExtensions.Add(new MemoryThreadSearchToolFunction(services)
        {
            Id = "memorysystem.tool.thread_search",
            Name = "memory_thread_search",
            PluginId = pluginId,
            Description = "检索工作脉络。可选 keyword/query、subjectKey、workspacePath、status（Open/Active/Settled/Archived）、page、pageSize。",
            ParametersJsonSchema = """{"type":"object","properties":{"keyword":{"type":"string"},"query":{"type":"string"},"subjectKey":{"type":"string"},"workspacePath":{"type":"string"},"status":{"type":"string"},"page":{"type":"integer"},"pageSize":{"type":"integer"}}}"""
        });
        ToolExtensions.Add(new MemoryThreadGetToolFunction(services)
        {
            Id = "memorysystem.tool.thread_get",
            Name = "memory_thread_get",
            PluginId = pluginId,
            Description = "读取脉络详情（含片段列表，不含对话全文）。必填 threadId。",
            ParametersJsonSchema = """{"type":"object","properties":{"threadId":{"type":"integer"}},"required":["threadId"]}"""
        });
        ToolExtensions.Add(new MemoryThreadAddClipToolFunction(services)
        {
            Id = "memorysystem.tool.thread_add_clip",
            Name = "memory_thread_add_clip",
            PluginId = pluginId,
            Description = "向脉络追加脱敏片段。必填 threadId、sourceKind（terminal|git|monitor|todo|note|chat）、excerpt。可选 ref、note。",
            ParametersJsonSchema = """{"type":"object","properties":{"threadId":{"type":"integer"},"sourceKind":{"type":"string"},"excerpt":{"type":"string"},"ref":{"type":"string"},"note":{"type":"string"}},"required":["threadId","sourceKind","excerpt"]}"""
        });
        ToolExtensions.Add(new MemoryThreadSettleToolFunction(services)
        {
            Id = "memorysystem.tool.thread_settle",
            Name = "memory_thread_settle",
            PluginId = pluginId,
            Description = "收束脉络：写入结论并可选沉淀为长期事实（同库）。必填 threadId、conclusion。可选 writeToMemory（默认 true）、botId、projectId、workspacePath。",
            ParametersJsonSchema = """{"type":"object","properties":{"threadId":{"type":"integer"},"conclusion":{"type":"string"},"writeToMemory":{"type":"boolean"},"botId":{"type":"string"},"projectId":{"type":"string"},"workspacePath":{"type":"string"}},"required":["threadId","conclusion"]}"""
        });
        ToolExtensions.Add(new MemoryThreadLinkToolFunction(services)
        {
            Id = "memorysystem.tool.thread_link",
            Name = "memory_thread_link",
            PluginId = pluginId,
            Description = "关联外部键到脉络。必填 threadId。可选 memoryId、todoTaskKey。",
            ParametersJsonSchema = """{"type":"object","properties":{"threadId":{"type":"integer"},"memoryId":{"type":"integer"},"todoTaskKey":{"type":"string"}},"required":["threadId"]}"""
        });
    }

    private void EnsureDatabaseCreated(string dataDirectory)
    {
        try
        {
            // 插件数据目录（{数据根}/Plugins/{插件Id}），XCode 连接名 MemorySystem 的库 MemorySystem.db 落在此处。
            Directory.CreateDirectory(dataDirectory);

            // 自建表：插件实体（ConnName=MemorySystem）不在宿主 XCodeConfig.EnsureTablesCreated 的反射扫描范围内
            // （宿主建表早于插件加载时机），必须由插件自行确保表存在；否则全新库下 Memory.FindAll 会因表缺失报
            // 「SQL logic error」，进而使 AIAgent 的 /api/ai-agent/chat/memories 端点 500（正常 e2e 用全新 DB 必触发）。
            EnsureMemoryTablesCreated();

            SeedDefaultCategories();
            XTrace.Log.Info("[MemorySystem] 数据库初始化完成，路径: {0}", Path.Combine(dataDirectory, "MemorySystem.db"));
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] 数据库初始化失败: {0}", ex.Message);
        }
    }

    /// <summary>
    /// 确保 MemorySystem 连接下的 Memory / MemoryCategory 表存在（幂等）。
    /// 宿主启动时 EnsureTablesCreated 仅扫描当时已加载的程序集，插件实体不在其列，故改为插件自行建表。
    /// 与宿主同款做法：反射取静态 Meta 属性后调用其 CreateTable()（编译期 Meta 类型不暴露该方法）。
    /// 注意：必须先强制初始化 MemorySystem 连接（打开库），否则首个实体的 CreateTable 只会建空库、不建表。
    /// </summary>
    private static void EnsureMemoryTablesCreated()
    {
        // 先强制初始化连接（触发 DAL 打开/创建库），保证后续 CreateTable 在就绪连接上执行
        try
        {
            var dal = DAL.Create("MemorySystem");
            _ = dal.Db.ServerVersion;
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[MemorySystem] 连接初始化失败: {0}", ex.Message);
        }

        foreach (var entityType in new[] { typeof(Memory), typeof(MemoryCategory), typeof(ContextThread), typeof(ThreadClip) })
        {
            try
            {
                var metaProp = entityType.GetProperty("Meta", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
                var meta = metaProp?.GetValue(null);
                // 优先 Resolve（检查+创建，幂等），回退 CreateTable
                var tableMethod = meta?.GetType().GetMethod("Resolve", Type.EmptyTypes)
                    ?? meta?.GetType().GetMethod("CreateTable", Type.EmptyTypes);
                tableMethod?.Invoke(meta, null);
                XTrace.Log.Info("[MemorySystem] 确保表存在: {0}", entityType.Name);
            }
            catch (Exception ex)
            {
                XTrace.Log.Error("[MemorySystem] 建表失败（{0}）: {1}", entityType.Name, ex.Message);
            }
        }
    }

    private static void SeedDefaultCategories()
    {
        if (MemoryCategory.FindCount() > 0) return;

        var defaultCategories = new List<MemoryCategory>
        {
            new() { Name = "个人信息", Icon = "fa-user", SortOrder = 1, Description = "个人基本信息和偏好" },
            new() { Name = "工作项目", Icon = "fa-briefcase", SortOrder = 2, Description = "工作相关的记忆和项目信息" },
            new() { Name = "技能知识", Icon = "fa-lightbulb", SortOrder = 3, Description = "学到的技能和知识" },
            new() { Name = "常用工具", Icon = "fa-tools", SortOrder = 4, Description = "常用工具和工作流" },
            new() { Name = "其他", Icon = "fa-folder", SortOrder = 100, Description = "其他分类的记忆" }
        };

        foreach (var category in defaultCategories)
            category.Insert();
    }
}

public class MemorySystemMenuExtension : IMenuExtension
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PluginId { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public int Order { get; set; }
    public string? ParentId { get; set; }
    public IReadOnlyList<IMenuExtension>? Children { get; set; }
}

public abstract class MemoryToolFunctionBase : IToolFunctionExtension
{
    protected readonly IServiceProvider? _serviceProvider;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string PluginId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string ParametersJsonSchema { get; set; } = string.Empty;

    protected MemoryToolFunctionBase(IServiceProvider? serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public abstract Task<string> ExecuteAsync(string parameters);

    protected async Task RecordUsageAsync(string actionType, long durationMs, Dictionary<string, object>? metadata = null)
    {
        try
        {
            if (_serviceProvider == null) return;

            using var scope = _serviceProvider.CreateHostScope();
            var usageStatsService = scope.ServiceProvider.GetService<IUsageStatsService>();
            if (usageStatsService != null)
            {
                await usageStatsService.RecordUsageAsync(
                    PluginId,
                    Id,
                    actionType,
                    durationMs,
                    metadata);
            }
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[MemorySystem] 记录使用统计失败: {0}", ex.Message);
        }
    }

    protected IMemoryService CreateMemoryService()
    {
        // 走宿主注册的 XCode 实现（MemoryServiceXCode），与控制器 / AI 集成共用同一 MemorySystem 连接，避免双 ORM 双库。
        return _serviceProvider!.GetRequiredService<IMemoryService>();
    }

    protected static MemoryType ParseMemoryType(string? typeStr)
    {
        if (string.IsNullOrWhiteSpace(typeStr)) return MemoryType.Fact;
        return typeStr.ToLower() switch
        {
            "fact" => MemoryType.Fact,
            "preference" => MemoryType.Preference,
            "project" => MemoryType.Project,
            "personal" => MemoryType.Personal,
            "workflow" => MemoryType.Workflow,
            "skill" => MemoryType.Skill,
            _ => MemoryType.Other
        };
    }

    protected static MemoryImportance ParseImportance(string? impStr)
    {
        if (string.IsNullOrWhiteSpace(impStr)) return MemoryImportance.Medium;
        return impStr.ToLower() switch
        {
            "low" => MemoryImportance.Low,
            "medium" => MemoryImportance.Medium,
            "high" => MemoryImportance.High,
            "critical" => MemoryImportance.Critical,
            _ => MemoryImportance.Medium
        };
    }

    protected static string? ReadOptionalString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var prop) || prop.ValueKind == JsonValueKind.Null)
            return null;
        var text = prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}

public class GetRelevantMemoriesToolFunction : MemoryToolFunctionBase
{
    public GetRelevantMemoriesToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            XTrace.Log.Info("[MemorySystem] 执行 get_relevant_memories 工具函数，参数: {0}", parameters);

            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;
            var query = root.GetProperty("query").GetString() ?? string.Empty;

            int limit = 5;
            if (root.TryGetProperty("limit", out var limitProp))
                limit = limitProp.GetInt32();

            double minScore = 0.1;
            if (root.TryGetProperty("minScore", out var minScoreProp))
                minScore = minScoreProp.GetDouble();

            var service = CreateMemoryService();
            var memories = await service.GetRelevantMemoriesAsync(
                query, limit, minScore,
                ReadOptionalString(root, "botId"),
                ReadOptionalString(root, "projectId"),
                ReadOptionalString(root, "workspacePath"));

            var response = new
            {
                success = true,
                query = query,
                total = memories.Count,
                limit = limit,
                memories = memories.Select(m => new
                {
                    id = m.Id,
                    title = m.Title,
                    content = m.Content,
                    type = m.Type.ToString(),
                    importance = m.Importance.ToString(),
                    tags = m.Tags,
                    relevanceScore = m.RelevanceScore,
                    source = m.Source,
                    categoryName = m.CategoryName
                }).ToList()
            };

            var json = JsonSerializer.Serialize(response, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("get_relevant", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["queryLength"] = query.Length,
                ["resultCount"] = memories.Count
            });

            return json;
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] get_relevant_memories 执行失败: {0}", ex.Message);
            stopwatch.Stop();
            await RecordUsageAsync("get_relevant", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class AddMemoryToolFunction : MemoryToolFunctionBase
{
    public AddMemoryToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            XTrace.Log.Info("[MemorySystem] 执行 add_memory 工具函数，参数: {0}", parameters);

            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;

            var title = root.GetProperty("title").GetString() ?? string.Empty;
            var content = root.GetProperty("content").GetString() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content))
                return JsonSerializer.Serialize(new { success = false, error = "标题和内容不能为空" }, ForgeJson.Default);

            var typeStr = root.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
            var impStr = root.TryGetProperty("importance", out var impProp) ? impProp.GetString() : null;
            var source = root.TryGetProperty("source", out var sourceProp) ? sourceProp.GetString() : null;

            List<string>? tags = null;
            if (root.TryGetProperty("tags", out var tagsProp))
            {
                tags = new List<string>();
                foreach (var tag in tagsProp.EnumerateArray())
                {
                    var tagStr = tag.GetString();
                    if (!string.IsNullOrEmpty(tagStr))
                        tags.Add(tagStr);
                }
            }

            var service = CreateMemoryService();

            var request = new CreateMemoryRequest
            {
                Title = title,
                Content = content,
                Type = ParseMemoryType(typeStr),
                Importance = ParseImportance(impStr),
                Tags = tags,
                Source = source,
                BotId = ReadOptionalString(root, "botId"),
                ProjectId = ReadOptionalString(root, "projectId"),
                WorkspacePath = ReadOptionalString(root, "workspacePath")
            };

            var memory = await service.CreateAsync(request);

            var response = new
            {
                success = true,
                message = "记忆添加成功",
                memory = new
                {
                    id = memory.Id,
                    title = memory.Title,
                    content = memory.Content,
                    type = memory.Type.ToString(),
                    importance = memory.Importance.ToString(),
                    tags = memory.Tags,
                    createdAt = memory.CreatedAt
                }
            };

            var json = JsonSerializer.Serialize(response, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("add_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["memoryId"] = memory.Id,
                ["memoryType"] = memory.Type.ToString()
            });

            return json;
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] add_memory 执行失败: {0}", ex.Message);
            stopwatch.Stop();
            await RecordUsageAsync("add_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class SearchMemoriesToolFunction : MemoryToolFunctionBase
{
    public SearchMemoriesToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            XTrace.Log.Info("[MemorySystem] 执行 search_memories 工具函数，参数: {0}", parameters);

            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;

            string? keyword = null;
            if (root.TryGetProperty("keyword", out var kwProp))
                keyword = kwProp.GetString();

            string? typeStr = null;
            MemoryType? type = null;
            if (root.TryGetProperty("type", out var typeProp))
            {
                typeStr = typeProp.GetString();
                type = ParseMemoryType(typeStr);
            }

            string? tag = null;
            if (root.TryGetProperty("tag", out var tagProp))
                tag = tagProp.GetString();

            int page = 1;
            if (root.TryGetProperty("page", out var pageProp))
                page = pageProp.GetInt32();

            int pageSize = 20;
            if (root.TryGetProperty("pageSize", out var pageSizeProp))
                pageSize = pageSizeProp.GetInt32();

            var service = CreateMemoryService();

            var request = new SearchMemoryRequest
            {
                Keyword = keyword,
                Type = type,
                Tag = tag,
                Page = page,
                PageSize = pageSize,
                BotId = ReadOptionalString(root, "botId"),
                ProjectId = ReadOptionalString(root, "projectId"),
                WorkspacePath = ReadOptionalString(root, "workspacePath")
            };

            var result = await service.SearchAsync(request);

            var response = new
            {
                success = true,
                total = result.Total,
                page = result.Page,
                pageSize = result.PageSize,
                memories = result.Items.Select(m => new
                {
                    id = m.Id,
                    title = m.Title,
                    content = m.Content,
                    type = m.Type.ToString(),
                    importance = m.Importance.ToString(),
                    tags = m.Tags,
                    categoryName = m.CategoryName,
                    accessCount = m.AccessCount
                }).ToList()
            };

            var json = JsonSerializer.Serialize(response, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("search_memories", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["keyword"] = keyword ?? string.Empty,
                ["total"] = result.Total
            });

            return json;
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] search_memories 执行失败: {0}", ex.Message);
            stopwatch.Stop();
            await RecordUsageAsync("search_memories", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class UpdateMemoryToolFunction : MemoryToolFunctionBase
{
    public UpdateMemoryToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            XTrace.Log.Info("[MemorySystem] 执行 update_memory 工具函数，参数: {0}", parameters);

            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;

            var memoryId = root.GetProperty("memoryId").GetInt64();

            var service = CreateMemoryService();

            var request = new UpdateMemoryRequest();

            if (root.TryGetProperty("title", out var titleProp))
                request.Title = titleProp.GetString();

            if (root.TryGetProperty("content", out var contentProp))
                request.Content = contentProp.GetString();

            if (root.TryGetProperty("importance", out var impProp))
                request.Importance = ParseImportance(impProp.GetString());

            if (root.TryGetProperty("tags", out var tagsProp))
            {
                var tags = new List<string>();
                foreach (var tag in tagsProp.EnumerateArray())
                {
                    var tagStr = tag.GetString();
                    if (!string.IsNullOrEmpty(tagStr))
                        tags.Add(tagStr);
                }
                request.Tags = tags;
            }

            var memory = await service.UpdateAsync(memoryId, request);
            if (memory == null)
                return JsonSerializer.Serialize(new { success = false, error = "记忆不存在" }, ForgeJson.Default);

            var response = new
            {
                success = true,
                message = "记忆更新成功",
                memory = new
                {
                    id = memory.Id,
                    title = memory.Title,
                    content = memory.Content,
                    type = memory.Type.ToString(),
                    importance = memory.Importance.ToString(),
                    tags = memory.Tags
                }
            };

            var json = JsonSerializer.Serialize(response, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("update_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["memoryId"] = memoryId
            });

            return json;
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] update_memory 执行失败: {0}", ex.Message);
            stopwatch.Stop();
            await RecordUsageAsync("update_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class GetMemoryStatsToolFunction : MemoryToolFunctionBase
{
    public GetMemoryStatsToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            XTrace.Log.Info("[MemorySystem] 执行 get_memory_stats 工具函数");

            var service = CreateMemoryService();
            var stats = await service.GetStatsAsync();

            var response = new
            {
                success = true,
                stats = new
                {
                    totalMemories = stats.TotalMemories,
                    totalCategories = stats.TotalCategories,
                    todayAccessed = stats.TodayAccessed,
                    weekAccessed = stats.WeekAccessed,
                    byType = stats.ByType.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                    byImportance = stats.ByImportance.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                    recentMemories = stats.RecentMemories.Select(m => new
                    {
                        id = m.Id,
                        title = m.Title,
                        type = m.Type.ToString()
                    }).ToList(),
                    frequentlyAccessed = stats.FrequentlyAccessed.Select(m => new
                    {
                        id = m.Id,
                        title = m.Title,
                        accessCount = m.AccessCount
                    }).ToList()
                }
            };

            var json = JsonSerializer.Serialize(response, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("get_stats", stopwatch.ElapsedMilliseconds);

            return json;
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[MemorySystem] get_memory_stats 执行失败: {0}", ex.Message);
            stopwatch.Stop();
            await RecordUsageAsync("get_stats", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class CorrectMemoryToolFunction : MemoryToolFunctionBase
{
    public CorrectMemoryToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;
            var memoryId = root.GetProperty("memoryId").GetInt64();
            var content = root.TryGetProperty("content", out var contentProp) ? contentProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(content))
                return JsonSerializer.Serialize(new { success = false, error = "纠正内容不能为空" }, ForgeJson.Default);

            var service = CreateMemoryService();
            var memory = await service.CorrectAsync(memoryId, new CorrectMemoryRequest
            {
                Content = content,
                Title = ReadOptionalString(root, "title"),
                Reason = ReadOptionalString(root, "reason")
            });
            if (memory == null)
                return JsonSerializer.Serialize(new { success = false, error = "记忆不存在" }, ForgeJson.Default);

            stopwatch.Stop();
            await RecordUsageAsync("correct_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["memoryId"] = memoryId
            });
            return JsonSerializer.Serialize(new
            {
                success = true,
                message = "记忆已纠正",
                memory = new { id = memory.Id, title = memory.Title, content = memory.Content }
            }, ForgeJson.Default);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            await RecordUsageAsync("correct_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}

public class DeleteMemoryToolFunction : MemoryToolFunctionBase
{
    public DeleteMemoryToolFunction(IServiceProvider? serviceProvider) : base(serviceProvider) { }

    public override async Task<string> ExecuteAsync(string parameters)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var doc = JsonDocument.Parse(parameters);
            var root = doc.RootElement;
            var memoryId = root.GetProperty("memoryId").GetInt64();
            var service = CreateMemoryService();
            var deleted = await service.DeleteAsync(memoryId);
            stopwatch.Stop();
            await RecordUsageAsync("delete_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["memoryId"] = memoryId,
                ["deleted"] = deleted
            });
            if (!deleted)
                return JsonSerializer.Serialize(new { success = false, error = "记忆不存在" }, ForgeJson.Default);
            return JsonSerializer.Serialize(new { success = true, message = "记忆已删除", memoryId }, ForgeJson.Default);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            await RecordUsageAsync("delete_memory", stopwatch.ElapsedMilliseconds, new Dictionary<string, object>
            {
                ["error"] = ex.Message
            });
            return JsonSerializer.Serialize(new { success = false, error = ex.Message }, ForgeJson.Default);
        }
    }
}
