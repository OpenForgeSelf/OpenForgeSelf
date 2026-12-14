using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using ForgeSelf.Api.Plugins.AIAgent.Services.ToolFunctions;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.AIAgent.MafLoop;

/// <summary>
/// <see cref="MafTaskLoopAgent"/> 的跨层桥：工具执行层（AIFunction/FunctionInvoker）向
/// 主帧循环递交 live 帧与日志事件，主帧循环在消费 MAF 流式更新间隙取走（PILOT-051 FR-2.4）。
/// </summary>
/// <remarks>
/// 日志事件由生产者**同步直写** <see cref="ISessionStore.Append"/>（顺序即调用序）；
/// live 帧不落盘、只入队，由主循环取走转发 SSE。出口（task_complete）状态以单一记录承载。
/// </remarks>
public sealed class MafLoopBridge
{
    private readonly ConcurrentQueue<TurnFrame> _frames = new();
    private readonly object _exitSync = new();
    private (string ToolName, string ArgsJson, string Summary)? _exit;

    public required ISessionStore Store { get; init; }

    public required string SessionId { get; init; }

    /// <summary>工具执行开始：落 tool/call 日志 + ToolStarted 帧（与 ReactLoopAgent 顺序一致）。</summary>
    public Task RecordToolStartAsync(string callId, string toolName, string argsJson, CancellationToken ct)
    {
        Store.Append(SessionId, new ToolCallEvent(0, SessionId, DateTimeOffset.Now, callId, toolName, argsJson));
        _frames.Enqueue(new ToolStarted(callId, toolName, argsJson));
        return Task.CompletedTask;
    }

    /// <summary>工具执行结束：落 tool/result 日志（四态闭合）+ ToolCompleted 帧。</summary>
    public Task RecordToolEndAsync(string callId, string toolName, string resultJson, ToolOutcome outcome,
        long durationMs, CancellationToken ct)
    {
        Store.Append(SessionId, new ToolResultEvent(0, SessionId, DateTimeOffset.Now, callId, toolName,
            resultJson, outcome, durationMs));
        _frames.Enqueue(new ToolCompleted(callId, outcome, durationMs, resultJson));
        return Task.CompletedTask;
    }

    /// <summary>出口命中（task_complete / ExitToolNames）：记录出口声明供主循环收束回合。</summary>
    public void SetExit(string toolName, string argsJson, string summary)
    {
        lock (_exitSync)
        {
            _exit ??= (toolName, argsJson, summary);
        }
    }

    public (string ToolName, string ArgsJson, string Summary)? TryTakeExit()
    {
        lock (_exitSync)
        {
            var exit = _exit;
            _exit = null;
            return exit;
        }
    }

    /// <summary>取走全部积压 live 帧。</summary>
    public List<TurnFrame> DrainFrames()
    {
        var drained = new List<TurnFrame>();
        while (_frames.TryDequeue(out var frame))
        {
            drained.Add(frame);
        }
        return drained;
    }
}

/// <summary>
/// MAF（Microsoft Agent Framework）驱动的任务循环 Agent（PILOT-051 FR-2.3）：
/// 实现 <see cref="IAgent"/> 既有契约（turn/step 帧序、会话日志不变量、收件箱、取消、看门狗），
/// 每步经 MAF <see cref="ChatClientAgent"/> 的自动 function-invocation 管线驱动模型-工具循环。
/// </summary>
/// <remarks>
/// <para>
/// 分层：<c>ChatClientAgent（UseProvidedChatClientAsIs=true）</c> →
/// <c>FunctionInvokingChatClient（自装，MaximumIterationsPerRequest=MaxStepsPerTurn，FunctionInvoker 短路出口）</c> →
/// <c>ForgeModelCallLogger（逐模型请求落 request/header + assistant/message）</c> →
/// <c>ForgeChatClientAdapter（IAIProvider 适配）</c>。
/// 会话历史唯一真源仍是宿主日志：每次 MAF Run 全新 <see cref="AgentSession"/> + 全量派生消息输入，
/// 不引入 MAF 持久历史（Spec Compatibility）。
/// </para>
/// <para>
/// 任务循环语义（B5 起默认常开，<c>AgentOptions.TaskLoopMode</c> 开关已删除）：MAF 内层循环在模型持续请求工具时自动推进；
/// 模型只产出纯文本且本回合已用过工具时，**不结束回合**——追加续跑指令 + <c>ToolMode=RequireAny</c>
/// 再跑一次 MAF Run，直到模型调用 <c>task_complete</c> 出口或触达 MaxStepsPerTurn。
/// 纯问答（整个回合零工具调用）照旧收束。计划驱动路径（RunOrchestrator/PlanGenerator）
/// 经 <see cref="AgentOptions.ExitToolNames"/> 声明出口（complete_step/request_help/submit_plan），
/// 不挂 task_complete、纯文本中间步直接收束——与原 TaskLoopMode=false 逐字节等价。
/// </para>
/// </remarks>
public sealed class MafTaskLoopAgent : IAgent, IAsyncDisposable
{
    private readonly AgentTurnRuntime _runtime;
    private readonly object _sync = new();

    private AgentOptions _options;
    private AgentStatus _status = AgentStatus.Idle;
    private CancellationTokenSource? _turnCts;
    private bool _disposed;

