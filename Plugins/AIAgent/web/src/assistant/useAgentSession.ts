import { computed, onMounted, onUnmounted, reactive, ref, watch } from 'vue'
import * as api from './api'
import { agentAuthHeaders } from './http'
import { resolveSessionTitleFallback } from '../sessionTitle'
import {
  APPROVAL_POLL_MS,
  fetchSessionApprovals,
  shouldPollApprovals,
  submitApprovalDecision,
} from '../approvalAsk'
import type { AskItem } from '../composerContext'
import {
  activeStuckFromThread,
  askItemsFromThreadItems,
  mergeAskItems,
} from './composerAsk'
import {
  applyEvent,
  applyPendingApprovalCards,
  defaultCatalog,
  emptyThreadState,
  extractCodeFences,
  isSettledStatus,
  noSessionProjectDetail,
  parseHostProjectsResponse,
  pickDefaultAgentId,
  pickSurfaceSessionId,
  primaryKind,
  resolveActiveStuckState,
  stripContextNote,
  toolApprovalCards,
  withContextNote,
  type ThreadState,
} from './session.logic'
import { subscribeSessionEvents } from './sse'
import type {
  AgentAssistantLayout,
  AgentAttachment,
  AgentCatalogAgent,
  AgentCatalogModel,
  AgentEmbed,
  AgentEmbedContext,
  AgentMode,
  AgentSessionSummary,
  AgentToolScope,
  AgentWorkspacePanelId,
} from './types'

export interface UseAgentSessionOptions {
  layout: () => AgentAssistantLayout
  context: () => AgentEmbedContext | undefined
  toolScope: () => AgentToolScope | undefined
  surfaceKey?: () => string | undefined
  /** 嵌入方指定的默认智能体名称（如「通用助手」）；名单缺失时退回首项。 */
  defaultAgentName?: () => string | undefined
  /** 为 true 时新建/打开会话都会把 agentId 锁定为 defaultAgentName 对应角色（嵌入侧栏用）。 */
  lockDefaultAgent?: () => boolean
  /** 嵌入方给的宿主上下文说明，随每条消息发给模型（界面不展示这段）。 */
  contextNote?: () => string | undefined
}

