using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AIAgent.Entities;
using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.MafLoop;
using ForgeSelf.Api.Plugins.AIAgent.Services.ToolFunctions;
using NewLife.Data;
using NewLife.Log;
using XCode;
using ForgeSelf.Core;

namespace ForgeSelf.Api.Plugins.AIAgent.Services;

/// <summary>
/// 单步执行结果（B7 自 StepRunLoopService 迁入：编排器出口容器，供落库与决策）。
/// </summary>
public class StepRunResult
{
    /// <summary>LLM 调 complete_step 完成。</summary>
    public bool Completed { get; set; }

    /// <summary>complete_step 声明的产出。</summary>
    public string? Output { get; set; }

    /// <summary>LLM 调 request_help 或回合收束未出口卡住。</summary>
    public bool Stuck { get; set; }

    /// <summary>卡住原因（request_help.reason 原文 / 挂起或收束说明）。</summary>
    public string? StuckReason { get; set; }

    /// <summary>运行异常失败。</summary>
    public bool Failed { get; set; }

    /// <summary>失败错误信息。</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>本步 token 用量汇总。</summary>
    public long TokensUsed { get; set; }

    /// <summary>本步工具调用轨迹（名/参数摘要/结果摘要/成败）。</summary>
    public List<StepToolCallTrace> ToolCalls { get; set; } = new();

    /// <summary>组装给 LLM 的上下文（InputJson 落库用）。</summary>
    public string? InputJson { get; set; }
}

/// <summary>单步工具调用轨迹项（ToolCallsJson 落库用）。</summary>
public class StepToolCallTrace
{
    public string Name { get; set; } = string.Empty;
    public string? ArgumentsSummary { get; set; }
    public string? ResultSummary { get; set; }
    public bool Success { get; set; } = true;
}

public interface IRunOrchestratorService
{
    /// <summary>创建并驱动一次计划驱动执行（SSE 流）：建 Run → 规划 → 逐步执行 → 终局合成。</summary>
    IAsyncEnumerable<AgentLoopEvent> RunAsync(RunRequest request, CancellationToken ct);

    /// <summary>使用已确认的计划直接执行，不再重新规划（确认前不得进入）。</summary>
    IAsyncEnumerable<AgentLoopEvent> ExecuteConfirmedPlanAsync(RunRequest request, AgentPlan plan, CancellationToken ct);

    /// <summary>从当前步骤继续执行（重试语义，SSE 流）；仅 Status ∈ {Stuck, Failed} 允许。</summary>
    IAsyncEnumerable<AgentLoopEvent> ResumeAsync(long id, CancellationToken ct);

    /// <summary>以同 Plan 新建 Run 从头执行。</summary>
    Task<AgentRunDto?> RestartAsync(long id);

    /// <summary>取消（置 Cancelled；终态拒绝）。</summary>
    Task<AgentRunDto?> CancelAsync(long id);

    /// <summary>人工介入（skip/override）卡住步骤并推进。</summary>
    Task<AgentRunDto?> InterveneAsync(long id, int stepIndex, InterveneRequest request);

    /// <summary>Run 列表（分页，RetrieveTotalCount=true；status 为空=不过滤）。</summary>
    Task<AgentRunListResponse> ListRunsAsync(string? sessionId, AgentRunStatus? status, int page, int pageSize);

    /// <summary>Run 摘要 DTO。</summary>
    Task<AgentRunDto?> GetRunAsync(long id);

    /// <summary>Run 详情（含步骤列表）。</summary>
    Task<AgentRunDetailResponse?> GetRunDetailAsync(long id);
}

/// <summary>
/// 计划驱动执行引擎主控（tasks.md T015，design.md §5；B7 薄壳化）：
/// RunAsync/ResumeAsync 共享 <see cref="ExecuteStepsCoreAsync"/> 步骤循环——每步骤经统一
/// 循环引擎（B5 起唯一运行时 MafTaskLoopAgent）状态机跑一个 turn（出口工具 complete_step/request_help 声明出口）；
/// InterveneAsync 映射 skip/override/steer（design.md D6 + B7 语义统一）；
/// 状态迁移统一走 <see cref="RunStateMachine"/>。
/// </summary>
public class RunOrchestratorService : IRunOrchestratorService
{
    private static readonly JsonSerializerOptions PlanJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// SSE 结构化 payload 序列化选项（camelCase，对齐前端 http.ts 解析约定）：
    /// plan_created/step_started/step_completed/run_stuck 的内层 JSON 必须 camelCase，
    /// 否则前端拿到的 stepIndex/plan.steps 为 undefined（实测 NaN 步骤/目标不显示，029 联调踩坑）。
    /// PILOT-051：补 UnsafeRelaxedJsonEscaping——默认转义会把中文写成 \uXXXX（SSE/PlanJson 不可读，
    /// 目标模式判据/未达成报告在日志与事件里全是转义串）；payload 以 UTF-8 text/event-stream 直出，
    /// 前端 JSON.parse 行为不变。
    /// </summary>
    private static readonly JsonSerializerOptions SsePayloadOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IPlanGeneratorService _planGenerator;
    private readonly IAIAgentService _aiAgentService;
    private readonly IAgentRegistryService? _agentRegistry;
    private readonly IContext? _ctx;
    private readonly RunFlowToolSet? _runFlowTools;
    private readonly IInbox? _inboxOverride;
    private readonly TimeSpan? _stepTimeout;
    private readonly IChatModelResolver? _modelResolver;
    private readonly GoalPursuitService? _goalPursuitOverride;
    private readonly IRunVerifyService? _runVerifyOverride;
    private ISessionStore? _runEventStore;

    /// <summary>权限策略服务（B4 软依赖）：Run 会话→Agent 记忆用；缺席跳过（不影响 Run 流程）。</summary>
    private IPermissionProfileService? _permissionProfiles => _permissionProfilesOverride ?? _ctx?.Get<IPermissionProfileService>();
    private readonly IPermissionProfileService? _permissionProfilesOverride;

    /// <summary>目标评估器（PILOT-051 FR-3）：显式注入（测试）优先，否则经 Cordis 懒解析 provider 注册表构造。</summary>
    private GoalPursuitService GoalPursuit => _goalPursuitOverride
        ?? new GoalPursuitService(_ctx?.Get<IAIProviderRegistry>(), _ctx?.Get<ILlmProxyPipeline>());

    /// <summary>宿主收件箱（B7 软依赖）：优先显式注入（测试），否则经 Cordis 上下文运行期懒解析。</summary>
    private IInbox? Inbox => _inboxOverride ?? _ctx?.Get<IInbox>();

    /// <summary>
    /// B7 切片 2 起的装配面：编排器薄壳化——步骤执行改由统一循环引擎状态机承担
    /// （每 029 步骤 = 一个 turn），本类只做「建 Run → 规划 → 逐步派发 → 出口判定 → 落库 → 终局合成」。
    /// </summary>
    /// <param name="planGenerator">规划阶段（scratch-session submit_plan 出口，B7 统一循环）。</param>
    /// <param name="aiAgentService">统一循环入口：CreateAgent 产出循环引擎状态机实例（B5 起唯一运行时 MafTaskLoopAgent）。</param>
    /// <param name="agentRegistry">Agent 人设注册表（可选，人格注入用）。</param>
    /// <param name="ctx">Cordis 上下文（可选；用于运行期懒解析宿主 <see cref="IInbox"/>——插件子容器不含宿主契约）。</param>
    /// <param name="runFlowTools">029 特殊工具集（complete_step/request_help schema 经 AgentOptions.ExtraTools 挂载）。</param>
    /// <param name="inbox">宿主收件箱显式注入（测试用；生产走 ctx 懒解析）。</param>
    /// <param name="stepTimeout">单步骤超时覆盖（默认 300s，可经 AIAgent_StepTimeoutSeconds 环境变量配置；测试可缩短）。</param>
    /// <param name="modelResolver">对话模型解析（可选；缺失时保持旧行为——空模型交给 AIAgent 侧回退）。</param>
    /// <param name="runVerify">Run 级 Verify 校验器（B2② 测试注入面；缺省经 ctx 懒解析工作区构造）。</param>
    /// <param name="sessionStore">Run 级事件会话日志（B2② 测试注入面；缺省经 ctx 懒解析）。</param>
    /// <param name="permissionProfiles">权限策略服务（B4 测试注入面；缺省经 ctx 懒解析，缺席跳过记忆）。</param>
    public RunOrchestratorService(
        IPlanGeneratorService planGenerator,
        IAIAgentService aiAgentService,
        IAgentRegistryService? agentRegistry = null,
        IContext? ctx = null,
        RunFlowToolSet? runFlowTools = null,
        IInbox? inbox = null,
        TimeSpan? stepTimeout = null,
        IChatModelResolver? modelResolver = null,
        GoalPursuitService? goalPursuit = null,
        IRunVerifyService? runVerify = null,
        ISessionStore? sessionStore = null,
        IPermissionProfileService? permissionProfiles = null)
    {
        _planGenerator = planGenerator;
        _aiAgentService = aiAgentService;
        _agentRegistry = agentRegistry;
        _ctx = ctx;
        _runFlowTools = runFlowTools;
        _inboxOverride = inbox;
        _stepTimeout = stepTimeout;
        _modelResolver = modelResolver;
        _goalPursuitOverride = goalPursuit;
        _runVerifyOverride = runVerify;
        _runEventStore = sessionStore;
        _permissionProfilesOverride = permissionProfiles;
    }

