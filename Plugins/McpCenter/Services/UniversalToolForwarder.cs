using System.Text.Json;
using System.Text.Json.Nodes;
using ForgeSelf.Api.Plugins.McpCenter.Services.McpClient;
using ForgeSelf.Abstractions;
using ForgeSelf.Core;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.McpCenter.Services;

/// <summary>转发结果：text 为放入 MCP 文本内容块的原文；IsError 标记结果语义（MCP tools/call 的 isError）。</summary>
public sealed class ForwardResult
{
    public required string Text { get; init; }
    public bool IsError { get; init; }
}

/// <summary>
/// 万能工具转发器（MCP 中心对外唯一工具）：解析 {tool, parameters}。
/// 路由（v2.1.0）：
///   tool 以 "mcp." 开头（mcp.&lt;服务器id&gt;.&lt;工具名&gt;）→ 转发外部 MCP 服务器会话（v2.1.0 外部 MCP 客户端接入）；
///   其余 → 经宿主 IToolRegistry 分发（v2.0.0 行为不变）。
/// 结果原样透传。语义对齐 031 UniversalTool（防自引用 / 未知工具预检带已注册数量 / 失败负载原样透传 / 软依赖 ctx.Get&lt;IToolRegistry&gt;），
/// 但**不注册**进宿主注册表（避免与本插件 PublicTools 的 universal_tool 同名冲突——2026-10-28 归属迁移前是避免与 AIAgent 的同名工具冲突；本类只被 MCP tools/call 处理器消费）。
/// </summary>
/// <remarks>
/// v2.10.0 可观测性（面板 #100/#103/#104）：
/// ① 统一错误信封（#103）：本插件生成的错误一律 <c>{success:false, error:"&lt;message&gt;", code:"&lt;稳定错误码&gt;", details:{...}}</c>，
///    error 保持字符串（兼容期老消费方按文本读不破），code/details 新增；宿主工具失败负载在网关边界归一化
///    （原负载保全进 details.payload，不丢字段）；外部会话 isError 文本同样归一化并置 IsError=true（与内部失败语义对齐）。
/// ② unknown tool 相近名（#100）：编辑距离 top-1（<see cref="ToolNameSimilarity"/>，全名+末段双口径），
///    候选 = 宿主注册表全部工具名 + 已连接外部服务器全部工具全名。
/// ③ dropped 参数告警（#103）：顶层未识别字段 + 目标工具 schema 未声明的参数键显式列警告
///    （<see cref="ToolParamGuard"/>，成功负载注入 warnings 数组，失败信封进 details.dropped）。
/// </remarks>
public sealed class UniversalToolForwarder
{
    /// <summary>对外暴露的工具名（tools/list 唯一条目）。</summary>
    public const string ToolName = "universal_tool";

    private readonly IContext _ctx;
    private readonly McpClientManager _clientManager;

    public UniversalToolForwarder(IContext ctx, McpClientManager clientManager)
    {
        _ctx = ctx;
        _clientManager = clientManager;
    }