export function useAgentSession(opts: UseAgentSessionOptions) {
  const sessions = ref<AgentSessionSummary[]>([])
  const activeId = ref<string | null>(null)
  const thread = reactive<ThreadState>(emptyThreadState())
  const title = ref('新会话')
  const mode = ref<AgentMode>('open')
  const agentId = ref('')
  const modelId = ref('')
  const draft = ref('')
  const attachments = ref<AgentAttachment[]>([])
  const attachOpen = ref(false)
  const agents = ref<AgentCatalogAgent[]>([])
  const models = ref<AgentCatalogModel[]>([])
  const error = ref('')
  const workspacePanel = ref<AgentWorkspacePanelId>('catalog')
  const workspaceDetail = ref<Record<string, unknown> | null>(null)
  /** 目录页上的项目清单。与 workspaceDetail 分开：打开计划等子面板时不能把项目列表清掉。 */
  const projectPickerDetail = ref<Record<string, unknown> | null>(null)
  const memoryDraft = ref('')
  const panelLayer = ref<'chat' | 'sessions' | 'workspace'>('chat')
  const loading = ref(false)
  const revising = ref(false)
  const reviseNote = ref('')
  const stuckInput = ref('')

  let stopEvents: (() => void) | null = null
  let adoptSeq = 0
  const surfaceSessionMemory = new Map<string, string>()

  function resolvedSurfaceKey(): string {
    return (opts.surfaceKey?.() ?? opts.context()?.surfaceKey ?? '').trim()
  }

  function applyLockedDefaultAgent() {
    if (!opts.lockDefaultAgent?.()) return
    const wanted = pickDefaultAgentId(agents.value, opts.defaultAgentName?.())
    if (wanted) agentId.value = wanted
  }

  async function ensureLockedAgentOnSession(sessionId: string, currentAgentId?: string) {
    if (!opts.lockDefaultAgent?.()) return
    const wanted = pickDefaultAgentId(agents.value, opts.defaultAgentName?.())
    if (!wanted || wanted === (currentAgentId ?? '')) return
    agentId.value = wanted
    try {
      await api.patchSession(sessionId, { agentId: wanted })
    } catch (e) {
      report(e)
    }
  }

  function clearSurfaceView() {
    stopEvents?.()
    stopEvents = null
    activeId.value = null
    Object.assign(thread, emptyThreadState())
    title.value = '新会话'
    workspacePanel.value = 'catalog'
    workspaceDetail.value = null
    if (opts.layout() === 'panel') panelLayer.value = 'chat'
  }

  const embed = (): AgentEmbed => {
    const ctx = opts.context()
    const pluginId = ctx?.pluginId || 'ai-agent'
    return {
      surface: opts.layout(),
      pluginId,
      surfaceKey: opts.surfaceKey?.() ?? ctx?.surfaceKey,
      context: ctx,
      toolScope: opts.toolScope(),
    }
  }

  const listQuery = () => {
    const e = embed()
    return { pluginId: e.pluginId, surfaceKey: e.surfaceKey }
  }

  function report(e: unknown) {
    error.value = e instanceof Error ? e.message : String(e)
  }

  async function refreshSessions() {
    try {
      const rows = await api.listSessions(listQuery())
      sessions.value = Array.isArray(rows) ? rows : []
    } catch (e) {
      report(e)
      sessions.value = []
    }
  }

  async function loadCatalogs() {
    try {
      const [a, m] = await Promise.all([api.listAgents(), api.listModels()])
      agents.value = Array.isArray(a) ? a : []
      models.value = Array.isArray(m) ? m : []
      if (!agentId.value) agentId.value = pickDefaultAgentId(agents.value, opts.defaultAgentName?.())
      if (!modelId.value && models.value[0]) modelId.value = models.value[0].id
    } catch (e) {
      report(e)
    }
  }

  function startEvents(id: string, after = 0) {
    stopEvents?.()
    stopEvents = subscribeSessionEvents({
      sessionId: id,
      after,
      onEvent: (ev) => {
        const next = applyEvent(thread, ev)
        Object.assign(thread, next)
        if (next.autoOpenPanel) {
          workspacePanel.value = next.autoOpenPanel
          if (opts.layout() === 'panel') panelLayer.value = 'workspace'
          void loadWorkspace(next.autoOpenPanel)
        }
        if (ev.type === 'session.status' || ev.type.startsWith('run.') || ev.type === 'plan.proposed' || ev.type === 'approval.required') {
          void refreshSessions()
        }
        if (ev.type === 'approval.required' || ev.type === 'approval.resolved') {
          void refreshPolledApprovals()
        }
        if (
          ev.type === 'run.cancelled' ||
          ev.type === 'run.completed' ||
          ev.type === 'run.failed' ||
          ev.type === 'workflow.updated' ||
          ev.type === 'workspace.updated'
        ) {
          const panel = workspacePanel.value
          void loadWorkspace(panel === 'catalog' ? undefined : panel)
        }
        if (ev.type === 'message.completed') {
          const payload = ev.payload as { text?: string; messageId?: string; id?: string } | undefined
          const mid = String(payload?.messageId ?? payload?.id ?? `asst-${ev.seq}`)
          const item = thread.items.find((it) => it.kind === 'assistant' && it.id === mid)
          const text = String(payload?.text || (item && item.kind === 'assistant' ? item.text : '') || '')
          void collectSnippets(id, text)
        }
        const cur = sessions.value.find((s) => s.id === id)
        if (cur) cur.status = thread.status
      },
      onError: (err) => {
        if (!error.value) error.value = err.message
      },
    })
  }

  const toolApprovalIds = new Set<string>()
  const polledApprovals = ref<AskItem[]>([])
  let approvalTimer: ReturnType<typeof setInterval> | undefined

  async function refreshPolledApprovals() {
    const id = activeId.value
    if (!id) {
      polledApprovals.value = []
      return
    }
    try {
      polledApprovals.value = await fetchSessionApprovals(id, async (path) => {
        const res = await fetch(path, { headers: agentAuthHeaders() })
        if (!res.ok) throw new Error(`审批列表拉取失败（${res.status}）`)
        return res.json() as Promise<unknown>
      })
      for (const item of polledApprovals.value) toolApprovalIds.add(item.id)
    } catch {
      /* 轮询失败保留已显示的卡 */
    }
  }

  function tickApprovals() {
    const pending = polledApprovals.value.length +
      thread.items.filter((it) => it.kind === 'approval' && !it.approval.resolved).length
    const busy =
      thread.status === 'running' ||
      thread.status === 'planning' ||
      thread.status === 'awaiting_approval' ||
      thread.status === 'stuck'
    if (!shouldPollApprovals(busy, pending)) return
    void refreshPolledApprovals()
  }

  function startApprovalPoll() {
    if (approvalTimer) return
    approvalTimer = setInterval(tickApprovals, APPROVAL_POLL_MS)
  }

  function stopApprovalPoll() {
    if (!approvalTimer) return
    clearInterval(approvalTimer)
    approvalTimer = undefined
  }

  const composerAskItems = computed(() =>
    mergeAskItems(polledApprovals.value, askItemsFromThreadItems(thread.items)),
  )

  const composerStuck = computed(() => activeStuckFromThread(thread.stuck, thread.items))

  /** 拉本会话 pending 工具审批并直接并进线程（审批内联：打开会话即可批，不必去运行实况页）。 */
  async function pullPendingApprovals(id: string) {
    try {
      const res = await fetch('/api/ai-agent/approvals/pending', { headers: agentAuthHeaders() })
      const body: unknown = res.ok ? await res.json() : []
      const cards = toolApprovalCards(body, id)
      for (const approval of cards) toolApprovalIds.add(approval.id)
      Object.assign(thread, applyPendingApprovalCards(thread, cards))
    } catch (e) {
      // 审批拉取失败不挡会话打开：报错条可见即可，不重试刷屏
      report(e)
    }
  }

  async function openToolApprovals(sessionId: string) {
    const id = sessionId.trim()
    if (!id) return
    activeId.value = id
    title.value = id
    Object.assign(thread, emptyThreadState())
    panelLayer.value = 'chat'
    await pullPendingApprovals(id)
    await refreshPolledApprovals()
  }

  async function openSession(id: string) {
    const sk = resolvedSurfaceKey()
    if (sk) surfaceSessionMemory.set(sk, id)
    loading.value = true
    error.value = ''
    activeId.value = id
    Object.assign(thread, emptyThreadState())
    workspacePanel.value = 'catalog'
    workspaceDetail.value = null
    try {
      const detail = await api.getSession(id)
      title.value = String(detail.title ?? '会话')
      if (detail.mode === 'open' || detail.mode === 'planned') mode.value = detail.mode
      const loadedAgentId = typeof detail.agentId === 'string' ? detail.agentId : ''
      if (loadedAgentId) agentId.value = loadedAgentId
      if (typeof detail.modelId === 'string') modelId.value = detail.modelId
      await ensureLockedAgentOnSession(id, loadedAgentId)
      if (typeof detail.status === 'string') thread.status = detail.status as ThreadState['status']
      if (Array.isArray(detail.messages)) {
        for (const msg of detail.messages as Array<Record<string, unknown>>) {
          const role = String(msg.role ?? msg.kind ?? '')
          const text = String(msg.text ?? msg.content ?? '')
          const mid = String(msg.id ?? `msg-${thread.items.length}`)
          if (role === 'user') thread.items.push({ kind: 'user', id: mid, text: stripContextNote(text) })
          // 助手正文只跟 SSE 事件走。会话快照里的合并全文没有工具插入点，铺上去会再堆成一段。
        }
      }
      if (detail.workspace && typeof detail.workspace === 'object') {
        const items = (detail.workspace as { items?: ThreadState['catalog'] }).items
        if (items) thread.catalog = items
      } else {
        try {
          const ws = await api.getWorkspace(id)
          if (Array.isArray((ws as { items?: unknown }).items)) {
            thread.catalog = (ws as { items: ThreadState['catalog'] }).items
          }
        } catch {
          if (!thread.catalog.length) thread.catalog = defaultCatalog()
        }
      }
      await loadProjectPicker()
      // 审批内联（2026-12-08）：打开会话即拉本会话 pending 工具审批，
      // 卡片直接出现在线程里决定，不再被迫跳运行实况页。
      await pullPendingApprovals(id)
      await refreshPolledApprovals()
      startEvents(id, thread.lastSeq)
    } catch (e) {
      report(e)
    } finally {
      loading.value = false
    }
  }

  async function newSession(options?: { keepInput?: boolean }) {
    error.value = ''
    applyLockedDefaultAgent()
    try {
      const created = await api.createSession({
        mode: mode.value,
        agentId: agentId.value || undefined,
        modelId: modelId.value || undefined,
        embed: embed(),
      })
      sessions.value = [created, ...sessions.value.filter((s) => s.id !== created.id)]
      title.value = created.title || '新会话'
      mode.value = created.mode
      activeId.value = created.id
      const sk = resolvedSurfaceKey()
      if (sk) surfaceSessionMemory.set(sk, created.id)
      Object.assign(thread, emptyThreadState(created.status))
      workspacePanel.value = 'catalog'
      workspaceDetail.value = null
      if (!options?.keepInput) {
        draft.value = ''
        attachments.value = []
      }
      if (opts.layout() === 'panel') panelLayer.value = 'chat'
      startEvents(created.id, 0)
      await loadProjectPicker()
    } catch (e) {
      report(e)
    }
  }

  async function send() {
    const text = draft.value.trim()
    if (!text || thread.status === 'running' || thread.status === 'planning') return
    error.value = ''
    const pins = attachments.value.slice()
    if (!activeId.value) await newSession({ keepInput: true })
    const id = activeId.value
    if (!id) return
    const previousTitle = title.value
    const derivedTitle = resolveSessionTitleFallback(title.value, text)
    if (derivedTitle) {
      title.value = derivedTitle
      sessions.value = sessions.value.map((s) => (s.id === id ? { ...s, title: derivedTitle } : s))
    }
    const userId = `user-${Date.now()}`
    thread.items.push({ kind: 'user', id: userId, text })
    draft.value = ''
    try {
      const res = await api.sendMessage(id, {
        text: withContextNote(text, opts.contextNote?.()),
        attachments: pins,
        embed: embed(),
      })
      thread.runId = res.runId
      // 关键词 mock 可能在 send 返回前就把终态事件推完，不能再把状态改回 running
      if (!isSettledStatus(thread.status)) {
        thread.status = mode.value === 'planned' ? 'planning' : 'running'
      }
    } catch (e) {
      report(e)
      draft.value = text
      if (derivedTitle) {
        title.value = previousTitle
        sessions.value = sessions.value.map((s) => (s.id === id ? { ...s, title: previousTitle } : s))
      }
    }
  }

  async function stop() {
    if (!activeId.value || !thread.runId) return
    try {
      await api.stopRun(activeId.value, thread.runId)
    } catch (e) {
      report(e)
    }
  }

  async function confirm() {
    if (!activeId.value) return
    try {
      await api.confirmPlan(activeId.value)
    } catch (e) {
      report(e)
    }
  }

  async function revise() {
    if (!activeId.value) return
    try {
      await api.revisePlan(activeId.value, { note: reviseNote.value })
      revising.value = false
      reviseNote.value = ''
    } catch (e) {
      report(e)
    }
  }

  async function decideApproval(approvalId: string, approved: boolean) {
    const decision = approved ? 'approve' : 'reject'
    if (toolApprovalIds.has(approvalId)) {
      try {
        await submitApprovalDecision(approvalId, decision, async (path, body) => {
          const res = await fetch(path, {
            method: 'POST',
            headers: { ...agentAuthHeaders(), 'Content-Type': 'application/json' },
            body: JSON.stringify(body),
          })
          if (!res.ok) throw new Error(`决定没有写成（${res.status}）`)
        })
        polledApprovals.value = polledApprovals.value.filter((i) => i.id !== approvalId)
        const item = thread.items.find((it) => it.kind === 'approval' && it.id === approvalId)
        if (item && item.kind === 'approval') item.approval = { ...item.approval, resolved: true, approved }
        if (approved && (thread.status === 'awaiting_approval' || thread.stuck)) {
          Object.assign(thread, resolveActiveStuckState(thread, 'continued'))
          if (thread.status === 'awaiting_approval' || thread.status === 'stuck') thread.status = 'running'
        }
      } catch (e) {
        report(e)
      }
      void refreshPolledApprovals()
      void loadWorkspace('records')
      return
    }
    if (!activeId.value) return
    try {
      await api.decideApproval(activeId.value, approvalId, approved)
      polledApprovals.value = polledApprovals.value.filter((i) => i.id !== approvalId)
      if (approved && (thread.status === 'awaiting_approval' || thread.stuck)) {
        Object.assign(thread, resolveActiveStuckState(thread, 'continued'))
        if (thread.status === 'awaiting_approval' || thread.status === 'stuck') thread.status = 'running'
      }
    } catch (e) {
      report(e)
    }
    void refreshPolledApprovals()
    void loadWorkspace('records')
  }

  async function onComposerAskResolve(e: { id: string; decision: string }) {
    if (!e?.id) return
    await decideApproval(e.id, e.decision === 'approve')
  }

  async function actStuck(action: 'continue' | 'skip' | 'override' | 'retry' | 'cancel') {
    if (!activeId.value || !thread.runId) return
    try {
      await api.intervene(activeId.value, thread.runId, {
        action,
        input: action === 'continue' ? stuckInput.value : undefined,
        stepId: thread.stuck?.stepId,
      })
      stuckInput.value = ''
      const outcome =
        action === 'cancel'
          ? 'cancelled'
          : action === 'skip'
            ? 'skipped'
            : action === 'continue' || action === 'override' || action === 'retry'
              ? 'continued'
              : null
      if (outcome) {
        Object.assign(thread, resolveActiveStuckState(thread, outcome))
        if (action === 'cancel') thread.status = 'cancelled'
        else if (thread.status === 'stuck' || thread.status === 'awaiting_approval') {
          thread.status = 'running'
        }
        void refreshSessions()
        void refreshPolledApprovals()
        void loadWorkspace('records')
      }
    } catch (e) {
      report(e)
    }
  }


  const savedSnippetKeys = new Set<string>()

  async function collectSnippets(sessionId: string, text: string) {
    const fences = extractCodeFences(text)
    if (!fences.length) return
    for (const fence of fences) {
      const key = `${fence.language}\n${fence.content}`
      if (savedSnippetKeys.has(key)) continue
      savedSnippetKeys.add(key)
      const title = fence.language || '片段'
      try {
        await api.addSnippet(sessionId, { title, content: fence.content })
      } catch (e) {
        savedSnippetKeys.delete(key)
        report(e)
      }
    }
    if (workspacePanel.value === 'snippets' || workspacePanel.value === 'catalog') {
      void loadWorkspace(workspacePanel.value === 'catalog' ? undefined : 'snippets')
    }
  }

  function textOf(v: unknown): string {

    return typeof v === 'string' ? v.trim() : ''
  }

  function memoryItemsContent(data: Record<string, unknown> | null): string {
    const items = Array.isArray(data?.items) ? (data!.items as Array<Record<string, unknown>>) : []
    return items
      .map((it) => textOf(it.content) || textOf(it.title) || textOf(it.summary))
      .filter(Boolean)
      .join('\n')
  }

  function normalizePanel(panel: Exclude<AgentWorkspacePanelId, 'catalog'>, data: Record<string, unknown>) {
    const out: Record<string, unknown> = { ...data }
    if (panel === 'records') {
      const run = (data.run ?? null) as Record<string, unknown> | null
      if (run) {
        if (out.round == null) out.round = run.turn ?? run.Turn
        if (out.turnMax == null) out.turnMax = run.turnMax ?? run.TurnMax
        if (out.runStatus == null) out.runStatus = run.status ?? run.Status
        if (out.stuckReason == null) out.stuckReason = run.stuckReason ?? run.StuckReason
        if (out.failureReason == null) out.failureReason = run.failureReason ?? run.FailureReason
        const plan = (run.plan ?? run.Plan ?? null) as Record<string, unknown> | null
        const steps = run.steps ?? plan?.steps
        if (!out.steps && steps) out.steps = steps
      }
    }
    if (panel === 'project') {
      const ctx = (data.context ?? {}) as Record<string, unknown>
      if (!out.name) out.name = ctx.title ?? ctx.projectId ?? ctx.Title ?? ctx.ProjectId
      if (!out.cwd) out.cwd = ctx.cwd ?? ctx.Cwd
      if (!out.summary) {
        const bits = [ctx.objectType ?? ctx.ObjectType, ctx.objectId ?? ctx.ObjectId].map((x) => textOf(x)).filter(Boolean)
        out.summary = bits.join(' ')
      }
      if (!Array.isArray(out.projects)) out.projects = []
      out.projectsLoadFailed = false
    }
    if (panel === 'skills') {
      if (!out.enabled && Array.isArray(data.attachments)) out.enabled = data.attachments
      if (!out.disabled) out.disabled = []
    }
    if (panel === 'workflow') {
      if (!out.id && data.workflowId) out.id = data.workflowId
      if (out.workflowStatus == null) {
        const raw = data.workflowStatus ?? data.WorkflowStatus ?? data.status
        if (raw != null && raw !== '') out.workflowStatus = raw
      }
    }
    return out
  }

  /** 项目清单：有会话走 project 面板，无会话走宿主共享清单（GET /api/projects）。 */
  async function loadProjectPicker() {
    if (!activeId.value) {
      try {
        const raw = await api.listHostProjects()
        projectPickerDetail.value = noSessionProjectDetail(parseHostProjectsResponse(raw), false)
      } catch (e) {
        projectPickerDetail.value = noSessionProjectDetail([], true)
        report(e)
      }
      return
    }
    try {
      const data = await api.getWorkspace(activeId.value, 'project')
      projectPickerDetail.value = normalizePanel('project', (data ?? {}) as Record<string, unknown>)
    } catch (e) {
      projectPickerDetail.value = { panel: 'project', projects: [], projectsLoadFailed: true }
      report(e)
    }
  }

  async function refreshCatalog() {
    if (!activeId.value) return
    try {
      const data = await api.getWorkspace(activeId.value)
      if (Array.isArray((data as { items?: unknown }).items)) {
        thread.catalog = (data as { items: ThreadState['catalog'] }).items
      }
    } catch (e) {
      report(e)
    }
  }

  async function loadWorkspace(panel?: Exclude<AgentWorkspacePanelId, 'catalog'>) {
    // 目录页和项目页都要有清单。无会话时不能直接返回空，否则面板上没有可点的项目。
    if (!panel || panel === 'project') await loadProjectPicker()
    if (!activeId.value) {
      workspaceDetail.value = panel === 'project' ? projectPickerDetail.value : null
      return
    }
    if (panel === 'project') {
      workspaceDetail.value = projectPickerDetail.value
      return
    }
    try {
      const data = await api.getWorkspace(activeId.value, panel)
      if (!panel && Array.isArray((data as { items?: unknown }).items)) {
        thread.catalog = (data as { items: ThreadState['catalog'] }).items
      }
      if (panel) {
        const rec = (data ?? {}) as Record<string, unknown>
        workspaceDetail.value = normalizePanel(panel, rec)
        if (panel === 'memory' && !memoryDraft.value) memoryDraft.value = memoryItemsContent(workspaceDetail.value)
      }
    } catch (e) {
      if (panel) report(e)
    }
  }

  async function openPanel(id: AgentWorkspacePanelId) {
    workspacePanel.value = id
    if (opts.layout() === 'panel') panelLayer.value = 'workspace'
    if (id === 'catalog') {
      workspaceDetail.value = null
      await loadWorkspace()
      return
    }
    await loadWorkspace(id)
  }

  /** 在当前面板上选择项目：写入会话绑定，刷新清单与目录状态，不跳进项目子页。 */
  async function selectProject(root: string) {
    if (!root) return
    const keepProjectPanel = workspacePanel.value === 'project'
    const keepWorkspaceLayer = panelLayer.value === 'workspace'
    // 新会话未创建时先建会话再绑定（与 send() 先建会话同一先例）；建会话失败则绑定无从写入。
    if (!activeId.value) {
      await newSession({ keepInput: true })
      if (!activeId.value) return
      // newSession 会把面板切回目录、窄栏切回对话。人是在当前面板上点的项目，留在原地。
      if (keepProjectPanel) {
        workspacePanel.value = 'project'
        if (opts.layout() === 'panel') panelLayer.value = 'workspace'
      } else if (opts.layout() === 'panel' && keepWorkspaceLayer) {
        panelLayer.value = 'workspace'
      }
    }
    try {
      const res = await api.setSessionProject(activeId.value, root)
      if (res && (res as Record<string, unknown>).error) {
        report((res as Record<string, unknown>).error)
        return
      }
      await loadProjectPicker()
      if (workspacePanel.value === 'project') workspaceDetail.value = projectPickerDetail.value
      await refreshCatalog()
    } catch (e) {
      report(e)
    }
  }

  async function writeMemory() {
    if (!activeId.value) return
    const content = (memoryDraft.value || memoryItemsContent(workspaceDetail.value)).trim()
    if (!content) return
    try {
      await api.writeMemory(activeId.value, { content })
      memoryDraft.value = ''
      await loadWorkspace('memory')
    } catch (e) {
      report(e)
    }
  }

  async function commitDesign() {
    if (!activeId.value) return
    const content = String(workspaceDetail.value?.preview ?? workspaceDetail.value?.content ?? '').trim()
    if (!content) return
    try {
      await api.commitDesign(activeId.value, { content })
      await loadWorkspace('design')
    } catch (e) {
      report(e)
    }
  }

  async function dispatchTodo(todoId: string) {
    if (!activeId.value) return
    try {
      await api.dispatchTodo(activeId.value, todoId)
      await loadWorkspace('todo')
    } catch (e) {
      report(e)
    }
  }

  function resolveWorkflowId(detail: Record<string, unknown> | null): string {
    if (!detail) return 'current'
    const direct = textOf(detail.id) || textOf(detail.workflowId) || textOf(detail.WorkflowId)
    if (direct) return direct
    const nested = detail.workflow
    if (nested && typeof nested === 'object') {
      const rec = nested as Record<string, unknown>
      const fromNested = textOf(rec.id) || textOf(rec.workflowId)
      if (fromNested) return fromNested
    }
    const steps = Array.isArray(detail.steps) ? (detail.steps as Array<Record<string, unknown>>) : []
    for (const st of steps) {
      const id = textOf(st.workflowId) || textOf(st.id)
      if (id) return id
    }
    return 'current'
  }

  async function pauseWorkflow() {
    if (!activeId.value) {
      await loadWorkspace('workflow')
      return
    }
    const wf = resolveWorkflowId(workspaceDetail.value)
    try {
      await api.pauseWorkflow(activeId.value, wf)
    } catch (e) {
      report(e)
    }
    await loadWorkspace('workflow')
  }

  async function cancelWorkflow() {
    if (!activeId.value) {
      await loadWorkspace('workflow')
      return
    }
    const wf = resolveWorkflowId(workspaceDetail.value)
    try {
      await api.cancelWorkflow(activeId.value, wf)
    } catch (e) {
      report(e)
    }
    await loadWorkspace('workflow')
  }

  async function changeMode(next: AgentMode) {
    if (next === mode.value) return
    if (thread.status === 'running') return
    mode.value = next
    if (activeId.value) {
      try {
        await api.patchSession(activeId.value, { mode: next })
      } catch (e) {
        report(e)
      }
    }
  }

  const kind = computed(() =>
    primaryKind({
      status: thread.status,
      hasPlan: !!thread.plan,
      approvalPending: !!thread.approval && !thread.approval.resolved,
    })
  )

  const running = computed(() => thread.status === 'running' || thread.status === 'planning')
  const empty = computed(() => thread.items.length === 0)

  async function adoptSurface() {
    const seq = ++adoptSeq
    const sk = resolvedSurfaceKey()
    if (!sk) {
      clearSurfaceView()
      sessions.value = []
      return
    }
    await refreshSessions()
    if (seq !== adoptSeq) return
    const remembered = surfaceSessionMemory.get(sk)
    const nextId = pickSurfaceSessionId(sessions.value, remembered)
    stopEvents?.()
    stopEvents = null
    if (!nextId) {
      clearSurfaceView()
      return
    }
    if (nextId === activeId.value && thread.items.length > 0) {
      startEvents(nextId, thread.lastSeq)
      return
    }
    await openSession(nextId)
    if (seq !== adoptSeq) return
  }

  watch(
    () => [opts.context()?.pluginId, opts.surfaceKey?.(), opts.context()?.surfaceKey],
    () => {
      void adoptSurface()
    }
  )

  onMounted(() => startApprovalPoll())
  onUnmounted(() => {
    stopEvents?.()
    stopApprovalPoll()
  })

  return {
    sessions,
    activeId,
    thread,
    title,
    mode,
    agentId,
    modelId,
    draft,
    attachments,
    attachOpen,
    agents,
    models,
    error,
    workspacePanel,
    workspaceDetail,
    projectPickerDetail,
    memoryDraft,
    panelLayer,
    loading,
    revising,
    reviseNote,
    stuckInput,
    composerAskItems,
    composerStuck,
    kind,
    running,
    empty,
    refreshSessions,
    adoptSurface,
    loadCatalogs,
    openSession,
    openToolApprovals,
    newSession,
    send,
    stop,
    confirm,
    revise,
    decide: decideApproval,
    onComposerAskResolve,
    actStuck,
    openPanel,
    loadWorkspace,
    loadProjectPicker,
    selectProject,
    writeMemory,
    commitDesign,
    dispatchTodo,
    pauseWorkflow,
    cancelWorkflow,
    changeMode,
  }
}
