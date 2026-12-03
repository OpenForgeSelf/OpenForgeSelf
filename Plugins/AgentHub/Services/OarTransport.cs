using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AgentHub.Models;
using NewLife;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.AgentHub.Services;

/// <summary>
/// OAR RuntimeWorker 传输实现（P2/P3）。经共享 <see cref="OarWorkerClient"/> 开会话/prompt/事件/取消。
/// Kind = <c>Oar</c>；AccessPoint.RuntimeId 必填。
/// </summary>
public sealed class OarTransport : IAgentTransport
{
    private readonly OarWorkerClient _client;
    private readonly AgentSessionManager _sessions;
    private readonly AgentRuntimeEventStore _eventStore;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Int32, String> _taskSessions = new();

    // 只按完整字段名剥离，避免误删 usage.inputTokens/outputTokens 等正常协议计数字段。
    private static readonly HashSet<String> SensitivePayloadFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "oarSessionId", "oar_session_id", "authorization", "proxyAuthorization", "auth", "authentication",
        "token", "accessToken", "access_token", "refreshToken", "refresh_token", "idToken", "id_token",
        "sessionToken", "session_token", "bearerToken", "apiKey", "api_key", "apiSecret", "secret",
        "secretKey", "password", "passwd", "cookie", "setCookie", "clientSecret", "privateKey",
        "credential", "credentials", "x-api-key"
    };

    public OarTransport(OarWorkerClient client, AgentSessionManager sessions, AgentRuntimeEventStore eventStore)
    {
        _client = client;
        _sessions = sessions;
        _eventStore = eventStore;
    }

    public String Kind => "Oar";

    public async IAsyncEnumerable<AgentEvent> StreamAsync(
        AgentAccessPointDto ap,
        AgentRunRequest req,
        AgentSession session,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var runtimeId = ap.RuntimeId;
        if (runtimeId.IsNullOrEmpty())
        {
            yield return AgentEvent.FromError("Oar 交互口缺少 RuntimeId");
            yield break;
        }

        var started = await _client.EnsureStartedAsync(ct).ConfigureAwait(false);
        if (!started || !_client.IsAvailable)
        {
            yield return AgentEvent.FromError(
                "OAR Worker 不可用: " + (_client.UnavailableReason ?? "未启动"));
            yield break;
        }

        OarSessionOpenResult? open = null;
        String? openError = null;
        try
        {
            open = await _client.OpenSessionAsync(runtimeId, req.Cwd, model: req.Model, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            openError = $"session.open 失败（运行时 {runtimeId}，模型 {req.Model ?? "未指定"}）: " + ex.Message;
            if (ex is OarWorkerRpcException rpc && rpc.ErrorData is { } data)
            {
                var detail = ReadOpenDiagnostic(data);
                if (!detail.IsNullOrEmpty()) openError += "；" + detail;
            }
        }

        if (openError != null)
        {
            yield return AgentEvent.FromError(openError);
            yield break;
        }

        var opened = open!;
        session.SessionRef = opened.SessionKey;
        session.Kind = Kind;
        session.CancelSupported = true;
        _taskSessions[session.TaskId] = opened.SessionKey;

        try
        {
            try
            {
                _sessions.Open(
                    agentId: ap.AgentId,
                    accessPointId: ap.Id,
                    transport: Kind,
                    runtimeId: runtimeId,
                    oarSessionId: opened.OarSessionId,
                    cwd: req.Cwd,
                    model: req.Model,
                    generation: opened.Generation,
                    sessionKey: opened.SessionKey);
            }
            catch (Exception ex)
            {
                XTrace.Log.Warn("[OarTransport] Session 落库失败（继续执行）: {0}", ex.Message);
            }

            // 用户未显式选模型时，运行时的实际模型要趁 Worker 会话存活回写（回合结束即 dispose）。
            await PersistReportedModelAsync(opened.SessionKey, req.Model).ConfigureAwait(false);

            yield return AgentEvent.FromText($"session={opened.SessionKey}", AgentEventTypes.Meta);
            TryAppendRecord(opened.SessionKey, "session.open", JsonSerializer.Serialize(new
            {
                runtimeId,
                model = req.Model
            }, ForgeJson.Default), session.TaskId);

            var buffered = await RunPromptBufferedAsync(
                    _client,
                    _eventStore,
                    opened.SessionKey,
                    req.Prompt ?? String.Empty,
                    session.TaskId,
                    req.TimeoutMs > 0 ? req.TimeoutMs : 600_000,
                    ct)
                .ConfigureAwait(false);
            foreach (var ev in buffered)
                yield return ev;
        }
        finally
        {
            _taskSessions.TryRemove(new KeyValuePair<Int32, String>(session.TaskId, opened.SessionKey));
            await PersistReportedModelAsync(opened.SessionKey, req.Model).ConfigureAwait(false);
            try
            {
                await _client.DisposeSessionAsync(opened.SessionKey, CancellationToken.None).ConfigureAwait(false);
                _sessions.Close(opened.SessionKey);
            }
            catch (Exception ex)
            {
                XTrace.Log.Debug("[OarTransport] dispose session: {0}", ex.Message);
            }
        }
    }

    /// <summary>
    /// 用户未显式选择模型时，读取 Worker <c>session.status</c> 报告的实际模型并落库。
    /// 必须在 <c>session.dispose</c> 前调用；失败只降级为「模型未记录」，不影响回合结果。
    /// </summary>
    private async Task PersistReportedModelAsync(String sessionKey, String? requestedModel)
    {
        if (!requestedModel.IsNullOrEmpty()) return;

        try
        {
            var status = await _client.SessionStatusAsync(sessionKey, CancellationToken.None).ConfigureAwait(false);
            if (status.ValueKind != JsonValueKind.Object) return;

            var model = ReadReportedModel(status);
            if (model.IsNullOrEmpty()) return;

            if (_sessions.FillModelIfEmpty(sessionKey, model))
                XTrace.Log.Info("[OarTransport] 已回写运行时实际模型: {0}", model);
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[OarTransport] 读取运行时模型失败（忽略）: {0}", ex.Message);
        }
    }

    /// <summary>Worker 的 <c>model</c> 是 <c>{value, seq}</c> 折叠对象；兼容早期裸字符串形态。</summary>
    private static String? ReadReportedModel(JsonElement status)
    {
        if (!status.TryGetProperty("model", out var el)) return null;
        if (el.ValueKind == JsonValueKind.String) return el.GetString();
        if (el.ValueKind == JsonValueKind.Object
            && el.TryGetProperty("value", out var value)
            && value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }

    private static String ReadOpenDiagnostic(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) return String.Empty;
        var parts = new List<String>();
        var pending = new Queue<(JsonElement Node, Int32 Depth)>();
        pending.Enqueue((data, 0));
        while (pending.Count > 0)
        {
            var (node, depth) = pending.Dequeue();
            if (node.ValueKind != JsonValueKind.Object || depth > 4) continue;
            if (node.TryGetProperty("exitCode", out var exit) && exit.ValueKind != JsonValueKind.Null)
                parts.Add($"退出码 {exit}");
            foreach (var key in new[] { "message", "method", "code", "detail", "syscall", "path" })
            {
                if (!node.TryGetProperty(key, out var value)) continue;
                var text = value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : value.ValueKind is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False
                        ? value.ToString()
                        : null;
                if (!text.IsNullOrEmpty()) parts.Add(text);
            }
            if (node.TryGetProperty("stderr", out var stderr) && stderr.ValueKind == JsonValueKind.String)
            {
                var text = (stderr.GetString() ?? String.Empty).Trim();
                if (!text.IsNullOrEmpty()) parts.Add(text.Length > 1200 ? text[..1200] + "…" : text);
            }
            foreach (var key in new[] { "cause", "error", "data", "native" })
            {
                if (!node.TryGetProperty(key, out var nested) || depth >= 4) continue;
                if (nested.ValueKind == JsonValueKind.Object)
                    pending.Enqueue((nested, depth + 1));
                else if (nested.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in nested.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.Object)
                            pending.Enqueue((item, depth + 1));
                }
            }
        }
        return String.Join("；", parts.Distinct().Where(p => !p.IsNullOrEmpty()));
    }

    private void TryAppendRecord(String sessionKey, String type, String? payload, Int32 taskId)
    {
        try { _eventStore.Append(sessionKey, type, payload, taskId: taskId); }
        catch (Exception ex) { XTrace.Log.Warn("[OarTransport] Record 落库失败: {0}", ex.Message); }
    }

    /// <summary>把 OAR 原始事件归一化；SSE 与 Record 共用递归脱敏，不吞正常未知协议字段。</summary>
    internal static AgentEvent MapOarEvent(JsonElement payload)
    {
        var ev = payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("event", out var eventNode)
            && eventNode.ValueKind == JsonValueKind.Object
                ? eventNode
                : default;

        var kind = ReadString(ev, "kind") ?? ReadString(ev, "type") ?? "oar_event";
        var normalizedKind = kind.Trim().ToLowerInvariant();
        var failedTurn = normalizedKind == "turn_ended" && IsFailedOutcome(ev);
        var type = failedTurn ? AgentEventTypes.Error : normalizedKind switch
        {
            "text" or "text_delta" or "assistant" or "assistant_message" or "agent_message" or "content" => AgentEventTypes.Text,
            "thought" or "reasoning" or "thinking" => AgentEventTypes.Thought,
            "tool_call" or "tool_use" or "toolcall" or "function_call" or "tool_call_started"
                or "tool_call_input" or "tool_call_input_delta" => AgentEventTypes.ToolCall,
            "tool_result" or "function_result" or "tool_output" or "tool_call_ended" => AgentEventTypes.ToolResult,
            "error" or "failure" or "failed" => AgentEventTypes.Error,
            "permission" or "permission_request" or "request_permission" => AgentEventTypes.PermissionRequest,
            _ => AgentEventTypes.Meta
        };

        String? text = null;
        if (failedTurn)
            text = ReadTurnFailureText(ev);
        else if (type == AgentEventTypes.Text)
            text = ReadContentText(ev);
        else if (type is AgentEventTypes.Thought or AgentEventTypes.Error or AgentEventTypes.PermissionRequest)
            text = ReadContentText(ev) ?? ReadString(ev, "error") ?? ReadString(ev, "reason");

        return new AgentEvent
        {
            Type = type,
            Text = text,
            AppendToPrevious = normalizedKind == "text_delta",
            MessageId = ReadString(ev, "messageId") ?? ReadString(ev, "message_id")
                ?? ReadString(payload, "messageId") ?? ReadString(payload, "message_id"),
            Tool = ReadString(ev, "tool") ?? ReadString(ev, "toolName") ?? ReadString(ev, "name"),
            Payload = SanitizeOarPayload(payload)
        };
    }

    internal static JsonNode? SanitizeOarPayload(JsonElement payload)
    {
        var node = JsonNode.Parse(payload.GetRawText());
        StripSensitiveFields(node);
        return node;
    }

    private static void StripSensitiveFields(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            foreach (var property in obj.ToArray())
            {
                if (SensitivePayloadFields.Contains(property.Key))
                    obj.Remove(property.Key);
                else
                    StripSensitiveFields(property.Value);
            }
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array)
                StripSensitiveFields(item);
        }
    }

    private static Boolean IsFailedOutcome(JsonElement ev)
    {
        return ev.ValueKind == JsonValueKind.Object
            && ev.TryGetProperty("outcome", out var outcome)
            && outcome.ValueKind == JsonValueKind.Object
            && (String.Equals(ReadString(outcome, "kind"), "failed", StringComparison.OrdinalIgnoreCase)
                || String.Equals(ReadString(outcome, "kind"), "aborted", StringComparison.OrdinalIgnoreCase));
    }

    private static String ReadTurnFailureText(JsonElement ev)
    {
        var outcome = ev.GetProperty("outcome");
        var failure = ReadString(outcome, "failure");
        var reason = ReadString(outcome, "reason");
        var detail = String.Join(": ", new[] { failure, reason }.Where(s => !s.IsNullOrWhiteSpace()).Distinct(StringComparer.Ordinal));
        if (detail.IsNullOrWhiteSpace()) detail = "Agent 执行失败";
        if (outcome.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.Number && status.TryGetInt32(out var code))
            detail += $"（HTTP {code}）";
        return detail;
    }

    internal static Boolean BelongsToSession(JsonElement payload, String sessionKey)
    {
        return payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("sessionKey", out var key)
            && String.Equals(key.GetString(), sessionKey, StringComparison.Ordinal);
    }

    private static String? ReadContentText(JsonElement element, Int32 depth = 0)
    {
        if (depth > 5) return null;
        if (element.ValueKind == JsonValueKind.String) return element.GetString();
        if (element.ValueKind == JsonValueKind.Array)
        {
            var parts = element.EnumerateArray()
                .Select(item => ReadContentText(item, depth + 1))
                .Where(part => !part.IsNullOrEmpty())
                .ToArray();
            return parts.Length > 0 ? String.Join("\n", parts) : null;
        }
        if (element.ValueKind != JsonValueKind.Object) return null;
        var direct = ReadString(element, "text");
        if (direct != null) return direct;
        if (TryGetTextProperty(element, "content", out var content)) return ReadContentText(content, depth + 1);
        if (TryGetTextProperty(element, "message", out var message)) return ReadContentText(message, depth + 1);
        return null;
    }

    private static Boolean TryGetTextProperty(JsonElement element, String name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out value)
            && value.ValueKind is JsonValueKind.String or JsonValueKind.Object or JsonValueKind.Array;
    }

    private static String? ReadString(JsonElement element, String name)
    {
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty(name, out var value)
            || value.ValueKind != JsonValueKind.String)
            return null;
        return value.GetString();
    }

    internal static (Boolean Terminal, Boolean Failed) CaptureOarTurnEvent(
        JsonElement payload,
        String sessionKey,
        System.Collections.Concurrent.ConcurrentQueue<AgentEvent> eventQueue)
    {
        if (!BelongsToSession(payload, sessionKey)) return (false, false);
        String? type = null;
        if (payload.TryGetProperty("event", out var ev) && ev.ValueKind == JsonValueKind.Object)
        {
            if (ev.TryGetProperty("kind", out var kindEl)) type = kindEl.GetString();
            else if (ev.TryGetProperty("type", out var typeEl)) type = typeEl.GetString();
        }
        type ??= "oar_event";

        var evt = MapOarEvent(payload);
        eventQueue.Enqueue(evt);
        return (OarPromptTurnGate.IsTerminalEventType(type), evt.Type == AgentEventTypes.Error);
    }

    private static async Task<List<AgentEvent>> RunPromptBufferedAsync(
        OarWorkerClient client,
        AgentRuntimeEventStore eventStore,
        String sessionKey,
        String prompt,
        Int32 taskId,
        Int32 timeoutMs,
        CancellationToken ct)
    {
        var results = new List<AgentEvent>();
        var eventQueue = new System.Collections.Concurrent.ConcurrentQueue<AgentEvent>();
        var terminalEventSeen = 0;
        var turnFailed = 0;
        void OnSessionEvent(JsonElement payload)
        {
            try
            {
                if (!BelongsToSession(payload, sessionKey)) return;
                var captured = CaptureOarTurnEvent(payload, sessionKey, eventQueue);
                if (captured.Terminal)
                    System.Threading.Interlocked.Exchange(ref terminalEventSeen, 1);
                if (captured.Failed)
                    System.Threading.Interlocked.Exchange(ref turnFailed, 1);
                String? type = null;
                if (payload.TryGetProperty("event", out var ev) && ev.ValueKind == JsonValueKind.Object)
                {
                    if (ev.TryGetProperty("kind", out var kindEl)) type = kindEl.GetString();
                    else if (ev.TryGetProperty("type", out var typeEl)) type = typeEl.GetString();
                }
                type ??= "oar_event";
                try { eventStore.Append(sessionKey, type, SanitizeOarPayload(payload)?.ToJsonString(ForgeJson.Default), taskId: taskId); }
                catch { }
            }
            catch { }
        }

        client.SessionEventReceived += OnSessionEvent;
        try
        {
            var outcome = await client.PromptAsync(sessionKey, prompt, ct).ConfigureAwait(false);
            while (eventQueue.TryDequeue(out var queued)) results.Add(queued);

            if (!outcome.Accepted)
            {
                results.Add(AgentEvent.FromError($"prompt 被拒: {outcome.Code} {outcome.Reason}".Trim()));
                try
                {
                    eventStore.Append(sessionKey, "prompt.reject",
                        JsonSerializer.Serialize(new { code = outcome.Code, reason = outcome.Reason }, ForgeJson.Default), taskId: taskId);
                }
                catch { }
                results.Add(new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 1 });
                return results;
            }

            if (!outcome.Reason.IsNullOrEmpty())
            {
                results.Add(AgentEvent.FromText(outcome.Reason!, AgentEventTypes.Meta));
                try { eventStore.Append(sessionKey, "prompt.ok", outcome.Reason, taskId: taskId); }
                catch { }
            }

            var settle = await OarPromptTurnGate.WaitUntilSettledAsync(
                    getStatus: token => client.SessionStatusAsync(sessionKey, token),
                    terminalEventSeen: () => System.Threading.Volatile.Read(ref terminalEventSeen) == 1,
                    pollInterval: OarPromptTurnGate.DefaultPollInterval,
                    timeout: TimeSpan.FromMilliseconds(Math.Max(1, timeoutMs)),
                    ct: ct)
                .ConfigureAwait(false);

            while (eventQueue.TryDequeue(out var late)) results.Add(late);

            if (!settle.Ok)
            {
                if (settle.Reason == OarTurnSettleReason.TimedOut)
                {
                    results.Add(AgentEvent.FromError($"timeout waiting for OAR turn settle after {timeoutMs}ms"));
                    try { await client.ControlAsync(sessionKey, "abort", CancellationToken.None).ConfigureAwait(false); }
                    catch (Exception abortEx) { XTrace.Log.Debug("[OarTransport] settle timeout abort: {0}", abortEx.Message); }
                    results.Add(new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = -1 });
                }
                else
                {
                    results.Add(AgentEvent.FromError("cancelled"));
                    results.Add(new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = -1 });
                }
                return results;
            }

            try { eventStore.Append(sessionKey, "prompt.settled", JsonSerializer.Serialize(new { reason = settle.Reason }, ForgeJson.Default), taskId: taskId); }
            catch { }
            results.Add(new AgentEvent
            {
                Type = AgentEventTypes.Exit,
                ExitCode = System.Threading.Volatile.Read(ref turnFailed) == 1 ? 1 : 0
            });
        }
        catch (OperationCanceledException)
        {
            results.Add(AgentEvent.FromError("cancelled"));
            results.Add(new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = -1 });
        }
        catch (Exception ex)
        {
            results.Add(AgentEvent.FromError(ex.Message));
            results.Add(new AgentEvent { Type = AgentEventTypes.Exit, ExitCode = 1 });
        }
        finally
        {
            client.SessionEventReceived -= OnSessionEvent;
        }
        return results;
    }

    public async Task CancelAsync(AgentSession session)
    {
        if (!_taskSessions.TryGetValue(session.TaskId, out var key) || key.IsNullOrEmpty())
            key = session.SessionRef;
        if (key.IsNullOrEmpty()) return;
        if (!_client.IsAvailable) return;
        try { await _client.ControlAsync(key, "abort").ConfigureAwait(false); }
        catch (Exception ex) { XTrace.Log.Warn("[OarTransport] abort 失败: {0}", ex.Message); }
    }
}
