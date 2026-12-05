using System.Collections.Concurrent;
using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AgentHub.Entities;
using ForgeSelf.Api.Plugins.AgentHub.Models;
using ForgeSelf.Api.Plugins.AgentHub.Profiles;
using NewLife;
using NewLife.Log;
using XCode;

namespace ForgeSelf.Api.Plugins.AgentHub.Services;

/// <summary>任务状态常量（与 DelegationTask.Status 落库值一致，改动须双端同步）。</summary>
public static class TaskStatus
{
    /// <summary>已入队，等待调度</summary>
    public const String Queued = "Queued";

    /// <summary>执行中</summary>
    public const String Running = "Running";

    /// <summary>等待人工审批（G2：此态不计入执行超时预算）</summary>
    public const String AwaitingPermission = "AwaitingPermission";

    /// <summary>成功</summary>
    public const String Succeeded = "Succeeded";

    /// <summary>失败</summary>
    public const String Failed = "Failed";

    /// <summary>已取消</summary>
    public const String Cancelled = "Cancelled";

    /// <summary>执行超时</summary>
    public const String Timeout = "Timeout";

    /// <summary>被中断（宿主重启时仍在运行的任务，G5）</summary>
    public const String Interrupted = "Interrupted";

    /// <summary>终态集合</summary>
    public static readonly String[] Terminal = [Succeeded, Failed, Cancelled, Timeout, Interrupted];

    /// <summary>是否终态</summary>
    /// <param name="status">状态</param>
    /// <returns>是否终态</returns>
    public static Boolean IsTerminal(String? status)
        => status != null && Terminal.Contains(status);
}

/// <summary>委派任务视图（供 API / 工具消费）。</summary>
public class DelegationTaskDto
{
    /// <summary>主键</summary>
    public Int32 Id { get; set; }

    /// <summary>对外任务标识</summary>
    public String TaskKey { get; set; } = String.Empty;

    /// <summary>目标 agent</summary>
    public Int32 AgentId { get; set; }

    /// <summary>目标 agent 名（冗余展示）</summary>
    public String? AgentName { get; set; }

    /// <summary>交互口</summary>
    public Int32 AccessPointId { get; set; }

    /// <summary>提示词</summary>
    public String Prompt { get; set; } = String.Empty;

    /// <summary>工作目录</summary>
    public String? Cwd { get; set; }

    /// <summary>状态</summary>
    public String Status { get; set; } = TaskStatus.Queued;

    /// <summary>外部会话 id（历史字段；与 <see cref="SessionKey"/> 同值）</summary>
    public String? SessionRef { get; set; }

    /// <summary>对外 SessionKey（P3；读写均映射到 SessionRef，禁止暴露 OarSessionId）</summary>
    public String? SessionKey
    {
        get => SessionRef;
        set => SessionRef = value;
    }

    /// <summary>权限模式</summary>
    public String PermissionMode { get; set; } = "read-only";

    /// <summary>退出码</summary>
    public Int32 ExitCode { get; set; }

    /// <summary>错误分类</summary>
    public String? ErrorCode { get; set; }

    /// <summary>结果文本</summary>
    public String? ResultText { get; set; }

    /// <summary>产物 JSON</summary>
    public String? ArtifactsJson { get; set; }

    /// <summary>用量 JSON</summary>
    public String? UsageJson { get; set; }

    /// <summary>发起方</summary>
    public String? CreatedBy { get; set; }

    /// <summary>开始时间</summary>
    public DateTime StartTime { get; set; }

    /// <summary>结束时间</summary>
    public DateTime EndTime { get; set; }

    /// <summary>执行耗时（毫秒，不含审批等待）</summary>
    public Int32 ElapsedMs { get; set; }

    /// <summary>事件水位（SSE 断线续读用）</summary>
    public Int32 LastSeq { get; set; }

    /// <summary>创建时间</summary>
    public DateTime CreateTime { get; set; }

    /// <summary>错误信息（用于 tool 返回可读描述）</summary>
    public String? Message { get; set; }
}

/// <summary>创建委派任务的请求。</summary>
public class DelegationRequest
{
    /// <summary>提示词（必填）</summary>
    public String Prompt { get; set; } = String.Empty;

    /// <summary>目标 agent（为空则按 facet/tag 选路）</summary>
    public Int32? AgentId { get; set; }

    /// <summary>指定交互口（为空取默认）</summary>
    public Int32? AccessPointId { get; set; }

    /// <summary>工作目录（为空取 agent 默认）</summary>
    public String? Cwd { get; set; }

    /// <summary>权限模式（为空取 agent 默认）</summary>
    public String? PermissionMode { get; set; }

    /// <summary>续接的外部会话 id（历史字段）</summary>
    public String? SessionRef { get; set; }

    /// <summary>续接 SessionKey（P3；若同时传 SessionRef，以非空 SessionKey 优先）</summary>
    public String? SessionKey { get; set; }

    /// <summary>显式模型（为空时沿用既有 SessionKey 的模型；均未指定则不替代 Runtime 默认值）</summary>
    public String? Model { get; set; }