    /// <summary>对外工具的定义（MCP tools/list 契约）。</summary>
    public static string ToolDefinitionJson => """
        {
          "name": "universal_tool",
          "description": "万能工具网关：对外唯一入口，按名转发调用本项目已注册的全部工具与已接入的外部 MCP 服务器工具。入参 {tool: 工具名, parameters: 该工具的参数对象}，返回目标工具结果的原样 JSON，失败返回统一错误信封 {success:false, error:'<message>', code:'<错误码>', details:{...}}（code 为稳定错误码如 TOOL_NOT_FOUND/EXECUTION_FAILED/CIRCUIT_OPEN；details 可含 closest 最相近工具名、dropped 未生效参数、熔断状态等）。不可调用自身。找工具先搜索、搜不到再枚举：不确定工具名时先调 {tool: 'search_tools', parameters: {keyword: '能力词或名词根', limit: 可选，默认 8}} 按工具名与说明打分检索，返回最匹配的 top-N 及参数形态（可用工具含已连接的外部 MCP 工具），命中即可按名调用；检索无果（或提示无此工具、search_tools 不可用）时再用 {tool: 'list_tools'} 全量枚举兜底（名称/说明/参数格式，可按关键字过滤），然后按名调用；不要一上来就全量枚举。外部 MCP 服务器工具：tool 传 mcp.<服务器id>.<工具名>（如 mcp.deepwiki.search），需先在 MCP 中心界面连接该服务器——连接后其工具会以 mcp. 前缀全名出现在 search_tools / list_tools 结果里（source=mcp-external）。",
          "inputSchema": {
            "type": "object",
            "properties": {
              "tool": {
                "type": "string",
                "description": "目标工具名：裸名（如 read_file / write_file / run_terminal_command）走本项目工具注册表；mcp.<服务器id>.<工具名>（如 mcp.deepwiki.search）走外部 MCP 服务器。不确定工具名时先调 search_tools 检索，检索无果再调 list_tools 枚举。"
              },
              "parameters": {
                "type": "object",
                "description": "目标工具的参数（按目标工具 schema 传对象；无参工具可省略或传 {}；未声明的键会在响应 warnings 中告警）"
              },
              "_purpose": {
                "type": "string",
                "description": "可选：本次调用的一句话目的，用于审计追溯（不会传给目标工具）"
              }
            },
            "required": ["tool"]
          }
        }
        """;

    /// <summary>
    /// 执行一次万能工具转发。入参为 MCP tools/call 的 arguments（JSON 对象原文，缺失传空串）。
    /// 返回结果文本（目标工具结果 JSON 原文 / 统一错误信封 JSON）与是否错误标记。
    /// </summary>
    public async Task<ForwardResult> ForwardAsync(string argumentsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson);
            var root = doc.RootElement;
            var toolName = (root.TryGetProperty("tool", out var t) ? t.GetString() : null) ?? string.Empty;

            // AC3（#103）：顶层未识别字段显式告警（此前静默丢弃）；_purpose 为审计目的参数，属识别字段
            var topDropped = new List<string>();
            foreach (var prop in root.EnumerateObject())
            {
                if (!prop.Name.Equals("tool", StringComparison.Ordinal)
                    && !prop.Name.Equals("parameters", StringComparison.Ordinal)
                    && !prop.Name.Equals(ToolPurpose.Key, StringComparison.Ordinal))
                {
                    topDropped.Add(prop.Name);
                }
            }

            var paramJson = "{}";
            JsonElement? paramElement = null; // parameters 为对象（或字符串内解析出的对象）时供 schema 守卫比对
            var warnings = new List<string>();
            if (topDropped.Count > 0)
            {
                warnings.Add($"入参存在未识别的顶层字段，已忽略：{string.Join("、", topDropped)}（universal_tool 契约字段仅 tool/parameters）");
            }

            if (root.TryGetProperty("parameters", out var p))
            {
                if (p.ValueKind == JsonValueKind.String)
                {
                    // 兼容模型误传字符串形态：内容须是 JSON 对象原文
                    var raw = p.GetString() ?? "{}";
                    paramJson = raw;
                    try
                    {
                        using var inner = JsonDocument.Parse(raw);
                        if (inner.RootElement.ValueKind == JsonValueKind.Object)
                        {
                            paramElement = inner.RootElement.Clone(); // 脱离 using 生命周期
                        }
                        else
                        {
                            warnings.Add("parameters 为字符串但内容不是 JSON 对象，已按原文透传（建议直接传对象）");
                        }
                    }
                    catch (JsonException jex)
                    {
                        warnings.Add($"parameters 为字符串但内容不是合法 JSON（{jex.Message}），已按原文透传（建议直接传对象）");
                    }
                }
                else if (p.ValueKind == JsonValueKind.Object)
                {
                    paramJson = p.GetRawText();
                    paramElement = p.Clone();
                }
                else if (p.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    // 此前静默按 {} 处理（AC3：不再静默）
                    warnings.Add($"parameters 须为 JSON 对象（收到 {p.ValueKind}），已按空参数处理");
                }
            }