    /// <summary>
    /// Run 级 Verify 校验器（B2②）：显式注入（测试）优先，否则经 Cordis 上下文懒解析工作区构造。
    /// </summary>
    private IRunVerifyService RunVerify => _runVerifyOverride
        ?? new RunVerifyService(_ctx?.Get<IProjectWorkspaceService>());

    /// <summary>
    /// 宿主会话事件日志（B2② 软依赖）：ExitCriteria / 收据事件落 <c>run:{runId}</c> 会话，
    /// 与步骤 Agent 的 sessionId 约定一致；缺席（部分测试装配）时只写 XTrace，不落事件。
    /// </summary>
    private ISessionStore? RunEventStore => _runEventStore ??= _ctx?.Get<ISessionStore>();
    /// <summary>
    /// 解析本次执行使用的模型（有序链；<see cref="_modelResolver"/> 缺席时原样返回，保持旧语义）。
    /// 返回 null = 无可用模型，调用方必须明确报错而不是继续跑（禁止静默降级）。
    /// </summary>
    private async Task<string?> ResolveChatModelAsync(string? requested, CancellationToken ct)
        => _modelResolver == null ? requested : await _modelResolver.ResolveAsync(requested, ct);

    /// <inheritdoc />
    public async IAsyncEnumerable<AgentLoopEvent> RunAsync(RunRequest request, [EnumeratorCancellation] CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.TaskInput))
        {
            yield return new AgentLoopEvent { Type = "error", Content = "任务原文（taskInput）不能为空" };
            yield break;
        }

        // 0. 模型解析（有序链）：无可用模型直接明确报错，不建 Run、不进入规划（避免「空模型 → 上游空流 → 误判 Stuck」）。
        // 解析器缺席（仅测试装配）时保持旧语义：空模型交给 AIAgent 侧回退。
        var chatModelId = await ResolveChatModelAsync(request.ChatModelId, ct);
        if (_modelResolver != null && string.IsNullOrWhiteSpace(chatModelId))
        {
            XTrace.Log.Warn("[RunOrchestrator] 无可用对话模型，拒绝创建执行（Agent={0}）", request.AgentId);
            yield return new AgentLoopEvent
            {
                Type = "error",
                Content = "未找到可用对话模型：请到「AI 模型」设置启用至少一个对话模型后再试。"
            };
            yield break;
        }

        // 1. 建 Run（Pending → Planning）。
        var run = CreateRun(request);
        run.Insert();
        // B4：记忆 Run 会话→Agent（权限策略按 Agent 匹配用；键与步骤执行的 sessionId 约定一致）
        try { _permissionProfiles?.RememberSessionAgent(RunSessionId(run), run.AgentId); }
        catch { /* 记忆失败不影响 Run 流程 */ }
        XTrace.Log.Info("[RunOrchestrator] 新建执行 Run {0}（Agent={1}），进入规划", run.Id, run.AgentId);

        // 2. 规划：有/无工作流 → submit_plan 提交 Plan。
        AgentPlan plan = null!;
        string? planError = null;
        var planningStopwatch = System.Diagnostics.Stopwatch.StartNew();   // B9-3：规划耗时元数据
        try
        {
            plan = await _planGenerator.GeneratePlanAsync(run, request.WorkflowId, chatModelId, ct);
        }
        catch (Exception ex)
        {
            run.Status = (int)AgentRunStatus.Failed;
            run.Update();
            XTrace.Log.Error("[RunOrchestrator] 规划失败（Run {0}）: {1}", run.Id, ex);
            planError = $"规划失败: {ex.Message}";
        }
        planningStopwatch.Stop();
        if (planError != null)
        {
            yield return new AgentLoopEvent { Type = "error", Content = planError };
            yield break;
        }

        // 3. Plan 落库 + 事件（plan_created，B9-3 附规划模型/耗时元数据）。
        // PILOT-051（FR-3）：目标模式判据随 PlanJson 持久化（不改 DB 结构）。
        plan.SuccessCriteria = request.SuccessCriteria;
        plan.MaxGoalRounds = request.MaxGoalRounds is { } rounds ? Math.Clamp(rounds, 1, 10) : null;
        run.PlanJson = JsonSerializer.Serialize(plan, PlanJsonOptions);
        run.StepCount = plan.Steps.Count;
        run.Status = (int)AgentRunStatus.Running;
        // B2②：出口验收标准快照落 AgentRun.ExitCriteria（JSON；空 = 未配置，无 Verify 阶段）。
        if (request.ExitCriteria is { Count: > 0 })
        {
            run.ExitCriteria = JsonSerializer.Serialize(request.ExitCriteria, PlanJsonOptions);
            run.VerifyStatus = (int)RunVerifyStatus.Pending;
        }
        run.Update();
        yield return new AgentLoopEvent
        {
            Type = "plan_created",
            Content = JsonSerializer.Serialize(new
            {
                plan = plan,
                planJson = run.PlanJson,
                planningModel = chatModelId,
                planningDurationMs = planningStopwatch.ElapsedMilliseconds
            }, SsePayloadOptions)
        };

        // 4. 逐步执行（SSE 事件透传）；目标模式（SuccessCriteria 非空）经目标外循环（评估/续跑/预算）。
        await foreach (var ev in ExecuteWithGoalLoopAsync(run, plan, chatModelId, 0, ct))
            yield return ev;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AgentLoopEvent> ExecuteConfirmedPlanAsync(RunRequest request, AgentPlan plan, [EnumeratorCancellation] CancellationToken ct)
    {
        if (plan?.Steps == null || plan.Steps.Count == 0)
        {
            yield return new AgentLoopEvent { Type = "error", Content = "执行计划为空" };
            yield break;
        }
        if (string.IsNullOrWhiteSpace(request.TaskInput))
        {
            yield return new AgentLoopEvent { Type = "error", Content = "任务原文（taskInput）不能为空" };
            yield break;
        }

        var chatModelId = await ResolveChatModelAsync(request.ChatModelId, ct);
        if (_modelResolver != null && string.IsNullOrWhiteSpace(chatModelId))
        {
            yield return new AgentLoopEvent
            {
                Type = "error",
                Content = "未找到可用对话模型：请到「AI 模型」设置启用至少一个对话模型后再试。"
            };
            yield break;
        }

        var run = CreateRun(request);
        run.PlanJson = JsonSerializer.Serialize(plan, PlanJsonOptions);
        run.StepCount = plan.Steps.Count;
        run.Status = (int)AgentRunStatus.Running;
        run.Insert();
        try { _permissionProfiles?.RememberSessionAgent(RunSessionId(run), run.AgentId); }
        catch { /* 记忆失败不影响 Run 流程 */ }
        XTrace.Log.Info("[RunOrchestrator] 已确认计划直接执行 Run {0}（Agent={1}），跳过规划", run.Id, run.AgentId);

        await foreach (var ev in ExecuteWithGoalLoopAsync(run, plan, chatModelId, 0, ct))
            yield return ev;
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AgentLoopEvent> ResumeAsync(long id, [EnumeratorCancellation] CancellationToken ct)
    {
        var run = AgentRun.FindById(id);
        if (run == null)
        {
            yield return new AgentLoopEvent { Type = "error", Content = $"执行记录 {id} 不存在" };
            yield break;
        }

        var from = (AgentRunStatus)run.Status;
        // skip/override 介入会把卡住步标完并把 Run 置为 Running，随后从 CurrentStepIndex 续跑。
        if (from is not (AgentRunStatus.Stuck or AgentRunStatus.Failed or AgentRunStatus.Running))
        {
            yield return new AgentLoopEvent { Type = "error", Content = $"当前状态 {from} 不可恢复（仅 Stuck/Failed/Running 可 resume）" };
            yield break;
        }
        if (string.IsNullOrWhiteSpace(run.PlanJson))
        {
            yield return new AgentLoopEvent { Type = "error", Content = "无执行计划，无法恢复" };
            yield break;
        }

        AgentPlan? plan = null;
        string? parseError = null;
        try
        {
            plan = JsonSerializer.Deserialize<AgentPlan>(run.PlanJson, PlanJsonOptions);
        }
        catch (Exception ex)
        {
            parseError = $"执行计划解析失败: {ex.Message}";
        }
        if (parseError != null)
        {
            yield return new AgentLoopEvent { Type = "error", Content = parseError };
            yield break;
        }
        if (plan == null || plan.Steps.Count == 0)
        {
            yield return new AgentLoopEvent { Type = "error", Content = "执行计划为空，无法恢复" };
            yield break;
        }

        // 保留现场：从 CurrentStepIndex 重跑；前序 Completed 步骤产出由步骤系统提示注入上下文（T011）。
        // ChatModelId 未落列（V1），恢复时按同一解析链重新解析——不再传 null 静默退化成宿主默认模型
        // （2026-10-25 实证：null → AiConfig.ModelName 指向不可用模型 → 空流 → Run 卡住）。
        var resumeModelId = await ResolveChatModelAsync(null, ct);
        if (_modelResolver != null && string.IsNullOrWhiteSpace(resumeModelId))
        {
            yield return new AgentLoopEvent
            {
                Type = "error",
                Content = "未找到可用对话模型：无法恢复执行，请到「AI 模型」设置启用至少一个对话模型后再试。"
            };
            yield break;
        }

        run.Status = (int)AgentRunStatus.Running;
        run.Update();
        XTrace.Log.Info("[RunOrchestrator] 恢复 Run {0}（原状态 {1}），从步骤 {2} 继续（模型 {3}）",
            run.Id, from, run.CurrentStepIndex, resumeModelId);

        await foreach (var ev in ExecuteWithGoalLoopAsync(run, plan, resumeModelId, Math.Max(0, run.CurrentStepIndex), ct))
            yield return ev;
    }

    /// <inheritdoc />
    public Task<AgentRunDto?> RestartAsync(long id)
    {
        var run = AgentRun.FindById(id);
        if (run == null) return Task.FromResult<AgentRunDto?>(null);
        if (string.IsNullOrWhiteSpace(run.PlanJson))
            throw new InvalidOperationException("原执行记录无 Plan，无法重开");

        var newRun = new AgentRun
        {
            AgentId = run.AgentId,
            AgentName = run.AgentName,
            SessionId = run.SessionId,
            WorkflowId = run.WorkflowId,
            WorkflowName = run.WorkflowName,
            TaskInput = run.TaskInput,
            PlanJson = run.PlanJson,          // 同 Plan 复用（D2 不可变快照）
            Status = (int)AgentRunStatus.Pending,
            StepCount = run.StepCount,
            CurrentStepIndex = 0,
        };
        newRun.Insert();

        // 同步推进新 Run 到 Running（复用原 Plan，无需重新规划）。
        newRun.Status = (int)AgentRunStatus.Running;
        newRun.Update();

        XTrace.Log.Info("[RunOrchestrator] 重开 Run：{0} → {1}（同 Plan 复用）", run.Id, newRun.Id);
        return Task.FromResult<AgentRunDto?>(ToDto(newRun));
    }

    /// <inheritdoc />
    public Task<AgentRunDto?> CancelAsync(long id)
    {
        var run = AgentRun.FindById(id);
        if (run == null) return Task.FromResult<AgentRunDto?>(null);

        var from = (AgentRunStatus)run.Status;
        if (!RunStateMachine.CanTransitionRun(from, AgentRunStatus.Cancelled))
            throw new InvalidOperationException($"状态 {from} 不允许取消（终态不可取消）");

        run.Status = (int)AgentRunStatus.Cancelled;
        // B2③：取消也是终态——收据按实际状态冻结（已冻结则保持 write-once 不覆盖）。
        FreezeReceipt(run, string.Empty, null, "Cancelled");
        run.Update();
        XTrace.Log.Info("[RunOrchestrator] 取消 Run {0}", run.Id);
        return Task.FromResult<AgentRunDto?>(ToDto(run));
    }

    /// <inheritdoc />
    public Task<AgentRunDto?> InterveneAsync(long id, int stepIndex, InterveneRequest request)
    {
        var run = AgentRun.FindById(id);
        if (run == null) return Task.FromResult<AgentRunDto?>(null);

        // ---- B7：steer 介入——输入走收件箱通道（统一循环的唯一输入入口），不改双表运行视图 ----
        // 运行中（Running）→ steer（NextStep，下一 step 边界生效）；已停（Stuck/Failed/Pending）→ followup（NextTurn，下一回合）。
        if (string.Equals(request.Action, "steer", StringComparison.OrdinalIgnoreCase))
        {
            var status = (AgentRunStatus)run.Status;
            if (status is AgentRunStatus.Completed or AgentRunStatus.Cancelled)
                throw new InvalidOperationException($"状态 {status} 为终态，不可介入");
            if (string.IsNullOrWhiteSpace(request.Output))
                throw new InvalidOperationException("steer 介入必须提供指令内容（Output）");
            if (string.IsNullOrWhiteSpace(run.SessionId))
                throw new InvalidOperationException("执行记录未关联会话（SessionId 为空），无法 steer");

            var inbox = Inbox ?? throw new InvalidOperationException("宿主收件箱不可用（IInbox 未接线）");
            if (status == AgentRunStatus.Running)
                inbox.Steer(run.SessionId, request.Output);
            else
                inbox.Followup(run.SessionId, request.Output);

            XTrace.Log.Info("[RunOrchestrator] 介入 Run {0}：steer 通道（状态 {1}）", id, status);
            return Task.FromResult<AgentRunDto?>(ToDto(run));
        }

        var runStatus = (AgentRunStatus)run.Status;
        if (runStatus is AgentRunStatus.Completed or AgentRunStatus.Cancelled)
            throw new InvalidOperationException($"状态 {runStatus} 为终态，不可介入");

        var stepRun = AgentStepRun.FindAllByRunIdAndStepIndex(id, stepIndex).FirstOrDefault();
        if (stepRun == null)
            throw new InvalidOperationException($"步骤 {stepIndex} 不存在");

        var stepStatus = (AgentStepStatus)stepRun.Status;
        if (stepStatus is not (AgentStepStatus.Stuck or AgentStepStatus.Pending))
            throw new InvalidOperationException($"步骤状态 {stepStatus} 不可介入（仅 Stuck/Pending）");

        // D6：skip → Skipped；override → HumanOverride + Completed（跳过 LLM）。
        switch (request.Action)
        {
            case "skip":
                stepRun.Status = (int)AgentStepStatus.Skipped;
                stepRun.HumanNote = request.Note;
                stepRun.CompletedAt = DateTime.Now;
                break;

            case "override":
                stepRun.HumanOverride = request.Output;
                stepRun.HumanNote = request.Note;
                stepRun.Status = (int)AgentStepStatus.Completed;
                stepRun.OutputJson = request.Output;
                stepRun.CompletedAt = DateTime.Now;
                break;

            default:
                throw new InvalidOperationException($"介入动作 {request.Action} 非法（仅 skip/override）");
        }
        stepRun.Update();

        // 推进：卡住步骤已处理 → 指向下一步，Run 回 Running（resume 从新位置继续）。
        run.CurrentStepIndex = stepIndex + 1;
        run.Status = (int)AgentRunStatus.Running;
        run.Update();

        XTrace.Log.Info("[RunOrchestrator] 介入 Run {0} 步骤 {1}：{2}", run.Id, stepIndex, request.Action);
        return Task.FromResult<AgentRunDto?>(ToDto(run));
    }

    /// <inheritdoc />
    public Task<AgentRunListResponse> ListRunsAsync(string? sessionId, AgentRunStatus? status, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var exp = new WhereExpression();
        if (!string.IsNullOrWhiteSpace(sessionId))
            exp &= AgentRun._.SessionId == sessionId;
        if (status != null)
            exp &= AgentRun._.Status == (int)status.Value;

        var pageParam = new PageParameter
        {
            PageIndex = page - 1,
            PageSize = pageSize,
            Sort = AgentRun.__.CreateTime,
            Desc = true,
            RetrieveTotalCount = true // 项目硬约束：保证 total 正确
        };
        var list = AgentRun.FindAll(exp, pageParam);
        var total = (int)pageParam.TotalCount;

        return Task.FromResult(new AgentRunListResponse
        {
            Success = true,
            Total = total,
            Page = page,
            PageSize = pageSize,
            Items = list.Select(ToDto).ToList()
        });
    }

    /// <inheritdoc />
    public Task<AgentRunDto?> GetRunAsync(long id)
    {
        var run = AgentRun.FindById(id);
        return Task.FromResult<AgentRunDto?>(run == null ? null : ToDto(run));
    }

    /// <inheritdoc />
    public Task<AgentRunDetailResponse?> GetRunDetailAsync(long id)
    {
        var run = AgentRun.FindById(id);
        if (run == null) return Task.FromResult<AgentRunDetailResponse?>(null);

        var steps = AgentStepRun.FindAllByRunId(id)
            .OrderBy(s => s.StepIndex)
            .Select(ToStepDto)
            .ToList();

        return Task.FromResult<AgentRunDetailResponse?>(new AgentRunDetailResponse
        {
            Run = ToDto(run),
            Steps = steps
        });
    }

    #region 核心步骤循环（RunAsync / ResumeAsync 共享）

    /// <summary>
    /// 目标外循环（PILOT-051 FR-3，plan-and-extend 行业模式）：
    /// 非目标模式（无 SuccessCriteria）直接透传 <see cref="ExecuteStepsCoreAsync"/>（现状行为）；
    /// 目标模式下：跑完当前计划全部步骤 → 评估 Agent 对照判据判定（goal_round_started/goal_evaluated 事件）
    /// → 达成走终局合成 done；未达成且还有轮次预算 → 追加纠正步骤（索引续排，不撞既有 AgentStepRun）续跑；
    /// 预算用尽仍未达成 → Run 置 Stuck 带未达成报告。评估期间 Run 保持 Running（不假 Completed）。
    /// </summary>
    private async IAsyncEnumerable<AgentLoopEvent> ExecuteWithGoalLoopAsync(
        AgentRun run, AgentPlan plan, string? chatModelId, int startIndex,
        [EnumeratorCancellation] CancellationToken ct)
    {
        var criteria = plan.SuccessCriteria;
        if (criteria is not { Count: > 0 })
        {
            await foreach (var ev in ExecuteStepsCoreAsync(run, plan, chatModelId, startIndex, ct))
                yield return ev;
            yield break;
        }

        var maxRounds = Math.Clamp(plan.MaxGoalRounds ?? 3, 1, 10);
        var nextStart = Math.Max(0, startIndex);

        for (var round = 1; round <= maxRounds; round++)
        {
            yield return new AgentLoopEvent
            {
                Type = "goal_round_started",
                Content = JsonSerializer.Serialize(new GoalRoundStartedPayload
                {
                    RunId = run.Id, Round = round, MaxRounds = maxRounds, Criteria = criteria.ToList()
                }, SsePayloadOptions)
            };

            // 本轮执行计划中尚未执行的步骤（从 nextStart 到计划尾部）；评估期间状态保持 Running。
            if (nextStart < plan.Steps.Count)
            {
                var interrupted = false;
                await foreach (var ev in ExecuteStepsCoreAsync(run, plan, chatModelId, nextStart, ct,
                    stopAtStepsComplete: true))
                {
                    if (ev.Type is "run_stuck" or "error")
                    {
                        interrupted = true; // 现场已由核心循环落库（Stuck/Failed），外层不再裁决
                    }
                    yield return ev;
                }
                if (interrupted)
                {
                    yield break;
                }
            }
            nextStart = plan.Steps.Count;

            // ---- 目标评估（fail-safe：失败按未达成，不假绿）；证据随行（产出+工具轨迹），评估有据可依 ----
            var evaluation = await GoalPursuit.EvaluateAsync(run.TaskInput, plan, criteria, CollectStepEvidence(plan, run.Id), chatModelId, ct);
            XTrace.Log.Info("[RunOrchestrator] Run {0} 目标评估（第 {1}/{2} 轮）: achieved={3}, missing={4}",
                run.Id, round, maxRounds, evaluation.Achieved, string.Join("；", evaluation.Missing));
            yield return new AgentLoopEvent
            {
                Type = "goal_evaluated",
                Content = JsonSerializer.Serialize(new GoalEvaluatedPayload
                {
                    RunId = run.Id,
                    Round = round,
                    Achieved = evaluation.Achieved,
                    Confidence = evaluation.Confidence,
                    Missing = evaluation.Missing,
                    Critique = evaluation.Critique,
                    Summary = evaluation.Summary
                }, SsePayloadOptions)
            };

            if (evaluation.Achieved)
            {
                // 达成 → Verify 闸门（B2②）+ 终局合成 + Completed 收束（与既有 done 面一致）。
                var final = SynthesisAsync(run, plan);
                var finalize = await FinalizeRunAsync(run, plan, final, ct);
                if (finalize == null)
                {
                    yield return new AgentLoopEvent
                    {
                        Type = "run_stuck",
                        Content = JsonSerializer.Serialize(new RunStuckPayload
                        {
                            RunId = run.Id,
                            StepIndex = Math.Max(0, run.CurrentStepIndex),
                            Reason = run.StuckReason ?? "出口验收未通过"
                        }, SsePayloadOptions)
                    };
                    yield break;
                }

                XTrace.Log.Info("[RunOrchestrator] Run {0} 目标达成（第 {1} 轮），token 汇总 {2}", run.Id, round, run.TotalTokens);
                yield return new AgentLoopEvent { Type = "done", Content = finalize, Usage = null };
                yield break;
            }

            if (round >= maxRounds)
            {
                var reason = $"目标未达成（已用完 {maxRounds} 轮评估）：{evaluation.Summary ?? evaluation.Critique ?? string.Join("；", evaluation.Missing)}";
                run.Status = (int)AgentRunStatus.Stuck;
                run.StuckReason = reason;
                run.Update();
                XTrace.Log.Warn("[RunOrchestrator] Run {0} 目标预算耗尽，置 Stuck: {1}", run.Id, reason);
                yield return new AgentLoopEvent
                {
                    Type = "run_stuck",
                    Content = JsonSerializer.Serialize(new RunStuckPayload
                    {
                        RunId = run.Id, StepIndex = Math.Max(0, run.CurrentStepIndex), Reason = reason
                    }, SsePayloadOptions)
                };
                yield break;
            }

            // ---- 未达成 → 追加纠正步骤（plan-and-extend），索引续排不撞既有步骤记录 ----
            var corrective = await GoalPursuit.GenerateCorrectiveStepsAsync(run.TaskInput, plan, criteria, evaluation, chatModelId, ct);
            var insertAt = plan.Steps.Count;
            foreach (var step in corrective)
            {
                plan.Steps.Add(step);
            }
            run.PlanJson = JsonSerializer.Serialize(plan, PlanJsonOptions);
            run.StepCount = plan.Steps.Count;
            run.Update();
            nextStart = insertAt;
            XTrace.Log.Info("[RunOrchestrator] Run {0} 追加 {1} 条纠正步骤（索引 {2} 起），进入第 {3} 轮执行",
                run.Id, corrective.Count, insertAt, round + 1);
        }
    }

    /// <summary>
    /// 逐步执行核心：从 <paramref name="startIndex"/> 依次驱动每一步（design.md §5 伪码）：
    /// step_started →（透传 content/tool_call/tool_result/usage）→ complete_step（step_completed）/ request_help（run_stuck）。
    /// 卡住/失败即 yield break 保留现场；全部完成走终局合成 done。
    /// PILOT-051：<paramref name="stopAtStepsComplete"/>=true 时跑完所有步骤即返回（不做终局合成、不置
    /// Completed）——目标模式由 <see cref="ExecuteWithGoalLoopAsync"/> 在评估后裁决收束。
    /// </summary>
    private async IAsyncEnumerable<AgentLoopEvent> ExecuteStepsCoreAsync(
        AgentRun run, AgentPlan plan, string? chatModelId, int startIndex,
        [EnumeratorCancellation] CancellationToken ct, bool stopAtStepsComplete = false)
    {
        long totalTokens = run.TotalTokens; // resume 续接已累积 token
        for (var i = startIndex; i < plan.Steps.Count; i++)
        {
            var step = plan.Steps[i];
            run.CurrentStepIndex = i;
            run.Update();

            // 复用已存在的步骤记录（resume 现场：Stuck/Failed → Running，RetryCount+1）；否则新建。
            var stepRun = FindOrCreateStepRun(run, step, i);

            yield return new AgentLoopEvent
            {
                Type = "step_started",
                Content = JsonSerializer.Serialize(new StepStartedPayload
                {
                    RunId = run.Id, StepIndex = i, StepId = step.Id, Name = step.Name, Objective = step.Objective
                }, SsePayloadOptions)
            };

            // 人工补位已有产出（override 后续跑本步）→ 直接采纳，跳过 LLM。
            if (!string.IsNullOrWhiteSpace(stepRun.HumanOverride))
            {
                stepRun.Status = (int)AgentStepStatus.Completed;
                stepRun.CompletedAt = DateTime.Now;
                stepRun.Update();
                yield return new AgentLoopEvent
                {
                    Type = "step_completed",
                    Content = JsonSerializer.Serialize(new StepCompletedPayload { RunId = run.Id, StepIndex = i, Output = stepRun.HumanOverride }, ForgeJson.Default)
                };
                continue;
            }

            // ---- B7 薄壳化：步骤执行 = 统一循环引擎（B5 起唯一运行时 MafTaskLoopAgent）状态机的一个回合 ----
            // 步骤指令经收件箱 followup 唤醒新 turn（模型可见 = 已记录）；complete_step/request_help
            // 为出口工具（声明即出口，不真实执行）；turn 收束即步骤出口判定，双表照旧落库、SSE 面不变。
            var result = new StepRunResult();
            var sessionId = string.IsNullOrWhiteSpace(run.SessionId) ? $"run:{run.Id}" : run.SessionId!;
            string? exitTool = null;
            string? exitArgs = null;
            string? turnError = null;
            var turnReason = TurnEndReason.Completed;
            var callNames = new Dictionary<string, string>();
            var traceIndex = new Dictionary<string, int>();

            var agent = _aiAgentService.CreateAgent(sessionId, BuildStepAgentOptions(run, plan, step, chatModelId));
            Inbox?.Followup(sessionId,
                $"任务原文：{run.TaskInput}\n\n请开始执行本步「{step.Name}」。完成或求助均通过对应工具提交。");

            await foreach (var frame in agent.RunAsync(ct))
            {
                switch (frame)
                {
                    case AssistantDelta delta:
                        if (string.IsNullOrEmpty(delta.Content)) break; // 空增量不产 SSE 噪音（与旧路径同面）
                        yield return new AgentLoopEvent { Type = "content", Content = delta.Content };
                        break;

                    case ToolStarted started:
                        callNames[started.CallId] = started.ToolName;
                        if (IsStepExitTool(started.ToolName)) break; // 出口工具不进 SSE（编排器统一转译）
                        // PILOT-077 FR-2：真实工具轨迹随步聚合（落库 ToolCallsJson + 评估证据），出口工具不入轨迹。
                        traceIndex[started.CallId] = result.ToolCalls.Count;
                        result.ToolCalls.Add(new StepToolCallTrace
                        {
                            Name = started.ToolName,
                            ArgumentsSummary = TruncateForTrace(started.ArgsJson)
                        });
                        yield return new AgentLoopEvent { Type = "tool_call", Name = started.ToolName, Arguments = started.ArgsJson };
                        break;

                    case ToolCompleted completed:
                    {
                        if (!callNames.TryGetValue(completed.CallId, out var doneName)
                            || IsStepExitTool(doneName)) break;
                        if (traceIndex.TryGetValue(completed.CallId, out var ti))
                        {
                            result.ToolCalls[ti].Success = completed.Outcome == ToolOutcome.Ok;
                            result.ToolCalls[ti].ResultSummary = completed.Outcome == ToolOutcome.Ok
                                ? $"成功 · {completed.DurationMs}ms"
                                : $"失败 · {completed.DurationMs}ms";
                        }
                        yield return new AgentLoopEvent
                        {
                            Type = "tool_result",
                            Name = doneName,
                            Success = completed.Outcome == ToolOutcome.Ok,
                            Result = TruncateStepText(completed.ResultJson, 4000)
                        };
                        break;
                    }

                    case ExitToolInvoked exit:
                        exitTool = exit.ToolName;
                        exitArgs = exit.ArgsJson;
                        break;

                    case TurnFailed tf:
                        turnError = tf.Error;
                        break;

                    case TurnCompleted tc:
                        turnReason = tc.Reason;
                        break;
                }
            }

            // 出口判定 → 出口容器（落库与 SSE 转译与旧路径共用同一套代码）。
            if (turnError != null)
            {
                result.Failed = true;
                result.ErrorMessage = turnError;
            }
            else if (string.Equals(exitTool, RequestHelpToolName, StringComparison.OrdinalIgnoreCase))
            {
                result.Stuck = true;
                result.StuckReason = ParseStepReason(exitArgs);
            }
            else if (string.Equals(exitTool, CompleteStepToolName, StringComparison.OrdinalIgnoreCase))
            {
                result.Completed = true;
                result.Output = ParseStepOutput(exitArgs);
            }
            else
            {
                // 无出口声明：挂起（请求无进展超时）或回合收束未提交 complete_step → 卡住保留现场（T011）
                // T14 语义校正：区分「等待审批」与「无进展超时」（分类可辨；阈值 300s 可配见 ResolveStepTimeout）
                var timeout = ResolveStepTimeout().TotalSeconds;
                var pending = PendingApprovalProbe?.Invoke(run.SessionId) ?? CountPendingApprovals(run.SessionId);
                result.Stuck = true;
                result.StuckReason = ComposeSuspendReason(pending, timeout, turnReason == TurnEndReason.Suspended);
            }

            // 出口落库（complete_step / request_help / 挂起 / 异常）。
            if (result.Completed)
            {
                MarkStepCompleted(stepRun, result, step);
                yield return new AgentLoopEvent
                {
                    Type = "step_completed",
                    Content = JsonSerializer.Serialize(new StepCompletedPayload { RunId = run.Id, StepIndex = i, Output = result.Output }, SsePayloadOptions)
                };
            }
            else if (result.Stuck)
            {
                MarkStepStuck(stepRun, result);
                run.Status = (int)AgentRunStatus.Stuck;
                run.StuckReason = result.StuckReason;
                run.Update();
                XTrace.Log.Warn("[RunOrchestrator] Run {0} 步骤 {1} 卡住: {2}", run.Id, step.Id, result.StuckReason);
                yield return new AgentLoopEvent
                {
                    Type = "run_stuck",
                    Content = JsonSerializer.Serialize(new RunStuckPayload { RunId = run.Id, StepIndex = i, Reason = result.StuckReason }, SsePayloadOptions)
                };
                yield break; // 保留现场
            }
            else if (result.Failed)
            {
                stepRun.Status = (int)AgentStepStatus.Failed;
                stepRun.ErrorMessage = result.ErrorMessage;
                stepRun.Update();
                run.Status = (int)AgentRunStatus.Failed;
                run.StuckReason = result.ErrorMessage;
                run.Update();
                XTrace.Log.Error("[RunOrchestrator] Run {0} 步骤 {1} 失败: {2}", run.Id, step.Id, result.ErrorMessage);
                yield return new AgentLoopEvent { Type = "error", Content = $"步骤 {step.Id} 失败: {result.ErrorMessage}" };
                yield break;
            }

            totalTokens += result.TokensUsed;
            run.TotalTokens = totalTokens;
            run.Update();
        }

        // PILOT-051：目标模式在「全部步骤完成」处停下——终局合成与 Completed 收束由
        // ExecuteWithGoalLoopAsync 在目标评估达成后执行（评估期间 Run 保持 Running，不假 Completed）。
        if (stopAtStepsComplete)
        {
            yield break;
        }

        // 终局合成：汇总各步 Completed 产出（V1 确定性聚合，不额外 LLM 调用），
        // 随后走收束共用闸门（B2②③）：Verify → Completed/Stuck + 收据冻结。
        var final = SynthesisAsync(run, plan);
        var finalize = await FinalizeRunAsync(run, plan, final, ct);
        if (finalize == null)
        {
            yield return new AgentLoopEvent
            {
                Type = "run_stuck",
                Content = JsonSerializer.Serialize(new RunStuckPayload
                {
                    RunId = run.Id,
                    StepIndex = Math.Max(0, run.CurrentStepIndex),
                    Reason = run.StuckReason ?? "出口验收未通过"
                }, SsePayloadOptions)
            };
            yield break;
        }

        XTrace.Log.Info("[RunOrchestrator] Run {0} 完成，token 汇总 {1}", run.Id, run.TotalTokens);
        yield return new AgentLoopEvent { Type = "done", Content = finalize, Usage = null };
    }

    private static AgentStepRun FindOrCreateStepRun(AgentRun run, AgentPlanStep step, int index)
    {
        var existing = AgentStepRun.FindAllByRunIdAndStepIndex(run.Id, index).FirstOrDefault();
        if (existing != null)
        {
            // resume：卡住/失败步骤重跑。
            if ((AgentStepStatus)existing.Status is AgentStepStatus.Stuck or AgentStepStatus.Failed)
            {
                existing.Status = (int)AgentStepStatus.Running;
                existing.RetryCount += 1;
                existing.StartedAt = DateTime.Now;
                existing.Update();
            }
            return existing;
        }

        var stepRun = new AgentStepRun
        {
            RunId = run.Id,
            StepIndex = index,
            StepId = step.Id,
            Name = step.Name,
            Objective = step.Objective,
            Status = (int)AgentStepStatus.Running,
            StartedAt = DateTime.Now,
        };
        stepRun.Insert();
        return stepRun;
    }

    /// <summary>轨迹/评估摘要截断（防长参数与长产出撑爆落库与评估提示词）。</summary>
    private static string TruncateForTrace(string? text, int max = 200)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length <= max ? text : text[..max] + "…";
    }

    /// <summary>
    /// 评估输入证据（PILOT-077 FR-2）：从步骤实体收集每步产出与工具轨迹，
    /// 防「副作用已落定、证据未随行」——评估器只能看到喂给它的东西。
    /// </summary>
    private static List<StepRunEvidence> CollectStepEvidence(AgentPlan plan, long runId)
    {
        var evidence = new List<StepRunEvidence>();
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var step = plan.Steps[i];
            var stepRun = AgentStepRun.FindAllByRunIdAndStepIndex(runId, i).FirstOrDefault();
            var traces = new List<StepToolCallTrace>();
            if (!string.IsNullOrWhiteSpace(stepRun?.ToolCallsJson))
            {
                try
                {
                    traces = JsonSerializer.Deserialize<List<StepToolCallTrace>>(stepRun.ToolCallsJson) ?? [];
                }
                catch (JsonException ex)
                {
                    XTrace.Log.Warn("[RunOrchestrator] Run {0} 步骤 {1} 轨迹反序列化失败，按无轨迹处理: {2}", runId, i, ex.Message);
                }
            }
            evidence.Add(new StepRunEvidence(
                i, step.Name, step.Objective, TruncateForTrace(stepRun?.OutputJson, 400), traces));
        }
        return evidence;
    }

    private static void MarkStepCompleted(AgentStepRun stepRun, StepRunResult result, AgentPlanStep step)
    {
        stepRun.Status = (int)AgentStepStatus.Completed;
        stepRun.OutputJson = result.Output;
        stepRun.InputJson = result.InputJson ?? stepRun.InputJson;
        stepRun.ToolCallsJson = JsonSerializer.Serialize(result.ToolCalls, ForgeJson.Default);
        stepRun.EvidenceJson = BuildStepEvidenceJson(result.ToolCalls); // B2②：证据随行（Verify/收据取证来源）
        stepRun.TokensUsed = result.TokensUsed;
        stepRun.DurationMs = Math.Max(0, (long)(DateTime.Now - stepRun.StartedAt).TotalMilliseconds);
        stepRun.CompletedAt = DateTime.Now;
        stepRun.Update();
    }

    private static void MarkStepStuck(AgentStepRun stepRun, StepRunResult result)
    {
        stepRun.Status = (int)AgentStepStatus.Stuck;
        stepRun.StuckReason = result.StuckReason;
        stepRun.InputJson = result.InputJson ?? stepRun.InputJson;
        stepRun.ToolCallsJson = JsonSerializer.Serialize(result.ToolCalls, ForgeJson.Default);
        stepRun.EvidenceJson = BuildStepEvidenceJson(result.ToolCalls); // B2②：卡住步的已发生证据照常取证
        stepRun.TokensUsed = result.TokensUsed;
        stepRun.Update();
    }

    /// <summary>步骤证据（B2②）：从工具轨迹提取结构化文件清单 + 成败计数，落 EvidenceJson。</summary>
    private static string BuildStepEvidenceJson(List<StepToolCallTrace> traces)
    {
        var traceJson = JsonSerializer.Serialize(traces, ForgeJson.Default);
        var evidence = new StepRunEvidenceBag
        {
            Files = [.. ToolCallFileExtractor.ExtractFilePaths(traceJson)],
            ToolCalls = traces.Count,
            ToolOk = traces.Count(t => t.Success)
        };
        return JsonSerializer.Serialize(evidence, ReceiptJsonOptions);
    }

    /// <summary>AgentStepRun.EvidenceJson 载荷（B2②）。</summary>
    private sealed class StepRunEvidenceBag
    {
        public List<string> Files { get; set; } = [];
        public int ToolCalls { get; set; }
        public int ToolOk { get; set; }
    }

    /// <summary>终局合成：汇总各步 Completed 产出（V1 确定性拼接；LLM 润色留 V2）。</summary>
    private static string SynthesisAsync(AgentRun run, AgentPlan plan)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {plan.Goal}");
        sb.AppendLine();
        var completed = AgentStepRun.FindAllByRunId(run.Id)
            .Where(s => s.Status == (int)AgentStepStatus.Completed)
            .OrderBy(s => s.StepIndex);
        foreach (var s in completed)
        {
            sb.AppendLine($"## 步骤 {s.StepId}（{s.Name}）");
            sb.AppendLine(string.IsNullOrWhiteSpace(s.OutputJson) ? "（无产出）" : s.OutputJson);
            sb.AppendLine();
        }
        return sb.ToString();
    }

    // ---- T14：无进展阈值（300s 默认，环境变量可配）与挂起原因分类 ----

    /// <summary>单步骤无进展阈值：显式传参优先；否则 AIAgent_StepTimeoutSeconds 环境变量（10..7200s）；缺省 300s（用户裁定 45s→300s）。</summary>
    internal TimeSpan ResolveStepTimeout()
    {
        if (_stepTimeout is { } explicitTimeout) return explicitTimeout;
        var raw = Environment.GetEnvironmentVariable("AIAgent_StepTimeoutSeconds");
        if (int.TryParse(raw, out var seconds) && seconds is >= 10 and <= 7200)
            return TimeSpan.FromSeconds(seconds);
        return TimeSpan.FromSeconds(300); // T14：默认 300s（用户裁定 45s→300s）
    }

    /// <summary>挂起原因三分类：有 pending 审批=等待审批；回合挂起=无进展超时；否则=未声明完成。</summary>
    internal static string ComposeSuspendReason(int pendingApprovals, double timeoutSeconds, bool suspended)
        => suspended
            ? (pendingApprovals > 0
                ? $"等待审批中：本步骤含需审批的写操作（{pendingApprovals} 条待批），批准后自动继续；超过 {timeoutSeconds:0}s 未批将保留现场等待人工介入"
                : $"步骤执行超过 {timeoutSeconds:0}s 挂起（请求无进展超时），已保留现场等待人工介入")
            : "步骤回合未调用 complete_step 声明完成即收束，已暂停等待人工介入";

    /// <summary>测试注入面：生产走 CountPendingApprovals（ctx 懒解析 IApprovalService）。</summary>
    internal Func<string, int>? PendingApprovalProbe;

    /// <summary>该会话 pending 审批条数（同步快查；异常吞掉不阻塞 stuck 落库，返回 0）。</summary>
    private int CountPendingApprovals(string sessionId)
    {
        try
        {
            var approvalService = _ctx?.Get<IApprovalService>();
            if (approvalService == null) return 0;
            var approvals = approvalService.ListBySessionAsync(sessionId).GetAwaiter().GetResult();
            return approvals.Count(a => a.Status == nameof(ApprovalStatus.Pending));
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[RunOrchestrator] 挂起审批感知查询失败（不影响 stuck 处理）: {0}", ex.Message);
            return 0;
        }
    }

    /// <summary>
    /// Run 收束共用闸门（B2②③，非目标模式完成 / 目标模式达成 / ResumeAsync 三路共用）：
    /// 配置了 ExitCriteria 时先跑确定性 Verify（结论落 VerifyStatus/VerifyReport + run/verify 事件），
    /// 全过才置 Completed 并冻结收据；任一未过 → Stuck 保留现场（收据照常冻结，Status 如实 Stuck）。
    /// 返回 done 事件内容；未过返回 null（调用方转译 run_stuck）。
    /// </summary>
    private async Task<string?> FinalizeRunAsync(AgentRun run, AgentPlan plan, string finalText, CancellationToken ct)
    {
        var criteria = ParseExitCriteria(run.ExitCriteria);
        var files = CollectRunFiles(run.Id);
        RunVerifyOutcome? verify = null;

        if (criteria.Count > 0)
        {
            verify = await RunVerify.VerifyAsync(criteria, new RunVerifyInputs(finalText, files), ct).ConfigureAwait(false);
            run.VerifyStatus = (int)verify.Status;
            run.VerifyReport = JsonSerializer.Serialize(verify, ReceiptJsonOptions);
            AppendRunEvent(run, new RunVerifyEvent(0, RunSessionId(run), DateTimeOffset.Now, run.Id,
                verify.Status.ToString(), verify.Items));
            XTrace.Log.Info("[RunOrchestrator] Run {0} Verify 闸门：{1}（{2}/{3} 过）",
                run.Id, verify.Status, verify.Items.Count(i => i.Passed), verify.Items.Count);
        }

        if (verify is { Status: not RunVerifyStatus.Passed })
        {
            var failed = verify.Items.Where(i => !i.Passed).Select(i => $"{i.Text}：{i.Detail}").ToList();
            run.Status = (int)AgentRunStatus.Stuck;
            run.StuckReason = TruncateForTrace("出口验收未通过：" + string.Join("；", failed), 1000);
            FreezeReceipt(run, finalText, verify, "Stuck");
            run.Update();
            return null;
        }

        run.Status = (int)AgentRunStatus.Completed;
        run.StuckReason = null;   // T10-A：完成清卡住原因——stuck→resume→complete 场景不得残留中间态原因
        FreezeReceipt(run, finalText, verify, "Completed");
        run.Update();
        return finalText;
    }

    /// <summary>
    /// 结果收据冻结（B2③，write-once）：聚合步骤证据（文件清单/工具成败计数）+ Verify 结论，
    /// 序列化进 AgentRun.ResultReceipt。仅当该列为空时写入——终态后 restart/重放绝不覆盖。
    /// </summary>
    internal static void FreezeReceipt(AgentRun run, string finalText, RunVerifyOutcome? verify, string status)
    {
        if (!string.IsNullOrWhiteSpace(run.ResultReceipt))
        {
            // T10-A：中间态（Stuck 等）冻结的收据允许被终局（Completed）收据覆盖；
            // 终局→终局仍 write-once（restart/重放绝不覆盖既定终局收据）。
            var isFinalReceipt = false;
            try
            {
                using var doc = JsonDocument.Parse(run.ResultReceipt);
                if (doc.RootElement.TryGetProperty("status", out var st))
                    isFinalReceipt = string.Equals(st.GetString(), "Completed", StringComparison.Ordinal);
            }
            catch (JsonException)
            {
                isFinalReceipt = false; // 收据非 JSON（历史数据）→ 按中间态处理，允许终局覆盖
            }
            if (status != "Completed" || isFinalReceipt)
                return;
        }

        var steps = AgentStepRun.FindAllByRunId(run.Id).OrderBy(s => s.StepIndex).ToList();
        var files = new List<RunReceiptFile>();
        var toolCallCount = 0;
        var toolOkCount = 0;
        foreach (var step in steps)
        {
            var traces = new List<StepToolCallTrace>();
            if (!string.IsNullOrWhiteSpace(step.ToolCallsJson))
            {
                try
                {
                    traces = JsonSerializer.Deserialize<List<StepToolCallTrace>>(step.ToolCallsJson) ?? [];
                }
                catch (JsonException ex)
                {
                    XTrace.Log.Warn("[RunOrchestrator] Run {0} 步骤 {1} 收据轨迹解析失败: {2}", run.Id, step.StepIndex, ex.Message);
                }
            }

            toolCallCount += traces.Count;
            toolOkCount += traces.Count(t => t.Success);
            foreach (var path in ToolCallFileExtractor.ExtractFilePaths(step.ToolCallsJson))
            {
                files.Add(new RunReceiptFile(path, "M")); // 步骤级轨迹不区分增改，统一记改动
            }
        }

        var receipt = new RunResultReceipt
        {
            RunId = run.Id,
            Status = status,
            Summary = TruncateForTrace(finalText, 500),
            FilesChanged = files
                .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList(),
            Verifications = verify?.Items.ToList() ?? [],
            ToolCallCount = toolCallCount,
            ToolOkCount = toolOkCount,
            FrozenAt = DateTimeOffset.Now
        };
        run.ResultReceipt = JsonSerializer.Serialize(receipt, ReceiptJsonOptions);
        XTrace.Log.Info("[RunOrchestrator] Run {0} 结果收据已冻结（Status={1}, 文件 {2} 个, 工具 {3}/{4}）",
            run.Id, status, receipt.FilesChanged.Count, toolOkCount, toolCallCount);
    }

    /// <summary>收据/VerifyReport 序列化选项：camelCase（对齐前端解析约定）+ 枚举出字符串（VerifyStatus 可读）+ 中文不转义。</summary>
    private static readonly JsonSerializerOptions ReceiptJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>ExitCriteria JSON → 判据列表（空/坏数据 = 未配置，不抛异常）。</summary>
    private static List<RunExitCriterion> ParseExitCriteria(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<RunExitCriterion>>(json, PlanJsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            XTrace.Log.Warn("[RunOrchestrator] ExitCriteria 解析失败，按未配置处理: {0}", ex.Message);
            return [];
        }
    }

    /// <summary>汇总 Run 全部步骤的证据文件清单（优先 EvidenceJson，旧步骤回退轨迹解析）。</summary>
    private static List<string> CollectRunFiles(long runId)
    {
        var files = new List<string>();
        foreach (var step in AgentStepRun.FindAllByRunId(runId).OrderBy(s => s.StepIndex))
        {
            var evidence = ParseEvidenceFiles(step.EvidenceJson);
            if (evidence.Count > 0)
            {
                files.AddRange(evidence);
            }
            else
            {
                files.AddRange(ToolCallFileExtractor.ExtractFilePaths(step.ToolCallsJson));
            }
        }

        return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> ParseEvidenceFiles(string? evidenceJson)
    {
        if (string.IsNullOrWhiteSpace(evidenceJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<StepRunEvidenceBag>(evidenceJson, ReceiptJsonOptions)?.Files ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Run 级事件（run/verify、run/receipt）落关联会话 / run:{id}；store 缺席时降级 XTrace。</summary>
    private void AppendRunEvent(AgentRun run, SessionEvent evt)
    {
        var store = RunEventStore;
        if (store == null)
        {
            XTrace.Log.Info("[RunOrchestrator] Run {0} 事件 {1}（会话日志缺席，仅留运行日志）", run.Id, evt.Type);
            return;
        }

        try
        {
            store.Append(RunSessionId(run), evt);
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[RunOrchestrator] Run {0} 事件 {1} 落盘失败: {2}", run.Id, evt.Type, ex.Message);
        }
    }

    /// <summary>Run 级事件的归属会话：优先关联会话，否则 run:{id}（与步骤 Agent sessionId 约定一致）。</summary>
    private static string RunSessionId(AgentRun run)
        => string.IsNullOrWhiteSpace(run.SessionId) ? $"run:{run.Id}" : run.SessionId!;

    #endregion

    #region 统一循环装配（B7 薄壳化：步骤 → 一个 turn）

    private const string CompleteStepToolName = "complete_step";
    private const string RequestHelpToolName = "request_help";

    /// <summary>是否步骤出口工具（声明即出口，不真实执行）。</summary>
    private bool IsStepExitTool(string toolName)
        => string.Equals(toolName, CompleteStepToolName, StringComparison.OrdinalIgnoreCase)
           || string.Equals(toolName, RequestHelpToolName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 每步骤一个 turn 的运行选项：步骤系统提示（人格 + Plan 全景 + 前序产出 + 本步目标）+
    /// 步骤工具白名单 + 出口工具语义 + 029 特殊工具 schema（经 ExtraTools 挂载，不随白名单过滤）。
    /// </summary>
    private AgentOptions BuildStepAgentOptions(AgentRun run, AgentPlan plan, AgentPlanStep step, string? chatModelId)
    {
        return new AgentOptions
        {
            ModelId = chatModelId ?? string.Empty,
            SystemPrompt = BuildStepSystemPrompt(run, plan, step),
            ToolAllowlist = step.AllowedTools,
            ExitToolNames = new[] { CompleteStepToolName, RequestHelpToolName },
            ExtraTools = _runFlowTools?.Stepping(),
            StepTimeout = ResolveStepTimeout(),
            AuditSessionKey = string.IsNullOrWhiteSpace(run.SessionId) ? $"run:{run.Id}" : run.SessionId.Trim(),
            AuditAuxiliarySessionKey = $"run:{run.Id}",
            AuditRunId = run.Id.ToString(),
        };
    }

    /// <summary>步骤系统提示：Agent 人格 + Plan 全景 + 前序产出摘要 + 本步 objective/expectedOutput（平移自 StepRunLoopService）。</summary>
    private string BuildStepSystemPrompt(AgentRun run, AgentPlan plan, AgentPlanStep step)
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是计划驱动执行引擎的步骤执行者。按照给定的执行计划逐步完成任务。");
        sb.AppendLine();

        // Agent 人格注入（与统一循环的 ResolveSystemPrompt 同源）。
        var agent = _agentRegistry?.GetAgent(run.AgentId);
        if (agent != null)
        {
            sb.AppendLine($"## 角色设定（Agent「{agent.Name}」）");
            if (!string.IsNullOrWhiteSpace(agent.Description))
                sb.AppendLine(agent.Description);
            if (!string.IsNullOrWhiteSpace(agent.SystemPrompt))
                sb.AppendLine(agent.SystemPrompt);
            sb.AppendLine();
        }

        // Plan 全景 + 当前位置标注。
        sb.AppendLine("## 执行计划全景");
        sb.AppendLine($"目标：{plan.Goal}");
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            var p = plan.Steps[i];
            var marker = p.Id == step.Id ? " ← 当前步骤" : string.Empty;
            sb.AppendLine($"- [{i + 1}/{plan.Steps.Count}] {p.Name}：{p.Objective}{marker}");
        }
        sb.AppendLine();

        // 前序已完成步骤的产出摘要（resume 后仍进入上下文，T011/D5）。
        var priorOutputs = LoadPriorOutputs(run.Id, step.Id);
        if (priorOutputs.Count > 0)
        {
            sb.AppendLine("## 前序步骤产出（可引用，勿重复执行）");
            foreach (var (stepId, name, output) in priorOutputs)
            {
                sb.AppendLine($"### 步骤 {stepId}（{name}）产出");
                sb.AppendLine(TruncateStepText(output, 2000));
            }
            sb.AppendLine();
        }

        // 本步目标。
        sb.AppendLine("## 当前步骤");
        sb.AppendLine($"步骤名：{step.Name}");
        sb.AppendLine($"目标：{step.Objective}");
        if (!string.IsNullOrWhiteSpace(step.ExpectedOutput))
            sb.AppendLine($"期望产出：{step.ExpectedOutput}");
        if (step.AllowedTools is { Count: > 0 })
            sb.AppendLine($"本步允许工具：{string.Join(", ", step.AllowedTools)}");
        sb.AppendLine();

        sb.AppendLine("执行要求：");
        sb.AppendLine($"- 只完成当前步骤「{step.Name}」，不要提前执行后续步骤。");
        sb.AppendLine("- 完成后调用 complete_step 工具提交本步产出（output 字段）。");
        sb.AppendLine("- 无法推进时调用 request_help 工具说明卡住原因，等待人工介入。");
        sb.AppendLine("- 不要用自由文本声明完成，必须通过工具提交。");
        return sb.ToString();
    }

    /// <summary>读取前序已完成步骤的产出（StepRun.Status=Completed，按 StepIndex 升序；平移自 StepRunLoopService）。</summary>
    private static List<(string StepId, string Name, string Output)> LoadPriorOutputs(long runId, string currentStepId)
    {
        var result = new List<(string, string, string)>();
        try
        {
            var steps = AgentStepRun.FindAllByRunId(runId)
                .Where(s => s.Status == (int)AgentStepStatus.Completed && s.StepId != currentStepId)
                .OrderBy(s => s.StepIndex);
            foreach (var s in steps)
            {
                if (string.IsNullOrWhiteSpace(s.OutputJson)) continue;
                result.Add((s.StepId ?? string.Empty, s.Name ?? string.Empty, s.OutputJson));
            }
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[RunOrchestrator] 读取前序产出失败: {0}", ex.Message);
        }
        return result;
    }

    /// <summary>complete_step 出口参数 → output（平移自 StepRunLoopService）。</summary>
    private static string? ParseStepOutput(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments)) return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(arguments);
            return doc.RootElement.TryGetProperty("output", out var o) ? o.GetString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>request_help 出口参数 → reason（平移自 StepRunLoopService）。</summary>
    private static string? ParseStepReason(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments)) return "（未说明原因）";
        try
        {
            using var doc = JsonDocument.Parse(arguments);
            return doc.RootElement.TryGetProperty("reason", out var r) && !string.IsNullOrWhiteSpace(r.GetString())
                ? r.GetString()
                : "（未说明原因）";
        }
        catch
        {
            return "（参数解析失败）";
        }
    }

    private static string TruncateStepText(string? value, int maxLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= maxLength ? value : value[..maxLength] + "…";
    }

    #endregion

    #region 实体/DTO 映射

    private AgentRun CreateRun(RunRequest request)
    {
        var agent = _agentRegistry?.GetAgent(request.AgentId);
        return new AgentRun
        {
            AgentId = request.AgentId,
            AgentName = agent?.Name ?? request.AgentId,
            SessionId = request.SessionId,
            TaskInput = request.TaskInput,
            Status = (int)AgentRunStatus.Planning,
        };
    }

    private static AgentRunDto ToDto(AgentRun run) => new()
    {
        Id = run.Id,
        AgentId = run.AgentId,
        AgentName = run.AgentName,
        SessionId = run.SessionId,
        WorkflowId = run.WorkflowId > 0 ? run.WorkflowId : null,
        WorkflowName = string.IsNullOrWhiteSpace(run.WorkflowName) ? null : run.WorkflowName,
        TaskInput = run.TaskInput,
        PlanJson = run.PlanJson,
        Status = (AgentRunStatus)run.Status,
        CurrentStepIndex = run.Status == (int)AgentRunStatus.Pending ? null : run.CurrentStepIndex,
        StuckReason = string.IsNullOrWhiteSpace(run.StuckReason) ? null : run.StuckReason,
        StepCount = run.StepCount,
        TotalTokens = run.TotalTokens,
        CreateTime = run.CreateTime,
        UpdateTime = run.UpdateTime,
        // B2②③：出口验收与结果收据（空值语义：未配置/未冻结，前端不渲染对应块）
        ExitCriteria = string.IsNullOrWhiteSpace(run.ExitCriteria) ? null : run.ExitCriteria,
        VerifyStatus = (RunVerifyStatus)run.VerifyStatus,
        VerifyReport = string.IsNullOrWhiteSpace(run.VerifyReport) ? null : run.VerifyReport,
        ResultReceipt = string.IsNullOrWhiteSpace(run.ResultReceipt) ? null : run.ResultReceipt,
    };

    private static AgentStepRunDto ToStepDto(AgentStepRun s) => new()
    {
        Id = s.Id,
        RunId = s.RunId,
        StepIndex = s.StepIndex,
        StepId = s.StepId,
        Name = s.Name,
        Objective = s.Objective,
        Status = (AgentStepStatus)s.Status,
        InputJson = s.InputJson,
        OutputJson = s.OutputJson,
        ToolCallsJson = s.ToolCallsJson,
        ErrorMessage = s.ErrorMessage,
        StuckReason = s.StuckReason,
        HumanNote = s.HumanNote,
        HumanOverride = s.HumanOverride,
        RetryCount = s.RetryCount,
        TokensUsed = s.TokensUsed,
        DurationMs = s.DurationMs,
        StartedAt = s.StartedAt,
        CompletedAt = s.CompletedAt,
        EvidenceJson = string.IsNullOrWhiteSpace(s.EvidenceJson) ? null : s.EvidenceJson, // B2②：步骤证据
    };

    #endregion
}