    /// <summary>要求的能力面（F1_Driving 等，用于选路）</summary>
    public String? Facet { get; set; }

    /// <summary>要求的擅长标签（用于选路）</summary>
    public String? Tag { get; set; }

    /// <summary>发起方（ui|agent:xxx|workflow）</summary>
    public String? CreatedBy { get; set; }

    /// <summary>是否同步等待完成（工具调用场景为 true，UI 场景通常 false）</summary>
    public Boolean Wait { get; set; }
}

/// <summary>
/// 委派运行时（design §5）：状态机、并发调度、超时、取消、事件落库。
///
/// 关键约束：
/// - 状态机 `Queued → Running ⇄ AwaitingPermission → Succeeded/Failed/Cancelled/Timeout/Interrupted`；
/// - 并发按 agent 的 MaxConcurrency（默认 1）；全局串行调度避免抢工作区；
/// - G6：同一 cwd 互斥（同目录同时只跑一个任务）；
/// - G7：cwd 必须落在白名单，非白名单直接拒绝，不进进程；
/// - G5：宿主启动时把遗留的非终态任务标 Interrupted（进程已随宿主消失）。
/// </summary>
public class DelegationRuntime
{
    private readonly IAgentRegistry _registry;
    private readonly ProfileLoader _profiles;
    private readonly PermissionBroker _permissions;
    private readonly IAgentTransportRegistry _transports;
    private readonly AgentSessionManager? _sessions;
    private readonly IProjectRegistry? _projects;

    /// <summary>正在执行的任务（taskId → 会话句柄）</summary>
    private readonly ConcurrentDictionary<Int32, AgentSession> _running = new();

    /// <summary>入队时解析的模型（taskId → model）；不新增任务表列，RunAsync 取用后即移除。</summary>
    private readonly ConcurrentDictionary<Int32, String?> _taskModels = new();

    /// <summary>正在占用的 cwd（G6 互斥）</summary>
    private readonly ConcurrentDictionary<String, Int32> _busyCwds = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<Int32, CancellationTokenSource> _taskCancellations = new();
    private readonly Object _stateGate = new();

    private static readonly JsonSerializerOptions JsonOpts = ForgeJson.Default;

    public DelegationRuntime(
        IAgentRegistry registry,
        ProfileLoader profiles,
        PermissionBroker permissions,
        IAgentTransportRegistry transports)
        : this(registry, profiles, permissions, transports, null, null)
    {
    }

    public DelegationRuntime(
        IAgentRegistry registry,
        ProfileLoader profiles,
        PermissionBroker permissions,
        IAgentTransportRegistry transports,
        AgentSessionManager? sessions,
        IProjectRegistry? projects = null)
    {
        _registry = registry;
        _profiles = profiles;
        _permissions = permissions;
        _transports = transports;
        _sessions = sessions;
        _projects = projects;
    }

    /// <summary>
    /// 启动时收尾：把库里遗留的非终态任务标为 Interrupted（G5）。
    /// 理由：宿主重启后子进程已不存在，任务不可能还在跑；不标记会永远卡在 Running。
    /// </summary>
    /// <returns>被标记的任务数</returns>
    public Int32 RecoverOrphans()
    {
        var orphans = DelegationTask.FindAllUnfinished();
        if (orphans.Count == 0) return 0;

        foreach (var task in orphans)
        {
            _taskModels.TryRemove(task.Id, out _);
            task.Status = TaskStatus.Interrupted;
            task.ErrorCode = "host_restart";
            task.EndTime = DateTime.Now;
            task.Update();
        }

        XTrace.Log.Warn("[AgentHub] 宿主重启收尾：{0} 个遗留任务已标记为 Interrupted", orphans.Count);
        return orphans.Count;
    }

    /// <summary>
    /// 创建并执行一次委派（同步等待完成）。
    /// </summary>
    /// <param name="req">委派请求</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>任务 DTO</returns>
    public async Task<DelegationTaskDto> DelegateAsync(DelegationRequest req, CancellationToken ct = default)
    {
        var task = await CreateAsync(req);
        if (task.Status == TaskStatus.Failed) return task;   // 前置校验失败（选路/目录/权限）

        return await RunAsync(task.Id, ct);
    }