            // 审计目的（_purpose）：顶层优先，parameters 内嵌次之（模型两种位置都可能传）；
            // 剥离后不再透传（目标工具 schema 未声明该键，不剥离会误报 dropped 告警）
            var (cleanParamJson, nestedPurpose) = ToolPurpose.Extract(paramJson);
            var purpose = ExtractTopLevelPurpose(root) ?? nestedPurpose;
            if (cleanParamJson != paramJson && paramElement.HasValue)
            {
                // parameters 内剥过键：同步重建守卫比对用的对象快照
                try
                {
                    using var cleaned = JsonDocument.Parse(cleanParamJson);
                    if (cleaned.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        paramElement = cleaned.RootElement.Clone();
                    }
                }
                catch (JsonException)
                {
                    // 重建失败保持原快照：守卫多一条告警，不影响执行
                }
            }
            paramJson = cleanParamJson;

            if (string.IsNullOrWhiteSpace(toolName))
            {
                var emptyDetails = new Dictionary<string, object?> { ["expectedShape"] = "{tool: 工具名, parameters: 参数对象}" };
                if (topDropped.Count > 0) emptyDetails["dropped"] = topDropped;
                return Err("工具名为空：入参需 {tool: 工具名, parameters: 参数对象}", McpErrorCodes.InvalidInput, emptyDetails);
            }

            // 防自引用（防递归耗 tokens）
            if (toolName.Trim().Equals(ToolName, StringComparison.OrdinalIgnoreCase))
            {
                XTrace.Log.Warn("[McpCenter] universal_tool 拒绝自引用");
                return Err($"{ToolName} cannot invoke itself", McpErrorCodes.SelfReference);
            }

            // v2.1.0 外部 MCP 客户端路由：mcp.<服务器id>.<工具名> → 外部会话转发（不依赖宿主注册表）
            if (toolName.StartsWith(McpClientManager.ExternalPrefix, StringComparison.Ordinal))
            {
                return await ForwardExternalAsync(toolName, paramJson, paramElement, warnings);
            }

            // 软依赖注册表，按名分发（预检 unknown 带已注册数量）
            var registry = _ctx.Get<IToolRegistry>();
            if (registry == null)
            {
                return Err("IToolRegistry 未注册到插件上下文", McpErrorCodes.RegistryUnavailable);
            }

            var targetTool = registry.GetTool(toolName);
            if (targetTool == null)
            {
                return UnknownToolError(registry, toolName, warnings);
            }

            // AC3（#103）：目标工具 schema 未声明的参数键 → dropped 告警（内部工具 schema 即声明真源）
            if (paramElement.HasValue)
            {
                var undeclared = ToolParamGuard.FindUndeclaredParameters(targetTool.ParametersJsonSchema, paramElement.Value);
                if (undeclared.Count > 0)
                {
                    warnings.Add($"参数 {string.Join("、", undeclared)} 未被目标工具 '{toolName}' 的参数 schema 声明，可能被忽略（请核对参数名，可用 search_tools/list_tools 查看该工具的参数形态）");
                }
            }

            // 经宿主六闸门分发核执行（pre-execute 三态/守卫/事件链/统计在宿主侧生效；B9 迁 ExecuteAsync）
            var result = await registry.ExecuteAsync(new ToolExecution
            {
                CallId = string.Empty,
                ToolName = toolName,
                ArgsJson = paramJson,
                Purpose = purpose,
                SessionId = string.Empty
            });
            if (result.Success)
            {
                return Succeed(result.Result, warnings);
            }