    public MafTaskLoopAgent(string sessionId, AgentOptions options, AgentTurnRuntime runtime)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) throw new ArgumentException("sessionId 不能为空", nameof(sessionId));
        SessionId = sessionId;
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
    }

    /// <inheritdoc />
    public string SessionId { get; }

    /// <inheritdoc />
    public AgentOptions Options
    {
        get { lock (_sync) { return _options; } }
    }

    /// <inheritdoc />
    public IInbox Inbox => _runtime.Inbox
        ?? throw new InvalidOperationException(
            $"宿主未注入 IInbox 契约，会话 {SessionId} 的收件箱不可用（检查 AgentTurnRuntime.Inbox 接线）");

    /// <inheritdoc />
    public AgentStatus Status
    {
        get { lock (_sync) { return _status; } }
    }

    /// <summary>会话复用时更新运行选项（与 ReactLoopAgent.ApplyOptions 同语义）。</summary>
    public void ApplyOptions(AgentOptions options)
    {
        if (options == null) return;
        lock (_sync) { _options = options; }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<TurnFrame> RunAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(MafTaskLoopAgent));

        lock (_sync)
        {
            if (_status == AgentStatus.Running)
                throw new InvalidOperationException($"会话 {SessionId} 已有回合在运行，不允许并发 RunAsync");
            _status = AgentStatus.Running;
            _turnCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        }

        var turnCts = _turnCts!;
        var bridge = new MafLoopBridge { Store = _runtime.Store, SessionId = SessionId };

        try
        {
            var inbox = _runtime.Inbox;

            var turnBatch = inbox?.Claim(SessionId, atTurnBoundary: true) ?? new InboxBatch();
            var claimed = turnBatch.Items;
            var hasWakingInput = claimed.Count > 0 && turnBatch.Wakeup;

            if (!hasWakingInput && !LogEndsWithUserMessage())
            {
                XTrace.Log.Info("[MafTaskLoopAgent] 无唤醒输入（收件箱仅 inject 或为空，且日志尾非 user/message），不开回合 SessionId={0}", SessionId);
                yield break;
            }

            var turnId = Guid.NewGuid().ToString("N")[..8];
            var turnEndReason = TurnEndReason.Completed;

            Append(bridge, new TurnStartEvent(0, SessionId, DateTimeOffset.Now, turnId));
            yield return new TurnStarted(turnId);

            if (claimed.Count > 0)
            {
                yield return new Preparing(claimed);
            }

            // 任务循环：task_complete 出口工具进出口集合（挂载经 ExtraTools/内置声明）。
            // B5：任务循环开关收敛为默认常开（AgentOptions.TaskLoopMode 已删除）。
            // 语义等价映射：ExitToolNames 非空 = 计划驱动路径（不挂 task_complete、文本中间步直接收束）；
            // 空 = 开放任务（恒任务循环，与原 TaskLoopMode=true 逐字节等价）。
            var taskLoop = _options.ExitToolNames is not { Count: > 0 };
            var exitToolNames = new List<string>(_options.ExitToolNames ?? Array.Empty<string>());
            var toolFunctions = new List<AITool>();
            var extraToolDeclarations = new List<IToolFunctionExtension>();

            // P0：回合开始时取已决策、未消费的审批续跑（批准后须按原参数执行 / 拒绝喂回模型）。
            // 若本回合有续跑，工具表不再包 ApprovalRequiredAIFunction——否则 MEAI 会再次发出审批请求而永不 Invoke。
            var pendingContinuations = _runtime.ApprovalService == null
                ? (IReadOnlyList<ApprovalContinuation>)Array.Empty<ApprovalContinuation>()
                : await _runtime.ApprovalService.ConsumeContinuationsAsync(SessionId, turnCts.Token).ConfigureAwait(false);
            // 仅当存在「已批准」续跑时解包 ApprovalRequired——否则 MEAI 无法 Invoke；
            // 纯拒绝续跑保持包装，配合 ToolApprovalResponseContent(Approved=false) 生成失败结果、零执行。
            var unwrapForApprovedResume = pendingContinuations.Any(c => c.Approved);

            var allowedTools = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var definition in _runtime.ToolDefinitions ?? new List<UnifiedToolDefinition>())
            {
                if (!string.IsNullOrWhiteSpace(definition.Name))
                    allowedTools.Add(definition.Name);
            }
            if (_options.ToolAllowlist is { Count: > 0 })
            {
                foreach (var name in _options.ToolAllowlist)
                {
                    if (!string.IsNullOrWhiteSpace(name))
                        allowedTools.Add(name);
                }
            }

            foreach (var definition in _runtime.ToolDefinitions ?? new List<UnifiedToolDefinition>())
            {
                // 审计目的（_purpose）：暴露给模型的 schema 统一注入可选目的参数（ToolPurpose 单源）；
                // Parameters 可能是 JsonElement 或 string，先归一为 JSON 文本再注入
                var schemaText = definition.Parameters switch
                {
                    JsonElement el when el.ValueKind == JsonValueKind.Object => el.GetRawText(),
                    string s => s,
                    _ => null,
                };
                AIFunction registryFn = new RegistryToolFunction(
                    definition.Name, definition.Description, ToJsonElement(ToolPurpose.InjectSchema(schemaText)),
                    _runtime.ToolExecutor, SessionId, bridge, turnId, allowedTools);
                // P0：高风险工具包 ApprovalRequiredAIFunction（后端硬名单，不信前端）。
                // B4 防双问：该工具已配置权限策略规则时让位给 ToolRegistry pre-execute 单点决策。
                var wrapForApproval = !unwrapForApprovedResume
                    && HighRiskToolPolicy.RequiresApproval(definition.Name)
                    && !await HasConfiguredRuleAsync(definition.Name, turnCts.Token).ConfigureAwait(false);
                toolFunctions.Add(wrapForApproval
                    ? new ApprovalRequiredAIFunction(registryFn)
                    : registryFn);
            }

            foreach (var extra in _options.ExtraTools ?? Array.Empty<IToolFunctionExtension>())
            {
                extraToolDeclarations.Add(extra);
                toolFunctions.Add(new ExitToolAIFunction(extra.Name, extra.Description, extra.ParametersJsonSchema));
                if (!exitToolNames.Contains(extra.Name, StringComparer.OrdinalIgnoreCase))
                {
                    exitToolNames.Add(extra.Name);
                }
            }

            if (taskLoop && !exitToolNames.Contains(AgentOptions.TaskCompleteToolName, StringComparer.OrdinalIgnoreCase))
            {
                var taskComplete = new TaskCompleteToolFunction("ai-agent");
                extraToolDeclarations.Add(taskComplete);
                toolFunctions.Add(new TaskCompleteAIFunction(taskComplete.Description, taskComplete.ParametersJsonSchema));
                exitToolNames.Add(AgentOptions.TaskCompleteToolName);
            }

            var exitSet = new HashSet<string>(exitToolNames, StringComparer.OrdinalIgnoreCase);
            var protocolPrompt = taskLoop ? TaskLoopPrompts.Protocol(exitToolNames) : string.Empty;

            var stepIndex = 0;
            var firstStep = true;
            // 上一步是否为「纯文本未出口」的中间汇报步：是则本步强制工具调用（TaskLoop 续跑）。
            var forceToolCallThisStep = false;

            while (true)
            {
                if (turnCts.IsCancellationRequested)
                {
                    turnEndReason = TurnEndReason.Aborted;
                    break;
                }

                if (stepIndex >= _options.MaxStepsPerTurn)
                {
                    XTrace.Log.Warn("[MafTaskLoopAgent] 达到 MaxStepsPerTurn={0}，强制收束回合 SessionId={1}, TurnId={2}",
                        _options.MaxStepsPerTurn, SessionId, turnId);
                    turnEndReason = TurnEndReason.Completed;
                    break;
                }

                var stepId = $"{turnId}-{stepIndex}";
                var isContinuation = taskLoop && forceToolCallThisStep;
                var messages = _runtime.Store.DeriveMessages(SessionId);

                var stepClaimed = stepIndex > 0
                    ? inbox?.Claim(SessionId, atTurnBoundary: false).Items ?? Array.Empty<InboxItem>()
                    : Array.Empty<InboxItem>();

                Append(bridge, new StepStartEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, stepIndex));
                yield return new StepStarted(stepId, stepIndex);

                IReadOnlyList<InboxItem>? consumed = null;

                if (firstStep && claimed.Count > 0)
                {
                    Append(bridge, new UserMessageEvent(0, SessionId, DateTimeOffset.Now,
                        string.Join(Environment.NewLine, claimed.Where(i => !string.IsNullOrWhiteSpace(i.Content)).Select(i => i.Content)),
                        claimed[0].Source));
                    consumed = claimed;
                    firstStep = false;
                    messages = _runtime.Store.DeriveMessages(SessionId);
                }
                else
                {
                    firstStep = false;
                    foreach (var item in stepClaimed.Where(i => !string.IsNullOrWhiteSpace(i.Content)))
                    {
                        Append(bridge, new UserMessageEvent(0, SessionId, DateTimeOffset.Now, item.Content, item.Source));
                    }
                    consumed = stepClaimed;
                    messages = _runtime.Store.DeriveMessages(SessionId);
                }

                // agent/pre-step（waterfall，与 ReactLoopAgent 同拦截点）
                var preStep = _runtime.Events == null
                    ? new PreStepDecision.Allow()
                    : await _runtime.Events.WaterfallAsync<PreStepContext, PreStepDecision>(
                        "agent/pre-step",
                        new PreStepContext(SessionId, turnId, stepIndex, messages.Count,
                            consumed?.Where(i => !string.IsNullOrWhiteSpace(i.Content)).Select(i => i.Content).ToArray()),
                        () => Task.FromResult<PreStepDecision>(new PreStepDecision.Allow()));
                if (preStep is PreStepDecision.Abort abort)
                {
                    XTrace.Log.Warn("[MafTaskLoopAgent] agent/pre-step 中止回合: {0}", abort.Reason);
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Aborted));
                    yield return new StepCompleted(stepId, StepEndReason.Aborted);
                    turnEndReason = TurnEndReason.Aborted;
                    break;
                }

                // request/header：请求信封先落日志（不变量 2）
                var toolRefs = toolFunctions
                    .Select(UnwrapToolName)
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Cast<string>()
                    .Concat(extraToolDeclarations.Select(t => t.Name))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var renderedSystemPrompt = await RenderSystemPromptAsync(messages, toolRefs, turnCts.Token);
                if (!string.IsNullOrEmpty(protocolPrompt))
                {
                    renderedSystemPrompt = string.IsNullOrWhiteSpace(renderedSystemPrompt)
                        ? protocolPrompt
                        : renderedSystemPrompt + "\n\n" + protocolPrompt;
                }
                if (isContinuation)
                {
                    renderedSystemPrompt = (renderedSystemPrompt ?? string.Empty) + "\n\n" + TaskLoopPrompts.Continuation(exitToolNames);
                }
                // request/header 由 ForgeModelCallLogger 在每次内层模型请求发出前落盘（含 MAF 注入的完整历史），
                // 此处不再重复落一份步级信封（避免双写）。

                // ---- MAF 管线：一步 = 一次 MAF Run（内层 function-invocation 迭代自动推进） ----
                var chatClient = BuildPipeline(bridge, exitSet, toolRefs);
                // 工具只放在 per-run ChatOptions：MAF 会把 agent 级默认 ChatOptions.Tools 与 run 级合并
                // （实测重复追加），两处都放会导致同一工具声明两遍。
                var agentOptions = new ChatClientAgentOptions
                {
                    Id = $"maf-{SessionId}",
                    Name = "ForgeSelf Agent",
                    UseProvidedChatClientAsIs = true,
                    ChatOptions = new ChatOptions
                    {
                        ModelId = _runtime.ModelId,
                        Instructions = string.IsNullOrWhiteSpace(renderedSystemPrompt) ? null : renderedSystemPrompt
                    }
                };
                var agent = new ChatClientAgent(chatClient, agentOptions, NullLoggerFactory.Instance, null);
                var session = await agent.CreateSessionAsync(turnCts.Token).ConfigureAwait(false);

                var runOptions = new ChatClientAgentRunOptions(new ChatOptions
                {
                    ModelId = _runtime.ModelId,
                    Tools = toolFunctions.Count > 0 ? toolFunctions : null,
                    ToolMode = isContinuation ? ChatToolMode.RequireAny : ChatToolMode.Auto
                });

                var runMessages = messages.Select(ToChatMessage).ToList();
                // P0：已决策的审批以 ToolApprovalRequest+Response 对注入（仅首步消费一次）
                if (pendingContinuations.Count > 0 && stepIndex == 0)
                {
                    InjectApprovalContinuations(runMessages, pendingContinuations);
                    pendingContinuations = Array.Empty<ApprovalContinuation>();
                }

                // B7 请求级无进展看门狗：每收到一个 MAF 更新即重置（长流式回复不误杀）。
                using var stepCts = CancellationTokenSource.CreateLinkedTokenSource(turnCts.Token);
                stepCts.CancelAfter(_options.StepTimeout);

                // 泵：MAF Run 的消费在非迭代器方法内做（C# 迭代器禁止在含 catch 的 try 中 yield），
                // live 帧经无界通道转交本迭代器——AssistantDelta 仍实时流出。
                var channel = Channel.CreateUnbounded<TurnFrame>(new UnboundedChannelOptions
                {
                    SingleReader = true,
                    SingleWriter = true
                });
                var runState = new MafRunState();
                var pump = PumpRunAsync(agent, session, runOptions, runMessages, stepCts, turnCts, channel.Writer, bridge, runState);

                await foreach (var frame in channel.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
                {
                    yield return frame;
                }

                await pump.ConfigureAwait(false); // 异常已在泵内捕获，此处仅观察完成

                string? requestError = runState.Error;
                var requestTimedOut = runState.TimedOut;
                var aborted = runState.Aborted;

                // ---- 取消 / 超时 / 失败出口（与 ReactLoopAgent 同语义） ----
                if (aborted)
                {
                    Append(bridge, new AssistantAttemptEvent(0, SessionId, DateTimeOffset.Now, string.Empty, "aborted", _runtime.ModelId));
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Aborted));
                    yield return new StepCompleted(stepId, StepEndReason.Aborted);
                    turnEndReason = TurnEndReason.Aborted;
                    break;
                }

                // P0：高风险工具审批请求 → 挂起回合，等用户 Decide 后以 ToolApprovalResponseContent 续跑
                if (runState.AwaitingApproval)
                {
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Suspended));
                    yield return new StepCompleted(stepId, StepEndReason.Suspended);
                    turnEndReason = TurnEndReason.Suspended;
                    break;
                }

                if (requestTimedOut)
                {
                    // PILOT-079 B3/P1②（PC-013 同族）：看门狗触发时零产出（无正文、无工具调用）
                    // = 上游死链，没有现场可保留；静默挂起会让用户永远等不到错误帧 → 走显式失败
                    // 出口（镜像 requestError）。有部分产出的超时仍挂起：半截内容可经 steer 恢复续跑。
                    if (!runState.HasText && !runState.HasToolCall)
                    {
                        var timeoutError = $"模型请求超时且零产出：模型 {_runtime.ModelId} 在看门狗窗口内未返回任何字节，上游可能宕机或网络不可达";
                        XTrace.Log.Warn("[MafTaskLoopAgent] {0}（SessionId={1}, StepId={2}）", timeoutError, SessionId, stepId);
                        Append(bridge, new AssistantAttemptEvent(0, SessionId, DateTimeOffset.Now, string.Empty, "request-timeout-empty", _runtime.ModelId));
                        Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Failed));
                        yield return new StepCompleted(stepId, StepEndReason.Failed);
                        yield return new TurnFailed(stepId, timeoutError);
                        turnEndReason = TurnEndReason.Aborted;
                        break;
                    }

                    Append(bridge, new AssistantAttemptEvent(0, SessionId, DateTimeOffset.Now, string.Empty, "request-timeout", _runtime.ModelId));
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Suspended));
                    yield return new StepCompleted(stepId, StepEndReason.Suspended);
                    turnEndReason = TurnEndReason.Suspended;
                    break;
                }

                if (requestError != null)
                {
                    Append(bridge, new AssistantAttemptEvent(0, SessionId, DateTimeOffset.Now, string.Empty, requestError, _runtime.ModelId));
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Failed));
                    yield return new StepCompleted(stepId, StepEndReason.Failed);
                    yield return new TurnFailed(stepId, requestError);
                    turnEndReason = TurnEndReason.Aborted;
                    break;
                }

                // ---- 出口判定 ----
                var exit = bridge.TryTakeExit();
                if (exit != null)
                {
                    XTrace.Log.Info("[MafTaskLoopAgent] 出口工具 {0} 收束回合 SessionId={1}, TurnId={2}", exit.Value.ToolName, SessionId, turnId);
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.ExitTool));
                    yield return new StepCompleted(stepId, StepEndReason.ExitTool);
                    yield return new ExitToolInvoked(exit.Value.ToolName, exit.Value.ArgsJson);
                    ConfirmIfCommitted(bridge, consumed);
                    turnEndReason = TurnEndReason.Completed;
                    break;
                }

                // ---- 空响应检测：本步 MAF Run 未产生任何模型产出（无正文、无工具调用、无出口） ----
                if (!runState.HasText && !runState.HasToolCall)
                {
                    var emptyError = $"MAF Run 未产生任何模型产出：模型 {_runtime.ModelId} 可能不存在、未启用或上游不可用";
                    XTrace.Log.Warn("[MafTaskLoopAgent] {0}（SessionId={1}, StepId={2}）", emptyError, SessionId, stepId);
                    Append(bridge, new AssistantAttemptEvent(0, SessionId, DateTimeOffset.Now, string.Empty, emptyError, _runtime.ModelId));
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Failed));
                    yield return new StepCompleted(stepId, StepEndReason.Failed);
                    yield return new TurnFailed(stepId, emptyError);
                    turnEndReason = TurnEndReason.Aborted;
                    break;
                }

                // ---- 纯文本且未出口 ----
                if (taskLoop && exitSet.Count > 0 && HadToolCallInTurn())
                {
                    // 本回合已用过工具且模型只回了文本：落中间汇报（已由 logger 落 assistant/message），
                    // 不结束回合 → 续跑（下一步强制工具调用）。
                    XTrace.Log.Info("[MafTaskLoopAgent] 任务循环续跑（模型纯文本未出口）SessionId={0}, TurnId={1}, Step={2}",
                        SessionId, turnId, stepIndex);
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Completed));
                    yield return new StepCompleted(stepId, StepEndReason.Completed);
                    ConfirmIfCommitted(bridge, consumed);
                    forceToolCallThisStep = true;
                    stepIndex++;
                    continue;
                }

                // agent/turn-stopping（与 ReactLoopAgent 同拦截点，串行裁决）：无监听器 → null → 视为收束。
                var stopping = _runtime.Events == null
                    ? true
                    : await _runtime.Events.SerialAsync<TurnStoppingContext, bool?>(
                        "agent/turn-stopping",
                        new TurnStoppingContext(SessionId, turnId, stepIndex, ToolCallsPending: false)) ?? true;
                if (!stopping)
                {
                    // 监听器明确要求再跑一步：落本步 end，继续（不强制工具调用）。
                    Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Completed));
                    yield return new StepCompleted(stepId, StepEndReason.Completed);
                    ConfirmIfCommitted(bridge, consumed);
                    forceToolCallThisStep = false;
                    stepIndex++;
                    continue;
                }

                // 无续跑语义（纯问答或未开 TaskLoop）：本步即最终答复，回合收束。
                Append(bridge, new StepEndEvent(0, SessionId, DateTimeOffset.Now, turnId, stepId, StepEndReason.Completed));
                yield return new StepCompleted(stepId, StepEndReason.Completed);
                ConfirmIfCommitted(bridge, consumed);
                forceToolCallThisStep = false;
                break;
            }

            // B2②③：回合收束前冻结结果收据（run/receipt）+ 执行出口验收（run/verify）。
            // 仅正常收束生效；纯问答回合（零工具调用）不产收据、不跑验收（现状行为不变）。
            if (turnEndReason == TurnEndReason.Completed)
            {
                await FreezeTurnReceiptAndVerifyAsync(bridge, turnId, ct);
            }
            Append(bridge, new TurnEndEvent(0, SessionId, DateTimeOffset.Now, turnId, turnEndReason));
            yield return new TurnCompleted(turnId, turnEndReason);
        }
        finally
        {
            lock (_sync)
            {
                _status = AgentStatus.Idle;
            }
            _turnCts?.Dispose();
            _turnCts = null;
        }
    }

    /// <inheritdoc />
    public Task CancelAsync(AgentCancelCause cause, bool keepInbox = false)
    {
        if (!keepInbox)
        {
            _runtime.Inbox?.Clear(SessionId);
        }

        XTrace.Log.Info("[MafTaskLoopAgent] 收到取消请求 SessionId={0}, Cause={1}", SessionId, cause.GetType().Name);
        _turnCts?.Cancel();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task WhenIdleAsync(CancellationToken ct = default)
    {
        while (Status == AgentStatus.Running && !ct.IsCancellationRequested)
        {
            await Task.Delay(10, ct);
        }
    }

    /// <summary>释放：取消在跑的回合并注销。</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        await CancelAsync(new AgentCancelCause.Disposed(), keepInbox: true);
    }

    // ---- 内部 ----

    /// <summary>一次 MAF Run 的终态（泵线程写、主循环读）。</summary>
    private sealed class MafRunState
    {
        public bool Aborted;
        public bool TimedOut;
        public string? Error;

        /// <summary>本步是否产出过正文（上游空响应检测用）。</summary>
        public bool HasText;

        /// <summary>本步是否发生过工具执行（含出口工具）。</summary>
        public bool HasToolCall;

        /// <summary>本步收到 ToolApprovalRequestContent，须挂起等人工审批。</summary>
        public bool AwaitingApproval;
    }

    /// <summary>
    /// 消费一次 MAF Run 的流式输出：AssistantDelta → 通道；桥上积压帧 → 通道；
    /// 取消/超时/异常写终态。放非迭代器方法里是为了合法使用 try/catch。
    /// </summary>
    private async Task PumpRunAsync(
        ChatClientAgent agent,
        AgentSession session,
        ChatClientAgentRunOptions runOptions,
        List<ChatMessage> runMessages,
        CancellationTokenSource stepCts,
        CancellationTokenSource turnCts,
        ChannelWriter<TurnFrame> writer,
        MafLoopBridge bridge,
        MafRunState state)
    {
        try
        {
            await foreach (var update in agent.RunStreamingAsync(runMessages, session, runOptions, stepCts.Token)
                .ConfigureAwait(false))
            {
                // 有产出即重置看门狗
                stepCts.CancelAfter(_options.StepTimeout);

                if (update.Contents != null)
                {
                    foreach (var content in update.Contents)
                    {
                        if (content is TextContent { Text: { Length: > 0 } text })
                        {
                            state.HasText = true;
                            await writer.WriteAsync(new AssistantDelta(text)).ConfigureAwait(false);
                        }
                        else if (content is ToolApprovalRequestContent approvalReq)
                        {
                            // P0：落审批记录 + 会话事件，挂起回合（不得 Invoke）
                            await HandleApprovalRequestAsync(approvalReq, bridge, state, stepCts.Token)
                                .ConfigureAwait(false);
                        }
                        // FunctionCallContent/FunctionResultContent 的日志与帧由
                        // RegistryToolFunction（执行层）落；此处不再重复（避免双写）。
                    }
                }

                foreach (var frame in bridge.DrainFrames())
                {
                    if (frame is ToolStarted) state.HasToolCall = true;
                    await writer.WriteAsync(frame).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (turnCts.IsCancellationRequested)
        {
            state.Aborted = true;
        }
        catch (OperationCanceledException) when (stepCts.IsCancellationRequested)
        {
            state.TimedOut = true;
        }
        catch (Exception ex)
        {
            state.Error = ex.Message;
            XTrace.Log.Error("[MafTaskLoopAgent] MAF Run 失败 SessionId={0}: {1}", SessionId, ex.Message);
        }
        finally
        {
            foreach (var frame in bridge.DrainFrames())
            {
                await writer.WriteAsync(frame).ConfigureAwait(false);
            }
            writer.TryComplete();
        }
    }

    /// <summary>
    /// 构建 MAF 客户端管线：FunctionInvokingChatClient（短路出口 + 迭代上限）→
    /// ForgeModelCallLogger（逐模型请求日志）→ ForgeChatClientAdapter（IAIProvider 适配）。
    /// </summary>
    private IChatClient BuildPipeline(MafLoopBridge bridge, HashSet<string> exitSet, IReadOnlyList<string> toolRefs)
    {
        var auditMain = _runtime.AuditSessionKey ?? SessionId;
        var auditAux = _runtime.AuditAuxiliarySessionKey;
        if (string.IsNullOrWhiteSpace(auditAux)
            && !string.Equals(auditMain, SessionId, StringComparison.Ordinal))
            auditAux = SessionId;
        IChatClient adapter = _runtime.Pipeline != null
            ? new ForgeChatClientAdapter(_runtime.Pipeline, _runtime.ModelId, auditMain, _runtime.AuditRunId, auditAux)
            : new ForgeChatClientAdapter(_runtime.Provider, _runtime.ModelId);
        var logger = new ForgeModelCallLogger(adapter, _runtime.Store, SessionId, _runtime.ModelId, toolRefs);

        return new ChatClientBuilder(logger)
            .UseFunctionInvocation(NullLoggerFactory.Instance, fcc =>
            {
                fcc.MaximumIterationsPerRequest = Math.Max(1, _options.MaxStepsPerTurn);
                fcc.IncludeDetailedErrors = false;
                fcc.FunctionInvoker = (context, invokeCt) =>
                {
                    var toolName = context.CallContent?.Name ?? string.Empty;
                    if (exitSet.Contains(toolName))
                    {
                        return ExitToolInvokeAsync(bridge, context, toolName);
                    }

                    // P0：不得绕过审批——ApprovalRequiredAIFunction 应由 MEAI 换成 ToolApprovalRequestContent；
                    // 若仍落到此处，fail-closed 拒绝 Invoke（不执行原参数工具）。
                    if (context.Function is ApprovalRequiredAIFunction)
                    {
                        XTrace.Log.Warn(
                            "[MafTaskLoopAgent] FunctionInvoker 拦截未批准的 ApprovalRequiredAIFunction: {0}",
                            toolName);
                        return ValueTask.FromResult<object?>(JsonSerializer.Serialize(new
                        {
                            success = false,
                            error = "该工具需要审批，尚未批准，已拒绝执行（fail-closed）"
                        }, ForgeJson.Default));
                    }

                    return context.Function?.InvokeAsync(context.Arguments, invokeCt)
                        ?? ValueTask.FromResult<object?>(null);
                };
            })
            .Build();
    }

    /// <summary>处理 MEAI 审批请求：持久化 + 会话事件 + 标记挂起。</summary>
    private async Task HandleApprovalRequestAsync(
        ToolApprovalRequestContent approvalReq,
        MafLoopBridge bridge,
        MafRunState state,
        CancellationToken ct)
    {
        state.AwaitingApproval = true;
        var toolCall = approvalReq.ToolCall as FunctionCallContent;
        var toolName = toolCall?.Name ?? "(unknown)";
        var callId = toolCall?.CallId ?? approvalReq.RequestId;
        var argsJson = ForgeChatMessageMapperSerialize(toolCall?.Arguments);

        long approvalId = 0;
        if (_runtime.ApprovalService != null)
        {
            var dto = await _runtime.ApprovalService.CreatePendingAsync(new ApprovalCreateRequest
            {
                SessionId = SessionId,
                ToolName = toolName,
                ArgsJson = argsJson,
                Description = $"高风险工具 {toolName} 需要审批后执行",
                RiskLevel = HighRiskToolPolicy.RiskHigh,
                MeaiRequestId = approvalReq.RequestId,
                CallId = callId,
                Timeout = HighRiskToolPolicy.DefaultTimeout,
            }, ct).ConfigureAwait(false);
            approvalId = dto.Id;
        }
        else
        {
            XTrace.Log.Warn("[MafTaskLoopAgent] 收到审批请求但未注入 IApprovalService，仅挂起: tool={0}", toolName);
        }

        Append(bridge, new ToolApprovalRequestEvent(
            0, SessionId, DateTimeOffset.Now,
            approvalId, approvalReq.RequestId, callId, toolName, argsJson, HighRiskToolPolicy.RiskHigh));

        XTrace.Log.Info(
            "[MafTaskLoopAgent] 审批挂起 SessionId={0} ApprovalId={1} Tool={2} MeaiRequestId={3}",
            SessionId, approvalId, toolName, approvalReq.RequestId);
    }

    /// <summary>
    /// 把已决策审批以 MEAI 协议续跑：assistant 侧补 <see cref="ToolApprovalRequestContent"/>，
    /// user 侧跟 <see cref="ToolApprovalResponseContent"/>（ToolCall 携带原始参数）。
    /// FunctionInvokingChatClient 按批准执行 / 按拒绝生成失败结果喂回模型。
    /// </summary>
    private void InjectApprovalContinuations(List<ChatMessage> runMessages, IReadOnlyList<ApprovalContinuation> continuations)
    {
        if (continuations.Count == 0) return;

        var responseContents = new List<AIContent>();
        foreach (var c in continuations)
        {
            var fcc = new FunctionCallContent(c.CallId, c.ToolName, ParseCallArguments(c.ArgsJson));
            // 用 CreateResponse 保证与 RequestId/ToolCall 关联一致（Approved=false 时 MEAI 生成失败结果、不 Invoke）
            var request = new ToolApprovalRequestContent(c.MeaiRequestId, fcc);
            responseContents.Add(request.CreateResponse(c.Approved, c.Note));
            XTrace.Log.Info(
                "[MafTaskLoopAgent] 注入审批续跑 ApprovalId={0} approved={1} tool={2}",
                c.Id, c.Approved, c.ToolName);
        }

        runMessages.Add(new ChatMessage(ChatRole.User, responseContents));
    }

    private static string? UnwrapToolName(AITool tool) => tool switch
    {
        ApprovalRequiredAIFunction a => a.Name,
        RegistryToolFunction r => r.Name,
        AIFunction f => f.Name,
        _ => null
    };

    private static string ForgeChatMessageMapperSerialize(IDictionary<string, object?>? arguments)
    {
        if (arguments == null || arguments.Count == 0) return "{}";
        try
        {
            return JsonSerializer.Serialize(arguments, ForgeJson.Default);
        }
        catch
        {
            return "{}";
        }
    }

    /// <summary>
    /// B4 防双问：该工具是否已配置权限策略显式规则（会话记忆的 Agent + 全局兜底）。
    /// 服务缺席/查询失败一律按未配置处理（保持既有 MAF 包装，零配置红线不回退）。
    /// </summary>
    private async Task<bool> HasConfiguredRuleAsync(string toolName, CancellationToken ct)
    {
        var profiles = _runtime.PermissionProfiles;
        if (profiles == null) return false;
        try
        {
            return await profiles.HasRuleForToolAsync(SessionId, toolName, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[MafTaskLoopAgent] 权限规则查询失败按未配置处理: tool={0} err={1}", toolName, ex.Message);
            return false;
        }
    }

    /// <summary>
    /// 出口工具短路执行：按 B7「声明即出口」语义落 tool/call + tool/result（Ok）日志，
    /// 记录出口声明，置 <see cref="FunctionInvocationContext.Terminate"/> 收束 MAF 内层循环。
    /// </summary>
    private static async ValueTask<object?> ExitToolInvokeAsync(
        MafLoopBridge bridge, FunctionInvocationContext context, string toolName)
    {
        var argsJson = ForgeChatMessageMapperSerialize(context.CallContent?.Arguments);
        var summary = ExtractTaskCompleteSummary(argsJson);
        var callId = string.IsNullOrEmpty(context.CallContent?.CallId)
            ? $"exit-{Guid.NewGuid().ToString("N")[..8]}"
            : context.CallContent!.CallId;

        await bridge.RecordToolStartAsync(callId, toolName, argsJson, default).ConfigureAwait(false);
        bridge.SetExit(toolName, argsJson, summary);
        var resultJson = JsonSerializer.Serialize(new { success = true, recorded = true }, ForgeJson.Default);
        await bridge.RecordToolEndAsync(callId, toolName, resultJson, ToolOutcome.Ok, 0, default).ConfigureAwait(false);

        context.Terminate = true;
        return resultJson;
    }

    private static string ExtractTaskCompleteSummary(string argsJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(argsJson);
            if (doc.RootElement.TryGetProperty("summary", out var summary)
                && summary.ValueKind == JsonValueKind.String)
            {
                return summary.GetString() ?? string.Empty;
            }
        }
        catch
        {
            // 非法参数：摘要留空，原始参数仍在 ArgsJson 里可审计
        }
        return string.Empty;
    }

    /// <summary>渲染本步系统提示：基础系统提示 + 长期记忆上下文块（与 ReactLoopAgent 同语义）。</summary>
    private async Task<string> RenderSystemPromptAsync(IReadOnlyList<Message> messages, IReadOnlyList<string> toolRefs, CancellationToken ct)
    {
        var systemPrompt = _runtime.SystemPrompt ?? string.Empty;

        if (_runtime.MemoryPromptProvider == null || !toolRefs.Contains("memory_relevant"))
        {
            return systemPrompt;
        }

        var lastUser = messages.LastOrDefault(m => string.Equals(m.Role, "user", StringComparison.OrdinalIgnoreCase))?.Content;
        if (string.IsNullOrWhiteSpace(lastUser))
        {
            return systemPrompt;
        }

        var memoryText = await _runtime.MemoryPromptProvider(lastUser!, _runtime.ToolDefinitions, ct);
        if (string.IsNullOrWhiteSpace(memoryText))
        {
            return systemPrompt;
        }

        return string.IsNullOrWhiteSpace(systemPrompt)
            ? memoryText!
            : memoryText + Environment.NewLine + Environment.NewLine + systemPrompt;
    }

    /// <summary>本回合到当前为止是否发生过工具调用（依据日志 tool/call 事件，纯函数于日志）。</summary>
    private bool HadToolCallInTurn()
    {
        // 工具轨迹要看原始日志（模型派生消息不含轨迹）：从队尾扫回最近的 turn/start。
        var events = _runtime.Store.Replay(SessionId);
        for (var i = events.Count - 1; i >= 0; i--)
        {
            if (events[i] is ToolCallEvent) return true;
            if (events[i] is TurnStartEvent) return false; // 只看本回合
        }
        return false;
    }

    // ---- B2②③：Run 结果收据 + 出口验收（战役批 B2） ----

    private static readonly JsonSerializerOptions ReceiptJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    /// <summary>
    /// 回合正常收束（Completed）时：
    /// ① 有工具调用的任务回合冻结结果收据（<c>run/receipt</c>，append-only 天然不可变）；
    /// ② 配置了 <see cref="AgentOptions.ExitCriteria"/> 时执行确定性验收并落 <c>run/verify</c>。
    /// 收据事实来源 = 本回合日志（最后一个 turn/start 之后的 tool/call + tool/result）。
    /// 校验器缺席且判据已配置 = fail-safe 不通过（绝不假绿，BR-2）。
    /// </summary>
    private async Task FreezeTurnReceiptAndVerifyAsync(MafLoopBridge bridge, string turnId, CancellationToken ct)
    {
        var events = _runtime.Store.Replay(SessionId);

        // 定位本回合边界：turn/start 之后到当前全部归属本回合
        var startIdx = 0;
        for (var i = events.Count - 1; i >= 0; i--)
        {
            if (events[i] is TurnStartEvent ts && string.Equals(ts.TurnId, turnId, StringComparison.Ordinal))
            {
                startIdx = i;
                break;
            }
        }

        var files = new List<RunReceiptFile>();
        var toolCallCount = 0;
        var toolOkCount = 0;
        string? exitSummary = null;
        string? lastAssistant = null;

        for (var i = startIdx; i < events.Count; i++)
        {
            switch (events[i])
            {
                case ToolCallEvent call:
                {
                    toolCallCount++;
                    var change = ToolCallFileExtractor.ChangeOf(call.ToolName);
                    if (change != null)
                    {
                        foreach (var path in ToolCallFileExtractor.ExtractFromCall(call.ToolName, call.ArgsJson))
                        {
                            files.Add(new RunReceiptFile(path, change));
                        }
                    }

                    if (string.Equals(call.ToolName, AgentOptions.TaskCompleteToolName, StringComparison.OrdinalIgnoreCase))
                    {
                        exitSummary ??= ExtractTaskCompleteSummary(call.ArgsJson);
                    }

                    break;
                }

                case ToolResultEvent done:
                    if (done.Outcome == ToolOutcome.Ok) toolOkCount++;
                    break;

                case AssistantMessageEvent msg when !string.IsNullOrWhiteSpace(msg.Content):
                    lastAssistant = msg.Content;
                    break;
            }
        }

        if (toolCallCount == 0)
        {
            return; // 纯问答回合：不产收据、不跑验收
        }

        var summary = TruncateReceiptText(exitSummary ?? lastAssistant ?? string.Empty, 300);
        var receipt = new RunResultReceipt
        {
            RunId = 0, // 开放任务回合无 AgentRun，以 sessionId 定位日志
            Status = "Completed",
            Summary = summary,
            FilesChanged = files
                .GroupBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList(),
            ToolCallCount = toolCallCount,
            ToolOkCount = toolOkCount,
            FrozenAt = DateTimeOffset.Now
        };
        Append(bridge, new RunReceiptEvent(0, SessionId, DateTimeOffset.Now, 0,
            JsonSerializer.Serialize(receipt, ReceiptJsonOptions)));
        XTrace.Log.Info("[MafTaskLoopAgent] 结果收据已冻结（run/receipt）SessionId={0}, TurnId={1}, 文件 {2} 个, 工具 {3}/{4}",
            SessionId, turnId, receipt.FilesChanged.Count, toolOkCount, toolCallCount);

        // 出口验收（ExitCriteria 配置时才进 Verify 阶段）
        var criteria = _options.ExitCriteria;
        if (criteria is not { Count: > 0 }) return;

        var inputs = new RunVerifyInputs(summary, receipt.FilesChanged.Select(f => f.Path).ToList());
        var outcome = _runtime.RunVerify != null
            ? await _runtime.RunVerify.VerifyAsync(criteria, inputs, ct).ConfigureAwait(false)
            : RunVerifyService.VerifierAbsent(criteria.Count);
        Append(bridge, new RunVerifyEvent(0, SessionId, DateTimeOffset.Now, 0, outcome.Status.ToString(), outcome.Items));
        XTrace.Log.Info("[MafTaskLoopAgent] 出口验收完成（run/verify）SessionId={0}, Status={1}, 未过 {2} 条",
            SessionId, outcome.Status, outcome.Items.Count(it => !it.Passed));
    }

    /// <summary>收据摘要截断（防超长产出撑爆日志行）。</summary>
    private static string TruncateReceiptText(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length <= max ? text : text[..max] + "…";
    }

    /// <summary>日志尾是否为 user/message（与 ReactLoopAgent 同语义）。</summary>
    private bool LogEndsWithUserMessage()
    {
        var events = _runtime.Store.Replay(SessionId);
        if (events.Count == 0) return false;

        for (var i = events.Count - 1; i >= 0; i--)
        {
            if (events[i] is UserMessageEvent) return true;
            if (events[i] is SystemMessageEvent or AssistantMessageEvent or ToolResultEvent) return false;
        }

        return false;
    }

    private void Append(MafLoopBridge bridge, SessionEvent evt)
        => _runtime.Store.Append(SessionId, evt);

    private void ConfirmIfCommitted(MafLoopBridge bridge, IReadOnlyList<InboxItem>? consumed)
    {
        if (consumed == null || consumed.Count == 0) return;

        if (_runtime.Inbox is IInboxConfirmation confirmable)
        {
            confirmable.ConfirmClaimed(SessionId, consumed);
            return;
        }

        _runtime.Store.Append(SessionId, new InboxSplicedEvent(0, SessionId, DateTimeOffset.Now,
            InboxTarget.NextStep, InboxOps.Claimed, consumed));
    }

    /// <summary>宿主派生消息 → M.E.AI ChatMessage。</summary>
    private static ChatMessage ToChatMessage(Message m)
    {
        var contents = new List<AIContent>();

        if (!string.IsNullOrEmpty(m.Content))
        {
            contents.Add(new TextContent(m.Content));
        }

        var isToolRole = string.Equals(m.Role, "tool", StringComparison.OrdinalIgnoreCase);
        if (isToolRole && !string.IsNullOrEmpty(m.CallId))
        {
            // 工具结果消息：FunctionResultContent 承载（role=Tool 由 ChatRole 表达）
            contents.Clear();
            contents.Add(new FunctionResultContent(m.CallId, m.Content ?? string.Empty));
            return new ChatMessage(ChatRole.Tool, contents);
        }

        if (m.ToolCalls is { Count: > 0 })
        {
            foreach (var tc in m.ToolCalls)
            {
                // PC-015 自愈（2026-10-29）：历史里的空名调用（旧缺陷落库的空壳）不再出门，
                // 否则 OpenAISdkAdapter.BuildChatMessages 构造 ChatToolCall(functionName:"") 直接抛参异常，
                // 毒化会话此后每条消息 1~2ms 内必败。空壳的 CallId 均无真实 tool/result 配对，无孤儿问题。
                if (string.IsNullOrWhiteSpace(tc.ToolName))
                {
                    continue;
                }
                contents.Add(new FunctionCallContent(tc.CallId, tc.ToolName, ParseCallArguments(tc.ArgsJson)));
            }
        }

        var role = string.Equals(m.Role, "assistant", StringComparison.OrdinalIgnoreCase) ? ChatRole.Assistant
            : string.Equals(m.Role, "system", StringComparison.OrdinalIgnoreCase) ? ChatRole.System
            : ChatRole.User;

        return new ChatMessage(role, contents);
    }

    private static Dictionary<string, object?> ParseCallArguments(string? argsJson)
    {
        var dict = new Dictionary<string, object?>();
        if (string.IsNullOrWhiteSpace(argsJson)) return dict;
        try
        {
            using var doc = JsonDocument.Parse(argsJson);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                dict[prop.Name] = prop.Value.Clone();
            }
        }
        catch
        {
        }
        return dict;
    }

    private static JsonElement ToJsonElement(object? parameters)
    {
        switch (parameters)
        {
            case JsonElement element when element.ValueKind is JsonValueKind.Object:
                return element.Clone();
            case string text when !string.IsNullOrWhiteSpace(text):
                try { return JsonSerializer.Deserialize<JsonElement>(text); }
                catch { break; }
        }
        return JsonSerializer.Deserialize<JsonElement>("{\"type\":\"object\"}");
    }
}

/// <summary>
/// 内层模型请求日志（PILOT-051 FR-2.4）：每个 MAF 内层模型请求落 <c>request/header</c>，
/// 响应完成后落 <c>assistant/message</c>（含 ToolCallRef 与 usage）——保持与 ReactLoopAgent
/// 逐请求一致的日志序（request/header → assistant/message → tool/call → tool/result）。
/// </summary>
internal sealed class ForgeModelCallLogger : DelegatingChatClient
{
    private readonly ISessionStore _store;
    private readonly string _sessionId;
    private readonly string _modelId;
    private readonly IReadOnlyList<string> _toolRefs;

    public ForgeModelCallLogger(IChatClient inner, ISessionStore store, string sessionId, string modelId,
        IReadOnlyList<string> toolRefs)
        : base(inner)
    {
        _store = store;
        _sessionId = sessionId;
        _modelId = modelId;
        _toolRefs = toolRefs;
    }

    /// <inheritdoc />
    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var renderedSystemPrompt = ForgeChatMessageMapper.RenderSystemPrompt(messages, options);
        _store.Append(_sessionId, new RequestHeaderEvent(0, _sessionId, DateTimeOffset.Now, _modelId,
            renderedSystemPrompt, _toolRefs));

        var contentBuilder = new StringBuilder();
        List<ToolCallRef>? calls = null;
        UsageInfo? usage = null;
        string? finish = null;

        await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken)
            .ConfigureAwait(false))
        {
            if (update.Contents != null)
            {
                foreach (var content in update.Contents)
                {
                    switch (content)
                    {
                        case TextContent { Text: { Length: > 0 } text }:
                            contentBuilder.Append(text);
                            break;
                        case FunctionCallContent fcc:
                            calls ??= new List<ToolCallRef>();
                            calls.Add(new ToolCallRef(fcc.CallId, fcc.Name ?? string.Empty,
                                JsonSerializer.Serialize(fcc.Arguments ?? new Dictionary<string, object?>(), ForgeJson.Default)));
                            break;
                        case UsageContent usageContent:
                            usage = new UsageInfo(
                                usageContent.Details.InputTokenCount ?? 0,
                                usageContent.Details.OutputTokenCount ?? 0,
                                usageContent.Details.CachedInputTokenCount);
                            break;
                    }
                }
            }

            if (update.FinishReason != null)
            {
                finish = update.FinishReason.Value.Value;
            }

            yield return update;
        }

        _store.Append(_sessionId, new AssistantMessageEvent(0, _sessionId, DateTimeOffset.Now,
            contentBuilder.ToString(), calls, usage, finish ?? "stop"));
    }
}