    /// <summary>
    /// 创建任务（入队），不做执行。UI 场景用这个 + SSE 观察。
    /// </summary>
    /// <param name="req">委派请求</param>
    /// <returns>任务 DTO（前置校验失败时 Status=Failed + Message）</returns>
    public Task<DelegationTaskDto> CreateAsync(DelegationRequest req)
    {
        if (req.Prompt.IsNullOrWhiteSpace())
        {
            return Task.FromResult(Fail("提示词不能为空"));
        }

        // 选路
        AgentDto? agent = null;
        if (req.AgentId is > 0)
        {
            agent = _registry.Get(req.AgentId.Value);
            if (agent == null) return Task.FromResult(Fail($"agent #{req.AgentId} 不存在"));
        }
        else
        {
            var candidates = _registry.SelectCandidates(req.Facet, req.Tag);
            agent = candidates.FirstOrDefault();
            if (agent == null) return Task.FromResult(Fail("没有可用的 agent 候选（检查启用状态与交互口）"));
        }

        if (!agent.Enabled) return Task.FromResult(Fail($"agent「{agent.Name}」已停用"));

        // 交互口
        var ap = req.AccessPointId is > 0
            ? agent.AccessPoints.FirstOrDefault(p => p.Id == req.AccessPointId.Value)
            : agent.AccessPoints.FirstOrDefault(p => p.IsDefault) ?? agent.AccessPoints.FirstOrDefault();

        if (ap == null) return Task.FromResult(Fail($"agent「{agent.Name}」没有可用交互口"));

        // 工作目录白名单校验（G7 前置）
        var cwd = !req.Cwd.IsNullOrEmpty() ? req.Cwd : agent.DefaultCwd;
        var cwdCheck = ValidateCwd(agent, cwd);
        if (cwdCheck != null) return Task.FromResult(Fail(cwdCheck));

        // 权限模式
        var mode = !req.PermissionMode.IsNullOrEmpty() ? req.PermissionMode : agent.Policy.PermissionMode;
        if (AgentPolicy.IsForbiddenMode(mode))
            return Task.FromResult(Fail($"权限模式「{mode}」被禁止（不得使用无限权限模式）"));

        // 模型必须在选路阶段解析：显式值优先，否则读取既有 SessionKey；缺失时保持 Runtime 默认语义。
        var sessionKey = !req.SessionKey.IsNullOrEmpty() ? req.SessionKey : req.SessionRef;
        var rejection = GetContinuationRejection(sessionKey);
        if (rejection.Code != null) return Task.FromResult(Fail(rejection.Code!, rejection.Reason!));

        var (model, modelError) = ResolveModel(req);
        if (modelError != null) return Task.FromResult(Fail(modelError));

        var entity = new DelegationTask
        {
            AgentId = agent.Id,
            AccessPointId = ap.Id,
            Prompt = req.Prompt,
            Cwd = cwd,
            Status = TaskStatus.Queued,
            PermissionMode = mode,
            SessionRef = !req.SessionKey.IsNullOrEmpty() ? req.SessionKey : req.SessionRef,
            CreatedBy = req.CreatedBy ?? "ui"
        };

        entity.Insert();
        _taskModels[entity.Id] = model;

        // 一个目录即一个项目：agent 实际工作过的目录回流登记到宿主共享清单（来源 agent-hub），
        // sems 面板同步可见。cwd 已过白名单校验，登记失败只告警不阻断委派（清单是辅助视图）。
        RegisterProjectBackflow(cwd);

        // 落队列事件（第一个 Seq）
        AppendEvent(entity, AgentEventTypes.Meta, JsonSerializer.Serialize(new
        {
            stage = "queued",
            agent = agent.Name,
            agentId = agent.Id,
            accessPointId = ap.Id,
            cwd,
            permissionMode = mode
        }, ForgeJson.Default));

        return Task.FromResult(ToDto(entity, agent.Name));
    }