            // 失败：宿主错误负载在网关边界归一化为统一信封（原负载保全进 details.payload，不丢字段，#103 AC1）
            return NormalizeFailure(toolName, result.Result, result.ErrorMessage, origin: "host-tool");
        }
        catch (JsonException jex)
        {
            XTrace.Log.Error("[McpCenter] universal_tool 入参解析失败: {0}", jex.Message);
            return Err("入参必须是 JSON：{tool: 工具名, parameters: 参数对象}，" + jex.Message, McpErrorCodes.InvalidInput);
        }
        catch (Exception ex)
        {
            XTrace.Log.Error("[McpCenter] universal_tool 执行失败: {0}", ex.Message);
            return Err(ex.Message, McpErrorCodes.InternalError);
        }
    }

    /// <summary>从 universal_tool 入参顶层提取 _purpose（字符串且非空才认，与 ToolPurpose 单源同规则）。</summary>
    private static string? ExtractTopLevelPurpose(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (!root.TryGetProperty(ToolPurpose.Key, out var p) || p.ValueKind != JsonValueKind.String) return null;
        var s = p.GetString()?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        return s.Length > 200 ? s[..200] : s;
    }

    /// <summary>统一错误信封序列化（#103 AC1）：success/error/code/details 四键恒齐，error=message 字符串（兼容期）。</summary>
    private static ForwardResult Err(string message, string code, object? details = null) =>
        new()
        {
            Text = JsonSerializer.Serialize(
                new Dictionary<string, object?>
                {
                    ["success"] = false,
                    ["error"] = message,
                    ["code"] = code,
                    ["details"] = details ?? new Dictionary<string, object?>()
                },
                ForgeJson.Default),
            IsError = true
        };

    /// <summary>
    /// unknown tool 错误（#100 AC2）：打分 top 建议（ToolSearchScorer 单源，t_20bc15cf D7）之外，
    /// 追加编辑距离 top-1 最相近注册名（候选含外部已连接工具全名——漏 mcp. 前缀的笔误靠末段距离命中）。
    /// </summary>
    private ForwardResult UnknownToolError(IToolRegistry registry, string toolName, List<string> warnings)
    {
        var allTools = registry.GetAllTools().ToList();
        var n = allTools.Count;

        var candidates = new List<string>(allTools.Select(t => t.Name));
        try
        {
            candidates.AddRange(_clientManager.ConnectedSessions()
                .SelectMany(s => s.GetTools())
                .Select(t => t.FullName)
                .Where(full => !string.IsNullOrWhiteSpace(full)));
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[McpCenter] unknown tool 相近名候选聚合外部工具失败（不影响错误返回）: {0}", ex.Message);
        }

        var closest = ToolNameSimilarity.FindClosest(toolName, candidates);
        var hint = ToolSearchHints(allTools, toolName);
        var closestText = closest != null
            ? $"；最相近已注册工具：'{closest.Name}'（编辑距离 {closest.Distance}）"
            : string.Empty;

        XTrace.Log.Info("[McpCenter] universal_tool 未知工具：{0}（已注册 {1} 个，closest={2}）",
            toolName, n, closest?.Name ?? "-");

        var details = new Dictionary<string, object?> { ["registeredCount"] = n };
        if (closest != null)
        {
            details["closest"] = closest.Name;
            details["closestDistance"] = closest.Distance;
        }
        if (warnings.Count > 0) details["dropped"] = warnings;

        return Err($"unknown tool '{toolName}'（已注册 {n} 个，可用工具名见各工具说明）{hint}{closestText}",
            McpErrorCodes.ToolNotFound, details);
    }

    /// <summary>
    /// 外部 MCP 工具转发：tool 形如 mcp.&lt;服务器id&gt;.&lt;工具名&gt;（命名空间内不含点，拆分与跨插件契约
    /// <see cref="McpExternalGatewayAdapter"/> 同源：<see cref="McpExternalToolNames.TrySplit"/>）。
    /// 未连接/传输失败/熔断打开 → isError + 统一错误信封；会话 isError 文本归一化（IsError=true，与内部语义对齐）。
    /// </summary>
    private async Task<ForwardResult> ForwardExternalAsync(
        string toolName, string paramJson, JsonElement? paramElement, List<string> warnings)
    {
        if (!McpExternalToolNames.TrySplit(toolName, out var serverId, out var externalTool))
        {
            return Err($"外部工具名格式应为 mcp.<服务器id>.<工具名>（当前: {toolName}；例如 mcp.deepwiki.search）",
                McpErrorCodes.InvalidInput, new Dictionary<string, object?> { ["tool"] = toolName });
        }

        try
        {
            var text = await _clientManager.CallExternalAsync(serverId, externalTool, paramJson, CancellationToken.None);

            // 会话层 isError 文本（{success:false, error:...}，由 McpClientSession.CallToolAsync 包装）→ 归一化 + IsError=true
            if (LooksLikeFailurePayload(text))
            {
                return NormalizeFailure(toolName, text, errorMessage: null, origin: "mcp-external",
                    extra: new Dictionary<string, object?> { ["serverId"] = serverId, ["externalTool"] = externalTool },
                    fallbackCode: McpErrorCodes.ExternalExecutionFailed);
            }

            // AC3：外部工具 schema（会话 tools/list 快照）未声明的参数键 → dropped 告警
            if (paramElement.HasValue)
            {
                var schemaJson = _clientManager.GetTools(serverId)
                    .FirstOrDefault(t => t.Name == externalTool)?.InputSchemaJson;
                var undeclared = ToolParamGuard.FindUndeclaredParameters(schemaJson, paramElement.Value);
                if (undeclared.Count > 0)
                {
                    warnings.Add($"参数 {string.Join("、", undeclared)} 未被外部工具 '{toolName}' 的参数 schema 声明，可能被忽略（该服务器 schema 以连接时 tools/list 快照为准）");
                }
            }

            return Succeed(text, warnings);
        }
        catch (McpClientException ex)
        {
            XTrace.Log.Warn("[McpCenter] 外部 MCP 工具调用失败 {0}: {1}", toolName, ex.Message);
            return Err(ex.Message, ex.Code ?? McpErrorCodes.ExternalCallFailed,
                new Dictionary<string, object?> { ["serverId"] = serverId, ["externalTool"] = externalTool });
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[McpCenter] 外部 MCP 工具调用失败 {0}: {1}", toolName, ex.Message);
            return Err(ex.Message, McpErrorCodes.ExternalCallFailed,
                new Dictionary<string, object?> { ["serverId"] = serverId, ["externalTool"] = externalTool });
        }
    }

    /// <summary>
    /// 失败负载归一化（#103 AC1）：宿主工具 / 外部会话的失败负载统一为网关信封。
    /// 负载为 JSON 对象时原样保全进 details.payload（不丢字段）；message 取负载内 error/error.message/errorMessage，
    /// 缺失回退宿主 errorMessage；code 取负载内 error.code，缺省 <paramref name="fallbackCode"/>。
    /// </summary>
    private static ForwardResult NormalizeFailure(
        string toolName, string? resultPayload, string? errorMessage, string origin,
        Dictionary<string, object?>? extra = null, string fallbackCode = McpErrorCodes.ExecutionFailed)
    {
        var details = new Dictionary<string, object?>(extra ?? new Dictionary<string, object?>())
        {
            ["tool"] = toolName,
            ["origin"] = origin
        };

        string message;
        var code = fallbackCode;

        if (!string.IsNullOrWhiteSpace(resultPayload))
        {
            try
            {
                using var doc = JsonDocument.Parse(resultPayload);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    details["payload"] = JsonNode.Parse(resultPayload); // 原负载保全（含工具自有结构化错误字段）

                    if (doc.RootElement.TryGetProperty("error", out var err))
                    {
                        if (err.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(err.GetString()))
                        {
                            message = err.GetString()!;
                        }
                        else if (err.ValueKind == JsonValueKind.Object)
                        {
                            message = err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                                ? (m.GetString() ?? string.Empty)
                                : string.Empty;
                            if (err.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String
                                && !string.IsNullOrWhiteSpace(c.GetString()))
                            {
                                code = c.GetString()!;
                            }
                        }
                        else
                        {
                            message = string.Empty;
                        }
                    }
                    else if (doc.RootElement.TryGetProperty("errorMessage", out var em) && em.ValueKind == JsonValueKind.String)
                    {
                        message = em.GetString() ?? string.Empty;
                    }
                    else
                    {
                        message = string.Empty;
                    }
                }
                else
                {
                    message = resultPayload.Trim(); // 非 JSON 对象失败负载：文本即消息
                }
            }
            catch (JsonException)
            {
                message = resultPayload.Trim();
            }
        }
        else
        {
            message = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            message = string.IsNullOrWhiteSpace(errorMessage) ? "目标工具执行失败" : errorMessage!;
        }

        return new ForwardResult { Text = SerializeError(message, code, details), IsError = true };
    }

    private static string SerializeError(string message, string code, object? details) =>
        JsonSerializer.Serialize(
            new Dictionary<string, object?>
            {
                ["success"] = false,
                ["error"] = message,
                ["code"] = code,
                ["details"] = details
            },
            ForgeJson.Default);

    /// <summary>负载是否为 {success:false,...} 失败形态（外部会话 isError 包装 / 宿主失败负载通判）。</summary>
    private static bool LooksLikeFailurePayload(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return false;
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("success", out var s)
                && s.ValueKind == JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>成功回传：无告警逐字透传（既有契约）；有 dropped 告警则注入 warnings 数组（AC3 不静默）。</summary>
    private static ForwardResult Succeed(string payload, List<string> warnings)
    {
        if (warnings.Count == 0)
        {
            return new ForwardResult { Text = payload, IsError = false };
        }

        var injected = TryInjectWarnings(payload, warnings);
        if (injected == null)
        {
            // 负载不可注入（非 JSON 对象）：告警只在日志可见（不能破坏非对象负载），记录留痕
            XTrace.Log.Warn("[McpCenter] universal_tool dropped 告警未能注入非对象负载: {0}", string.Join("; ", warnings));
            return new ForwardResult { Text = payload, IsError = false };
        }
        return new ForwardResult { Text = injected, IsError = false };
    }

    /// <summary>向 JSON 对象负载注入/追加 warnings 数组；不可解析/非对象返回 null（负载原样保留）。</summary>
    private static string? TryInjectWarnings(string payload, List<string> warnings)
    {
        try
        {
            if (JsonNode.Parse(payload) is not JsonObject obj) return null;

            if (obj["warnings"] is JsonArray existing)
            {
                foreach (var w in warnings)
                {
                    existing.Add(JsonValue.Create(w));
                }
            }
            else
            {
                obj["warnings"] = new JsonArray(warnings.Select(w => JsonValue.Create(w)).ToArray());
            }
            return obj.ToJsonString(ForgeJson.Default);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 未知工具错误追加的搜索提示（输入2·2026-10-13）：打分与 search_tools 同源（<c>ToolSearchScorer</c>，
    /// 分词 + 三面 Id/Name/Description，卡 t_20bc15cf D7 单源化——原自包含打分复刻已删，防行为分叉）。
    /// 先用 search_tools，检索无果再 list_tools；McpCenter 自身没有独立 search 工具时，
    /// 这段提示引导外部客户端用 list_tools(keyword) 过滤枚举。
    /// </summary>
    private static string ToolSearchHints(IEnumerable<IToolFunctionExtension> tools, string toolName)
    {
        try
        {
            var scored = ToolSearchScorer.Search(tools, toolName, 3);

            return scored.Count > 0
                ? $"did you mean: {string.Join(" / ", scored.Select(x => x.Tool.Name))}？（先 search_tools/list_tools(keyword) 检索，避免全量枚举）"
                : "（可 list_tools 按关键字过滤枚举全部工具）";
        }
        catch
        {
            // 建议生成失败不能吞掉原本的 unknown 错误封套
            return string.Empty;
        }
    }
}