    /// <summary>
    /// 执行已入队的任务（阻塞至终态）。
    /// </summary>
    /// <param name="taskId">任务主键</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>任务 DTO</returns>
    public async Task<DelegationTaskDto> RunAsync(Int32 taskId, CancellationToken ct = default)
    {
        DelegationTask entity;
        AgentDto? agent = null;
        AgentSession? session = null;
        CancellationTokenSource? taskCts = null;
        AgentAccessPointDto? ap = null;
        IAgentTransport? transport = null;
        String cwdKey = String.Empty;
        String? model = null;
        lock (_stateGate)
        {
            // 必须在锁内重读：锁外快照可能在这段时间被取消/完成/中断，不能作为准入依据。
            var current = DelegationTask.FindById(taskId);
            if (current == null) return Fail($"任务 #{taskId} 不存在");
            entity = current;
            if (TaskStatus.IsTerminal(entity.Status))
                return ToDto(entity, _registry.Get(entity.AgentId)?.Name);
            if (_running.ContainsKey(taskId))
                return Fail("task_already_running", "同一任务已有执行实例");

            // 入队后会话也可能被关闭/中断；执行前再次校验，覆盖工具直发 DelegateAsync 的路径。
            var rejection = GetContinuationRejection(entity.SessionRef);
            if (rejection.Code != null)
            {
                Finish(entity, TaskStatus.Failed, rejection.Code!, rejection.Reason!);
                return ToDto(entity, _registry.Get(entity.AgentId)?.Name);
            }

            agent = _registry.Get(entity.AgentId);
            if (agent == null)
            {
                Finish(entity, TaskStatus.Failed, "agent_missing", "目标 agent 已被删除");
                return ToDto(entity, null);
            }

            ap = agent.AccessPoints.FirstOrDefault(p => p.Id == entity.AccessPointId);

            if (ap == null)
            {
                Finish(entity, TaskStatus.Failed, "access_point_missing", "交互口已不存在");
                return ToDto(entity, agent.Name);
            }

            // G6：同 cwd 互斥
            cwdKey = (entity.Cwd ?? String.Empty).TrimEnd('\\', '/');
            if (!cwdKey.IsNullOrEmpty() && !_busyCwds.TryAdd(cwdKey, taskId))
            {
                Finish(entity, TaskStatus.Failed, "cwd_busy",
                    $"工作目录「{entity.Cwd}」已有任务在执行（避免多进程抢同一工作区）");
                return ToDto(entity, agent.Name);
            }

            try
            {
                transport = _transports.Resolve(ap.Transport);
            }
            catch (Exception ex)
            {
                if (!cwdKey.IsNullOrEmpty())
                    _busyCwds.TryRemove(new KeyValuePair<String, Int32>(cwdKey, taskId));
                Finish(entity, TaskStatus.Failed, "transport_missing", ex.Message);
                return ToDto(entity, agent.Name);
            }

            model = _taskModels.TryGetValue(taskId, out var selectedModel) ? selectedModel : null;
            if (model == null && !entity.SessionRef.IsNullOrEmpty())
                model = _sessions?.Find(entity.SessionRef)?.Model;
            if (!model.IsNullOrEmpty()) model = model!.Trim();

            // 数据库层原子准入：只有仍为 Queued 的任务才能把状态改成 Running。
            // _running 仅覆盖本实例重复调用，不能阻止其它实例或终态写入后的旧快照重入。
            var startedAt = DateTime.Now;
            Int32 claimed;
            try
            {
                claimed = DelegationTask.Update(
                    [nameof(DelegationTask.Status), nameof(DelegationTask.StartTime)],
                    [TaskStatus.Running, startedAt],
                    [nameof(DelegationTask.Id), nameof(DelegationTask.Status)],
                    [entity.Id, TaskStatus.Queued]);
            }
            catch
            {
                if (!cwdKey.IsNullOrEmpty())
                    _busyCwds.TryRemove(new KeyValuePair<String, Int32>(cwdKey, taskId));
                throw;
            }

            if (claimed != 1)
            {
                if (!cwdKey.IsNullOrEmpty())
                    _busyCwds.TryRemove(new KeyValuePair<String, Int32>(cwdKey, taskId));

                // 条件更新绕过实体缓存；失败时清缓存后重读，确保返回真实终态而不是旧 Queued。
                DelegationTask.Meta.Cache.Clear("atomic admission rejected");
                var latest = DelegationTask.FindById(taskId);
                if (latest == null) return Fail($"任务 #{taskId} 不存在");
                if (TaskStatus.IsTerminal(latest.Status))
                    return ToDto(latest, _registry.Get(latest.AgentId)?.Name);
                return Fail("task_already_running", "同一任务已有执行实例");
            }

            _taskModels.TryRemove(taskId, out _);
            entity.Status = TaskStatus.Running;
            entity.StartTime = startedAt;
            session = new AgentSession
            {
                TaskId = entity.Id,
                AccessPointId = ap.Id,
                Kind = transport.Kind,
                SessionRef = entity.SessionRef,
                CancelSupported = ap.CancelSupported
            };
            taskCts = new CancellationTokenSource();
            _running[entity.Id] = session;
            _taskCancellations[entity.Id] = taskCts;

            try
            {
                AppendEvent(entity, AgentEventTypes.Meta, """{"stage":"running"}""");
            }
            catch
            {
                _running.TryRemove(new KeyValuePair<Int32, AgentSession>(entity.Id, session));
                _taskCancellations.TryRemove(new KeyValuePair<Int32, CancellationTokenSource>(entity.Id, taskCts));
                if (!cwdKey.IsNullOrEmpty())
                    _busyCwds.TryRemove(new KeyValuePair<String, Int32>(cwdKey, taskId));
                taskCts.Dispose();
                throw;
            }
        }

        var resultText = new System.Text.StringBuilder();
        String? previousMessageId = null;
        var hasPreviousText = false;
        var artifacts = new List<Object>();
        var usage = new Dictionary<String, Object>();
        var finalStatus = TaskStatus.Succeeded;
        String? errorCode = null;
        String? errorMessage = null;
        var errorReported = false;
        var exitCode = 0;
        var approvalWaitMs = 0L;

        try
        {
            var runReq = new AgentRunRequest
            {
                Prompt = entity.Prompt,
                Cwd = entity.Cwd,
                PermissionMode = entity.PermissionMode,
                SessionRef = entity.SessionRef,
                Model = model,
                TimeoutMs = Math.Max(1, agent.Policy.TimeoutSeconds) * 1000
            };

            using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct, taskCts.Token);
            var stream = transport.StreamAsync(ap, runReq, session, streamCts.Token);

            await foreach (var evt in stream.WithCancellation(streamCts.Token))
            {
                // 退出事件单独处理（不改状态，等循环自然结束）
                if (evt.Type == AgentEventTypes.Exit)
                {
                    exitCode = evt.ExitCode ?? 0;
                    if (!evt.Text.IsNullOrEmpty()) AppendRunEvent(entity, evt.Type, null, evt.Text);
                    continue;
                }

                // 结果文本累积（Text 事件）
                if (evt.Type == AgentEventTypes.Text && !evt.Text.IsNullOrEmpty())
                {
                    var remaining = 8000 - resultText.Length;
                    if (remaining > 0)
                    {
                        var text = evt.Text.Length > remaining ? evt.Text[..remaining] : evt.Text;
                        var hasMessageId = !String.IsNullOrWhiteSpace(evt.MessageId);
                        var sameMessage = hasMessageId && hasPreviousText
                            && String.Equals(previousMessageId, evt.MessageId, StringComparison.Ordinal);
                        var append = evt.AppendToPrevious
                            && (!hasMessageId || !hasPreviousText || sameMessage);
                        if (append) resultText.Append(text);
                        else resultText.AppendLine(text);
                        previousMessageId = evt.MessageId;
                        hasPreviousText = true;
                    }
                }

                // 产物收集（文件变更 / diff）
                if (evt.Type is AgentEventTypes.FileChange or AgentEventTypes.Diff)
                {
                    artifacts.Add(new { type = evt.Type, tool = evt.Tool, text = evt.Text });
                }

                // 会话 id 回填（供续接）
                if (session.SessionRef != null && session.SessionRef != entity.SessionRef)
                {
                    entity.SessionRef = session.SessionRef;
                }

                // 错误事件：记录但不立即终止（进程可能自己恢复）
                if (evt.Type == AgentEventTypes.Error)
                {
                    errorMessage = evt.Text;
                    if (!errorReported && !evt.Text.IsNullOrEmpty())
                    {
                        if (resultText.Length > 0) resultText.AppendLine();
                        resultText.AppendLine(evt.Text);
                        errorReported = true;
                    }
                }

                // 权限申请走生产 PermissionBroker：任务切到 AwaitingPermission，人在运行实况里逐条裁决。
                // 等待时间不计入执行耗时。超时按拒绝，由 broker 自己返回。
                if (evt.Type == AgentEventTypes.PermissionRequest)
                {
                    var waitStarted = DateTime.Now;
                    lock (_stateGate)
                    {
                        entity.Status = TaskStatus.AwaitingPermission;
                        entity.Update();
                        AppendEvent(entity, evt.Type, evt.Payload?.ToJsonString(ForgeJson.Default), evt.Text, evt.Truncated, evt.ExitCode);
                    }
                    var verdict = await _permissions.RequestAsync(
                        entity.Id,
                        entity.AgentId,
                        evt.Tool.IsNullOrEmpty() ? "unknown" : evt.Tool!,
                        evt.Text,
                        Math.Max(1, agent.Policy.ApprovalTimeoutSeconds),
                        streamCts.Token);
                    approvalWaitMs += (Int64)Math.Max(0, (DateTime.Now - waitStarted).TotalMilliseconds);
                    lock (_stateGate)
                    {
                        if (!TaskStatus.IsTerminal(entity.Status))
                        {
                            entity.Status = TaskStatus.Running;
                            entity.Update();
                        }
                    }
                    AppendRunEvent(entity, AgentEventTypes.Meta, JsonSerializer.Serialize(new
                    {
                        stage = "permission_resolved",
                        allowed = verdict.Allowed,
                        source = verdict.Source,
                        onceOnly = verdict.OnceOnly
                    }, ForgeJson.Default), verdict.Reason);
                    continue;
                }

                AppendRunEvent(entity, evt.Type, evt.Payload?.ToJsonString(ForgeJson.Default), evt.Text, evt.Truncated, evt.ExitCode);
            }

            // 判终态：取消 > 超时 > 退出码
            if (ct.IsCancellationRequested || taskCts.IsCancellationRequested)
            {
                finalStatus = TaskStatus.Cancelled;
                errorCode = "cancelled";
            }
            else if (exitCode != 0 || !errorMessage.IsNullOrEmpty())
            {
                // 上游错误分类（见 design §5：timeout / upstream_error / auth_expired / spawn_failed）
                finalStatus = TaskStatus.Failed;
                errorCode = ClassifyError(errorMessage, exitCode);
            }
        }
        catch (OperationCanceledException)
        {
            finalStatus = TaskStatus.Cancelled;
            errorCode = "cancelled";
            exitCode = -1;
        }
        catch (Exception ex)
        {
            finalStatus = TaskStatus.Failed;
            errorCode = "spawn_failed";
            errorMessage = $"{ex.GetType().Name}: {ex.Message}";
            resultText.AppendLine(errorMessage);
            XTrace.Log.Error("[AgentHub] 任务 {0} 执行异常: {1}", entity.Id, ex.Message);
        }
        finally
        {
            lock (_stateGate)
            {
                _running.TryRemove(new KeyValuePair<Int32, AgentSession>(entity.Id, session));
                _taskCancellations.TryRemove(new KeyValuePair<Int32, CancellationTokenSource>(entity.Id, taskCts));
                if (!cwdKey.IsNullOrEmpty())
                    _busyCwds.TryRemove(new KeyValuePair<String, Int32>(cwdKey, taskId));
                _permissions.CancelAll(entity.Id);

                // G2：执行耗时只算 Running 态，审批等待另记
                var elapsed = entity.StartTime.Year > 1
                    ? (Int32)Math.Max(0, (DateTime.Now - entity.StartTime).TotalMilliseconds - approvalWaitMs)
                    : 0;

                entity.ElapsedMs = elapsed;
                entity.ExitCode = (finalStatus == TaskStatus.Failed || finalStatus == TaskStatus.Cancelled) && exitCode == 0
                    ? (finalStatus == TaskStatus.Cancelled ? -1 : 1)
                    : exitCode;
                entity.ResultText = resultText.Length > 0 ? resultText.ToString()[..Math.Min(8000, resultText.Length)] : null;
                if (artifacts.Count > 0)
                    entity.ArtifactsJson = AgentJsonPayloadTruncation.TruncateArray(JsonSerializer.Serialize(artifacts, JsonOpts), 4000);
                if (usage.Count > 0) entity.UsageJson = JsonSerializer.Serialize(usage, JsonOpts);
                entity.SessionRef = session.SessionRef ?? entity.SessionRef;

                // PILOT-057B：外部回报先落终态时，进程退出不得反向覆盖。
                if (!TaskStatus.IsTerminal(entity.Status))
                    Finish(entity, finalStatus, errorCode, errorMessage);
            }
            taskCts.Dispose();
        }

        return ToDto(entity, agent.Name);
    }

    /// <summary>
    /// 取消任务：杀进程树（OneShot 的唯一手段）。
    /// </summary>
    /// <param name="taskId">任务主键</param>
    /// <returns>是否命中运行中的任务</returns>
    public async Task<Boolean> CancelAsync(Int32 taskId)
    {
        AgentSession? session = null;
        DelegationTask? entity;
        lock (_stateGate)
        {
            entity = DelegationTask.FindById(taskId);
            if (entity == null || TaskStatus.IsTerminal(entity.Status)) return false;

            if (_running.TryGetValue(taskId, out session))
            {
                if (_taskCancellations.TryGetValue(taskId, out var taskCts)) taskCts.Cancel();
            }
            else
            {
                _taskModels.TryRemove(taskId, out _);
                Finish(entity, TaskStatus.Cancelled, "cancelled", "任务在出队前被取消");
                return true;
            }
        }

        try
        {
            var transport = _transports.Resolve(session!.Kind);
            await transport.CancelAsync(session);
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[AgentHub] 取消时解析 transport 失败: {0}", ex.Message);
        }

        lock (_stateGate)
        {
            _permissions.CancelAll(taskId);
            if (!TaskStatus.IsTerminal(entity!.Status))
                AppendEvent(entity, AgentEventTypes.Meta, """{"stage":"cancelling"}""", "用户请求取消，已终止进程树");
        }
        return true;
    }

    /// <summary>取某任务的事件列表（供详情页回放）。</summary>
    /// <param name="taskId">任务主键</param>
    /// <param name="fromSeq">起始序号（不含；0 表示全部）</param>
    /// <returns>事件列表</returns>
    public static IReadOnlyList<DelegationEvent> ListEvents(Int32 taskId, Int32 fromSeq = 0)
        => fromSeq > 0
            ? DelegationEvent.FindAfterSeq(taskId, fromSeq).ToList()
            : DelegationEvent.FindAllByTaskId(taskId).ToList();

    /// <summary>按任务标识（TaskKey）取任务。</summary>
    /// <param name="taskKey">任务标识</param>
    /// <returns>DTO；不存在返回 null</returns>
    public DelegationTaskDto? GetByKey(String taskKey)
    {
        if (taskKey.IsNullOrEmpty()) return null;

        var entity = DelegationTask.FindByTaskKey(taskKey);
        return entity == null ? null : ToDto(entity, _registry.Get(entity.AgentId)?.Name);
    }

    /// <summary>
    /// 按任务标识把委派任务标记为「已由外部回报完成」（PILOT-057B）。
    /// 先到先得：已终态的任务不改写（不覆盖进程侧的超时/失败判定，也不被其覆盖）。
    /// </summary>
    /// <param name="taskKey">任务标识</param>
    /// <returns>是否实际标记（不存在或已终态返回 false）</returns>
    public Boolean CompleteByKey(String taskKey)
    {
        if (taskKey.IsNullOrEmpty()) return false;

        lock (_stateGate)
        {
            var entity = DelegationTask.FindByTaskKey(taskKey);
            if (entity == null || TaskStatus.IsTerminal(entity.Status)) return false;

            _taskModels.TryRemove(entity.Id, out _);
            entity.Status = TaskStatus.Succeeded;
            entity.ErrorCode = null;
            entity.ExitCode = 0;
            entity.EndTime = DateTime.Now;
            entity.Update();

            AppendEvent(entity, AgentEventTypes.Exit, JsonSerializer.Serialize(new
            {
                status = TaskStatus.Succeeded,
                errorCode = (String?)null,
                message = "已由执行回报标记完成（回报优先于进程退出判定）",
                exitCode = 0
            }, ForgeJson.Default), "已由执行回报标记完成");

            XTrace.Log.Info("[AgentHub] 任务 {0} 已由外部回报标记完成（{1}）", entity.Id, taskKey);
            return true;
        }
    }

    /// <summary>按主键取任务。</summary>
    /// <param name="id">主键</param>
    /// <returns>DTO；不存在返回 null</returns>
    public DelegationTaskDto? Get(Int32 id)
    {
        var entity = DelegationTask.FindById(id);
        return entity == null ? null : ToDto(entity, _registry.Get(entity.AgentId)?.Name);
    }

    /// <summary>任务列表（可按状态过滤）。</summary>
    /// <param name="status">状态（空表示全部）</param>
    /// <param name="limit">条数上限</param>
    /// <returns>DTO 列表</returns>
    public IReadOnlyList<DelegationTaskDto> List(String? status, Int32 limit = 50)
    {
        var max = Math.Max(1, limit);
        var list = status.IsNullOrEmpty()
            ? DelegationTask.FindAll(null, DelegationTask._.Id.Desc(), null, 0, max)
            : DelegationTask.FindAll(DelegationTask._.Status == status, DelegationTask._.Id.Desc(), null, 0, max);

        var result = new List<DelegationTaskDto>(list.Count);
        foreach (var entity in list)
        {
            result.Add(ToDto(entity, _registry.Get(entity.AgentId)?.Name));
        }

        return result;
    }

    /// <summary>统计（供 UI 概览）。</summary>
    /// <returns>状态 → 数量</returns>
    public static Dictionary<String, Int32> Stats()
    {
        var stats = new Dictionary<String, Int32>();
        foreach (var status in new[] { TaskStatus.Queued, TaskStatus.Running, TaskStatus.AwaitingPermission })
        {
            stats[status] = (Int32)DelegationTask.FindCount(DelegationTask._.Status == status);
        }

        stats["Total"] = (Int32)DelegationTask.FindCount();
        return stats;
    }

    /// <summary>写入一条事件（自动累加 Seq 并更新任务水位）。</summary>
    /// <param name="task">任务实体</param>
    /// <param name="type">事件类型</param>
    /// <param name="payloadJson">载荷 JSON</param>
    /// <param name="text">文本（无 payload 时用）</param>
    /// <param name="truncated">是否截断</param>
    /// <param name="exitCode">退出码（Exit 事件用）</param>
    /// <returns>事件实体</returns>
    private DelegationEvent AppendRunEvent(
        DelegationTask task,
        String type,
        String? payloadJson = null,
        String? text = null,
        Boolean truncated = false,
        Int32? exitCode = null)
    {
        lock (_stateGate) return AppendEvent(task, type, payloadJson, text, truncated, exitCode);
    }

    public static DelegationEvent AppendEvent(
        DelegationTask task,
        String type,
        String? payloadJson = null,
        String? text = null,
        Boolean truncated = false,
        Int32? exitCode = null)
    {
        var seq = DelegationEvent.GetMaxSeq(task.Id) + 1;

        var json = payloadJson ?? (text != null ? JsonSerializer.Serialize(new { text }, JsonOpts) : null);

        if (exitCode != null)
        {
            json = JsonSerializer.Serialize(new { text, exitCode }, JsonOpts);
        }

        // DB 字段 PayloadJson 上限 4000 字符；只截断内容并包装成合法 JSON，不能切开 JSON 语法。
        const Int32 MaxPayloadLength = 4000;
        if (json != null && json.Length > MaxPayloadLength)
        {
            (json, truncated) = AgentJsonPayloadTruncation.Truncate(json, MaxPayloadLength);
            truncated = true;
        }

        var evt = new DelegationEvent
        {
            TaskId = task.Id,
            Seq = seq,
            Type = type,
            PayloadJson = json,
            Truncated = truncated
        };

        evt.Insert();

        task.LastSeq = seq;
        task.Update();

        return evt;
    }

    /// <summary>写终态并落 Exit 事件。</summary>
    private static void Finish(DelegationTask entity, String status, String? errorCode, String? message)
    {
        entity.Status = status;
        entity.ErrorCode = errorCode;
        entity.EndTime = DateTime.Now;
        if (entity.StartTime.Year > 1 && entity.ElapsedMs == 0)
        {
            entity.ElapsedMs = (Int32)Math.Max(0, (entity.EndTime - entity.StartTime).TotalMilliseconds);
        }
        entity.Update();

        AppendEvent(entity, AgentEventTypes.Exit, JsonSerializer.Serialize(new
        {
            status,
            errorCode,
            message,
            exitCode = entity.ExitCode
        }, ForgeJson.Default), message);
    }

    /// <summary>解析显式模型或既有 SessionKey 模型；空白显式值视为调用错误。</summary>
    private (String? Model, String? Error) ResolveModel(DelegationRequest req)
    {
        if (req.Model != null)
        {
            if (req.Model.IsNullOrWhiteSpace()) return (null, "模型不能为空白字符串");
            return (req.Model.Trim(), null);
        }

        var sessionKey = !req.SessionKey.IsNullOrEmpty() ? req.SessionKey : req.SessionRef;
        if (sessionKey.IsNullOrEmpty() || _sessions == null) return (null, null);
        var model = _sessions.Find(sessionKey)?.Model;
        return (model.IsNullOrWhiteSpace() ? null : model!.Trim(), null);
    }

    private (String? Code, String? Reason) GetContinuationRejection(String? sessionKey)
    {
        if (sessionKey.IsNullOrEmpty() || _sessions == null) return (null, null);
        return AgentSessionManager.GetTerminalRejection(_sessions.Find(sessionKey));
    }

    /// <summary>工作目录白名单校验（G7：危险目录直接拒绝，不进进程）。</summary>
    /// <param name="agent">agent</param>
    /// <param name="cwd">目标目录</param>
    /// <returns>错误信息；通过返回 null</returns>
    private static String? ValidateCwd(AgentDto agent, String? cwd)
    {
        if (cwd.IsNullOrEmpty())
        {
            // 无 cwd 用进程当前目录，此时不给写权限，仅允许只读
            return null;
        }

        if (!Directory.Exists(cwd)) return $"工作目录不存在：{cwd}";

        var policy = agent.Policy;
        var allowed = policy.AllowedCwds.Count > 0
            ? policy.AllowedCwds
            : (!agent.DefaultCwd.IsNullOrEmpty() ? [agent.DefaultCwd] : []);

        if (allowed.Count == 0) return null;   // 未配置白名单 = 不限制（首版宽松，可后续收紧）

        var normalized = Path.GetFullPath(cwd).TrimEnd('\\', '/');
        foreach (var dir in allowed)
        {
            if (dir.IsNullOrEmpty()) continue;
            var root = Path.GetFullPath(dir).TrimEnd('\\', '/');
            if (normalized.Equals(root, StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return $"工作目录「{cwd}」不在 agent「{agent.Name}」的白名单内";
    }

    /// <summary>上游错误分类（用于 UI 给出可操作提示）。</summary>
    private static String ClassifyError(String? message, Int32 exitCode)
    {
        if (message.IsNullOrEmpty()) return $"exit_{exitCode}";

        var m = message.ToLowerInvariant();
        if (m.Contains("not logged in") || m.Contains("unauthorized") || m.Contains("401") || m.Contains("api key"))
            return "auth_expired";
        if (m.Contains("timeout") || m.Contains("timed out")) return "timeout";
        if (m.Contains("no such file") || m.Contains("not found") || m.Contains("enoent")) return "spawn_failed";
        if (m.Contains("rate limit") || m.Contains("429") || m.Contains("overloaded")) return "upstream_busy";
        if (m.Contains("billing") || m.Contains("quota") || m.Contains("payment") || m.Contains("credit"))
            return "upstream_billing";

        return "upstream_error";
    }

    /// <summary>实体 → DTO。</summary>
    private static DelegationTaskDto ToDto(DelegationTask e, String? agentName) => new()
    {
        Id = e.Id,
        TaskKey = e.TaskKey,
        AgentId = e.AgentId,
        AgentName = agentName,
        AccessPointId = e.AccessPointId,
        Prompt = e.Prompt,
        Cwd = e.Cwd,
        Status = e.Status,
        SessionRef = e.SessionRef,
        PermissionMode = e.PermissionMode,
        ExitCode = e.ExitCode,
        ErrorCode = e.ErrorCode,
        ResultText = e.ResultText,
        ArtifactsJson = e.ArtifactsJson,
        UsageJson = e.UsageJson,
        CreatedBy = e.CreatedBy,
        StartTime = e.StartTime,
        EndTime = e.EndTime,
        ElapsedMs = e.ElapsedMs,
        LastSeq = e.LastSeq,
        CreateTime = e.CreateTime,
        Message = e.ErrorCode.IsNullOrEmpty() ? null : $"[{e.ErrorCode}] {e.ErrorCode switch
        {
            "auth_expired" => "外部 agent 登录态失效，请先在终端重新登录",
            "spawn_failed" => "进程启动失败，检查可执行文件路径",
            "cwd_busy" => "该工作目录已有任务在执行",
            "timeout" => "执行超时",
            "cancelled" => "任务已取消",
            "host_restart" => "宿主重启导致中断",
            _ => "任务失败"
        }}"
    };

    /// <summary>构造一个「前置失败」的 DTO（不落库）。</summary>
    private static DelegationTaskDto Fail(String message) => new()
    {
        Status = TaskStatus.Failed,
        Message = message,
        CreateTime = DateTime.Now
    };

    private static DelegationTaskDto Fail(String code, String message) => new()
    {
        Status = TaskStatus.Failed,
        ErrorCode = code,
        Message = message,
        CreateTime = DateTime.Now
    };

    /// <summary>
    /// 工作目录回流宿主项目登记表（<see cref="IProjectRegistry"/>，来源 agent-hub）。
    /// 接缝可选（宿主未 seed 时跳过）；登记失败只告警——项目清单是辅助视图，不得阻断委派本身。
    /// </summary>
    private void RegisterProjectBackflow(String? cwd)
    {
        if (cwd.IsNullOrEmpty()) return;
        try
        {
            _projects?.Register(cwd, "agent-hub", out _);
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[AgentHub] 工作目录登记失败（不影响委派）{0}: {1}", cwd, ex.Message);
        }
    }
}
