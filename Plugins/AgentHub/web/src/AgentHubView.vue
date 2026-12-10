<script setup lang="ts">
/**
 * Agent 中枢主界面（AgentHubView）。
 *
 * 职责：把后端「Agent 注册表 + 委派总线」可视化——
 *  1) 本机 Agent：安装态、登记授信、模型弹窗（同一页）；
 *  2) 委派面板：选 agent、填提示词/可选项目/权限模式，发起一次委派；
 *  4) 任务台：任务列表 + 实时事件流（SSE）+ 取消；
 *  5) 审批台：人在回路——外部 agent 申请权限时在此放行/拒绝（仅本次）。
 *
 * 约束：插件为独立预编译产物；Element Plus 经 import map 共享宿主同一份实例；
 * 交互控件用 el-button / ElSelect 等类型语义，不叠手写按钮皮肤；样式走 var(--el-*)。
 *
 * 拆文件理由：单文件超过 ~700 行后模板与逻辑相互干扰，且 SSE 订阅的生命周期
 * 需要独立管理（组件卸载必须停流，否则泄漏连接）。
 */

import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { ElButton, ElCheckbox, ElDialog, ElInput, ElOption, ElSelect } from 'element-plus'
import {
  PROBE_ALL_CONCURRENCY,
  formatProbeAllMessage,
  mapPool,
} from './probeAllRuntimes'
import { taskIdFromSearch } from './deepLink'
import {
  advanceTaskStatus,
  parseInstallOutcome,
  parseInstallPreview,
  parseModelMenu,
  modelFailure,
  installBadge as runtimeInstallBadge,
  isFinalTaskStatus,
  isInstalledRuntime,
  readablePayload,
  readableTaskReply,
  resumeAfterSeq,
  resumeAfterSequence,
  taskTitle,
  type InstallOutcome,
  type InstallPreview,
  type ModelMenu,
} from './runtimePresent'
import {
  listAgents,
  createAgent,
  updateAgent,
  deleteAgent,
  setTrust,
  listTasks,
  taskStats,
  cancelTask,
  createTask,
  listTaskEvents,
  listPendingPermissions,
  resolvePermission,
  streamTaskEvents,
  listRuntimes,
  listSessions,
  probeRuntime,
  listRuntimeModels,
  getRuntimeInstallPlan,
  installRuntime,
  sendSessionInput,
  abortSession,
  closeSession,
  listSessionRecords,
  streamSessionRecords,
  type AgentDto,
  type AgentSaveRequest,
  type PendingPermissionDto,
  type RuntimeDescriptorDto,
  type RuntimeProbeDto,
  type SessionDto,
  type SessionRecordDto,
  type TaskDto,
  type TaskEventDto,
  fetchPluginVersion,
  listSharedProjects,
  type SharedProjectDto,
} from './http'
import AgentHubAgentCard from './AgentHubAgentCard.vue'
import AgentHubAgentForm from './AgentHubAgentForm.vue'
import AgentHubConversation from './AgentHubConversation.vue'
import AgentHubEventStream from './AgentHubEventStream.vue'
import RuntimeBrandIcon from './RuntimeBrandIcon.vue'
import { flattenMarkdown, previewText } from './friendlyStream'
import { confirmAction } from './confirm'

/** 当前页签。会话不再单独成页，随任务详情展示。 */
type TabKey = 'delegate' | 'tasks' | 'runtimes'
const tab = ref<TabKey>('runtimes')
const pluginVersion = ref('')

/** 全局提示条。 */
const message = ref('')
const messageType = ref<'ok' | 'err'>('ok')

// ────────────────────────────── Agent 目录 ──────────────────────────────

const agents = ref<AgentDto[]>([])
const loadingAgents = ref(false)

/** 新增/编辑表单：editingId 为 null 表示「新增」。 */
const showForm = ref(false)
const editingId = ref<number | null>(null)
const createPreset = ref<{ name: string; vendor: string } | null>(null)

/** 授信对话框。 */
const trustTarget = ref<AgentDto | null>(null)
const trustScopes = ref<string[]>([])
const trustDraft = ref('')

/** 可选授信范围（与后端 PermissionBroker 的 Kind 取值对齐）。 */
const SCOPE_OPTIONS = [
  { value: 'read_file', label: '读文件' },
  { value: 'write_file', label: '写文件' },
  { value: 'exec_command', label: '执行命令' },
  { value: 'network', label: '网络访问' },
] as const

/** Hide test-only scripted AccessPoints from product Agent directory. */
function isProductAgent(a: AgentDto): boolean {
  const aps = a.accessPoints ?? []
  if (!aps.length) return true
  return !aps.some((p) => (p.runtimeId || '').toLowerCase() === 'scripted')
}

function oarAccessPoint(runtimeId: string) {
  return {
    transport: 'Oar',
    runtimeId,
    mode: 'Session',
    isDefault: true,
    cancelSupported: true,
  }
}

async function loadAgents() {
  loadingAgents.value = true
  try {
    const raw = (await listAgents()) ?? []
    agents.value = raw.filter(isProductAgent)
  } catch (e) {
    setMsg(`加载 agent 列表失败：${(e as Error).message}`, 'err')
  } finally {
    loadingAgents.value = false
  }
}

function openCreateFrom(r: RuntimeDescriptorDto) {
  editingId.value = null
  createPreset.value = {
    name: r.name || r.runtimeId || '',
    vendor: r.runtimeId || r.vendor || '',
  }
  showForm.value = true
}

function openEdit(a: AgentDto) {
  editingId.value = a.id ?? null
  showForm.value = true
}

/** 表单提交（新增或更新）。 */
async function submitForm(body: AgentSaveRequest, id: number | null) {
  try {
    if (id == null) {
      await createAgent(body)
      setMsg('已登记新 agent')
    } else {
      await updateAgent(id, body)
      setMsg('已保存')
    }
    showForm.value = false
    await loadAgents()
  } catch (e) {
    setMsg(`保存失败：${(e as Error).message}`, 'err')
  }
}

async function removeAgent(a: AgentDto) {
  if (a.id == null) return
  const ok = await confirmAction({
    title: '删除 Agent',
    message: `确定删除「${a.name}」？登记与授信信息将一并移除，且不可恢复。`,
    confirmText: '删除',
    danger: true,
  })
  if (!ok) return
  try {
    await deleteAgent(a.id)
    await loadAgents()
    setMsg(`已删除「${a.name}」`)
  } catch (e) {
    setMsg(`删除失败：${(e as Error).message}`, 'err')
  }
}

/** 打开授信对话框，回填已授信范围。 */
function openTrust(a: AgentDto) {
  trustTarget.value = a
  trustScopes.value = [...(a.trustedScopes ?? [])]
  trustDraft.value = ''
}

function setScope(scope: string, on: boolean) {
  const idx = trustScopes.value.indexOf(scope)
  if (on && idx < 0) trustScopes.value.push(scope)
  else if (!on && idx >= 0) trustScopes.value.splice(idx, 1)
}

function addCustomScope() {
  const v = trustDraft.value.trim()
  if (v && !trustScopes.value.includes(v)) trustScopes.value.push(v)
  trustDraft.value = ''
}

async function submitTrust() {
  const a = trustTarget.value
  if (a?.id == null) return
  if (trustScopes.value.length === 0) {
    setMsg('授信必须给出范围——空范围等于放开一切，后端会拒绝', 'err')
    return
  }
  try {
    await setTrust(a.id, true, trustScopes.value)
    trustTarget.value = null
    await loadAgents()
    setMsg(`已授信「${a.name}」（范围：${trustScopes.value.join('、')}）`)
  } catch (e) {
    setMsg(`授信失败：${(e as Error).message}`, 'err')
  }
}

async function revokeTrust(a: AgentDto) {
  if (a.id == null) return
  const ok = await confirmAction({
    title: '取消授信',
    message: `取消「${a.name}」的授信后，权限申请将重新走人工审批。确定继续？`,
    confirmText: '取消授信',
    danger: true,
  })
  if (!ok) return
  try {
    await setTrust(a.id, false, [])
    await loadAgents()
    setMsg(`已取消「${a.name}」的授信`)
  } catch (e) {
    setMsg(`取消授信失败：${(e as Error).message}`, 'err')
  }
}

// ────────────────────────────── 委派 ──────────────────────────────

/** 委派表单。目标是已安装的运行时，不是一份可能没有交互口的登记。 */
const delegate = reactive({
  runtimeId: '',
  prompt: '',
  cwd: '',
  permissionMode: 'read-only',
  /** P3：续接 SessionKey（可选） */
  sessionKey: '',
})

/** 宿主共享项目清单（sems / AIAgent / agent-hub 同源）：委派表单项目下拉。 */
const sharedProjects = ref<SharedProjectDto[]>([])
const sharedProjectsLoadFailed = ref(false)

async function loadSharedProjects() {
  const { projects, loadFailed } = await listSharedProjects()
  sharedProjects.value = projects
  sharedProjectsLoadFailed.value = loadFailed
}

const sharedProjectOptions = computed(() =>
  sharedProjects.value.filter((p) => (p.root ?? '').trim() !== ''),
)

const sharedProjectsNoDataText = computed(() =>
  sharedProjectsLoadFailed.value
    ? '项目清单加载失败，请重试'
    : '暂无项目，请先在项目档案登记目录',
)

const delegateProjectPlaceholder = computed(() => {
  const defaultCwd = selectedRuntime.value && agentOf(selectedRuntime.value)?.defaultCwd
  return defaultCwd ? `不选项目（默认：${defaultCwd}）` : '不选项目（使用 Agent 默认目录）'
})

/** Runtime / Session 面（P3 + remaining-close）。 */
const runtimes = ref<RuntimeDescriptorDto[]>([])
const sessions = ref<SessionDto[]>([])
const loadingRuntimes = ref(false)
const loadingSessions = ref(false)
let surfaceRequestSeq = 0
let runtimeRequestSeq = 0
let sessionRecordRequestSeq = 0
const activeSessionKey = ref<string | null>(null)
const sessionRecords = ref<SessionRecordDto[]>([])
const loadingSessionRecords = ref(false)
const sessionInputText = ref('')
const sessionBusy = ref(false)
let sessionActionSeq = 0
const runtimeProbeMap = reactive<Record<string, RuntimeProbeDto | undefined>>({})
const runtimeBusyId = ref<string | null>(null)
const modelMenus = reactive<Record<string, ModelMenu & { loading?: boolean }>>({})
const modelChoice = reactive<Record<string, string>>({})
const modelDialog = ref<{ runtimeId: string; name: string } | null>(null)
const modelLoadingId = ref<string | null>(null)
const modelRequestSeq = new Map<string, number>()

/** 一键探测全部 Runtime（前端并发调用既有 per-id probe；≠ 面板「刷新」）。 */
type ProbeCardStatus = 'idle' | 'running' | 'ok' | 'err'
const probingAll = ref(false)
const probeAllProgress = ref({ done: 0, total: 0, ok: 0, err: 0 })
const runtimeProbeStatus = reactive<Record<string, ProbeCardStatus>>({})
const runtimeProbeErrors = reactive<Record<string, string>>({})

/** 安装对话框：计划 → 执行 → 结果，三步都用人话。 */
type InstallDialog = {
  runtimeId: string
  name: string
  preview: InstallPreview
  phase: 'preview' | 'running' | 'done'
  outcome: InstallOutcome | null
}
const installDialog = ref<InstallDialog | null>(null)

/** Product surface never lists scripted (Worker smoke-only). */
function isProductRuntime(r: RuntimeDescriptorDto): boolean {
  const id = (r.runtimeId || '').toLowerCase()
  return id !== 'scripted'
}

/** Honest install badge from OAR snapshot fields (never fake green). */
function installBadge(r: RuntimeDescriptorDto): { label: string; cls: string } {
  return runtimeInstallBadge(r)
}

/** 内置捆绑不提供安装；已安装的走模型下拉。 */
function showInstall(r: RuntimeDescriptorDto): boolean {
  const label = installBadge(r).label
  return label === '未安装' || label === '待确认'
}

/** 本机 Agent 只展示 OAR 运行时。对不上的登记列在同一页下方。 */
const productRuntimes = computed(() =>
  runtimes.value.filter(
    (r) => isProductRuntime(r) && (r.transport || '').toLowerCase() === 'oar',
  ),
)
const installedRuntimes = computed(() => productRuntimes.value.filter(isInstalledRuntime))
const missingRuntimes = computed(() => productRuntimes.value.filter((r) => !isInstalledRuntime(r)))

function agentOf(r: RuntimeDescriptorDto): AgentDto | undefined {
  const id = (r.runtimeId || '').toLowerCase()
  const vendor = (r.vendor || '').toLowerCase()
  return agents.value.find((a) => {
    const points = a.accessPoints ?? []
    if (id && points.some((p) => (p.runtimeId || '').toLowerCase() === id)) return true
    const av = (a.vendor || '').toLowerCase()
    return (id && av === id) || (vendor && av === vendor)
  })
}

const extraAgents = computed(() => {
  if (loadingAgents || loadingRuntimes || loadingSessions) return []
  const taken = new Set<number>()
  for (const r of productRuntimes.value) {
    const a = agentOf(r)
    if (a?.id != null) taken.add(a.id)
  }
  return agents.value.filter((a) => a.id == null || !taken.has(a.id))
})

/** 停止会话 Record SSE。 */
let stopSessionStream: (() => void) | null = null

function runtimeName(runtimeId?: string | null): string {
  if (!runtimeId) return '未知 Agent'
  return runtimes.value.find((r) => r.runtimeId === runtimeId)?.name || runtimeId
}

function sessionTitle(session: SessionDto): string {
  const agent = agents.value.find((a) => a.id === session.agentId)
  return agent?.displayName || agent?.name || runtimeName(session.runtimeId)
}

/** 列表里的任务标题与摘要都去掉 Markdown 标记，避免露出 ** 与反引号。 */
function taskHeadline(prompt?: string): string {
  return taskTitle(flattenMarkdown(prompt ?? ''))
}

function taskPreview(...texts: Array<string | null | undefined>): string {
  const text = texts.find((item) => item && item.trim()) ?? ''
  return previewText(text)
}

function sessionStatusLabel(status?: string): string {
  return ({
    Running: '运行中',
    Idle: '空闲',
    Open: '可继续',
    Closed: '已关闭',
    Interrupted: '已中断',
    Failed: '失败',
    Unknown: '状态未知',
  } as Record<string, string>)[status || ''] || status || '状态未知'
}

function capsForRuntime(runtimeId?: string | null): string[] {
  if (!runtimeId) return []
  const hit = runtimes.value.find((r) => r.runtimeId === runtimeId)
  return hit?.capabilities ?? []
}

/**
 * Steer（会话输入）：若 Runtime summary 已声明 capabilities，则须含 session 或 prompt；
 * 未声明（旧 Cli / 无 RuntimeId）则放行并允许尝试。
 */
function canSteer(runtimeId?: string | null): { ok: boolean; reason: string } {
  if (!runtimeId) return { ok: true, reason: '' }
  const caps = capsForRuntime(runtimeId)
  if (!caps.length) return { ok: true, reason: '' }
  if (caps.includes('session') || caps.includes('prompt')) return { ok: true, reason: '' }
  return { ok: false, reason: `能力 [${caps.join(', ')}] 不支持 Steer/续接` }
}

function canAbort(runtimeId?: string | null): { ok: boolean; reason: string } {
  if (!runtimeId) return { ok: true, reason: '' }
  const caps = capsForRuntime(runtimeId)
  if (!caps.length) return { ok: true, reason: '' }
  if (caps.includes('abort')) return { ok: true, reason: '' }
  return { ok: false, reason: `能力 [${caps.join(', ')}] 不含 abort` }
}

const activeSession = computed(() =>
  sessions.value.find((s) => s.sessionKey === activeSessionKey.value) ?? null,
)
function sessionClosed(s?: SessionDto | null): boolean {
  return s?.status === 'Closed' || s?.status === 'Interrupted'
}
const activeSteer = computed(() => sessionClosed(activeSession.value)
  ? { ok: false, reason: `会话已${activeSession.value?.status === 'Closed' ? '关闭' : '中断'}，不能发送` }
  : canSteer(activeSession.value?.runtimeId))
const activeAbort = computed(() => sessionClosed(activeSession.value)
  ? { ok: false, reason: `会话已${activeSession.value?.status === 'Closed' ? '关闭' : '中断'}，不能 Abort` }
  : canAbort(activeSession.value?.runtimeId))

/** 当前任务关联的会话：会话归入任务详情，不再单独成页。 */
const activeTaskSession = computed<SessionDto | null>(() => {
  const key = activeTask.value?.sessionKey || activeTask.value?.sessionRef
  return key ? sessions.value.find((s) => s.sessionKey === key) ?? null : null
})

/* ---- 任务会话输入（Steer）：与会话视图同源端点，任务详情内直达，免切会话页签 ---- */
const taskInputText = ref('')
const taskInputBusy = ref(false)
/** 可用性：任务须有关联会话；会话关闭/中断不能发；传输能力不支持 Steer 时给出原因。 */
const taskSteer = computed(() => {
  const s = activeTaskSession.value
  if (!s) return { ok: false, reason: '任务尚未关联会话（执行开始后才有会话标识）' }
  if (sessionClosed(s)) return { ok: false, reason: `会话已${s.status === 'Closed' ? '关闭' : '中断'}，不能发送` }
  return canSteer(s.runtimeId)
})
/** 任务会话输入投递：走 sessions/{key}/input，拒绝原因原样透出（终态会话由后端把关）。 */
async function runTaskInput() {
  const s = activeTaskSession.value
  const key = s?.sessionKey
  if (!key) return
  const steer = taskSteer.value
  if (!steer.ok) {
    setMsg(steer.reason || '不支持发送', 'err')
    return
  }
  const text = taskInputText.value.trim()
  if (!text) {
    setMsg('请输入要发送的内容', 'err')
    return
  }
  taskInputBusy.value = true
  try {
    const r = await sendSessionInput(key, text)
    setMsg(r?.accepted ? `已发送（${r.code ?? 'ok'}）` : `发送被拒：${r?.reason ?? r?.code ?? 'rejected'}`, r?.accepted ? 'ok' : 'err')
    if (r?.accepted) taskInputText.value = ''
  } catch (e) {
    setMsg(`发送失败：${(e as Error).message}`, 'err')
  } finally {
    taskInputBusy.value = false
  }
}

/** 没有关联任务的会话：留在任务台作为一组入口，避免丢数据。 */
const orphanSessions = computed(() =>
  sessions.value.filter((s) => !!s.sessionKey && !s.lastTaskId),
)

const submitting = ref(false)

/** 当前选中的已安装运行时。 */
const selectedRuntime = computed(() =>
  installedRuntimes.value.find((r) => r.runtimeId === delegate.runtimeId),
)

/**
 * 委派前保证这条运行时有默认 OAR 交互口。
 * 没登记就建；登记了但口是空的或仍是旧 CLI profile，就把 OAR 口设为默认。
 */
async function ensureDelegatable(runtime: RuntimeDescriptorDto): Promise<number> {
  const runtimeId = runtime.runtimeId || ''
  if (!runtimeId) throw new Error('运行时没有标识')
  let agent = agentOf(runtime)
  if (agent?.id == null) {
    const created = await createAgent({
      name: runtime.name || runtimeId,
      vendor: runtimeId,
      enabled: true,
      accessPoints: [oarAccessPoint(runtimeId)],
    })
    if (created?.id == null) throw new Error('没能建立交互口')
    await loadAgents()
    return created.id
  }
  const points = agent.accessPoints ?? []
  const ready = points.some(
    (p) =>
      (p.transport || '').toLowerCase() === 'oar'
      && (p.runtimeId || '').toLowerCase() === runtimeId.toLowerCase()
      && p.isDefault,
  )
  if (!ready) {
    const kept = points
      .filter((p) => (p.runtimeId || '').toLowerCase() !== runtimeId.toLowerCase())
      .map((p) => ({ ...p, isDefault: false }))
    await updateAgent(agent.id, { accessPoints: [oarAccessPoint(runtimeId), ...kept] })
    await loadAgents()
  }
  return agent.id
}

async function submitDelegate() {
  if (!delegate.prompt.trim()) {
    setMsg('请填写委派给外部 agent 的提示词', 'err')
    return
  }
  const runtime = selectedRuntime.value
  if (!runtime) {
    setMsg('请选择已安装的 Agent', 'err')
    return
  }
  submitting.value = true
  try {
    const agentId = await ensureDelegatable(runtime)
    const sessionKey = delegate.sessionKey.trim() || undefined
    const task = await createTask({
      agentId,
      prompt: delegate.prompt.trim(),
      cwd: delegate.cwd.trim() || undefined,
      permissionMode: delegate.permissionMode,
      model: sessionKey ? undefined : modelChoice[runtime.runtimeId || ''],
      sessionKey,
      sessionRef: sessionKey,
      createdBy: 'ui',
      wait: false,
    })
    const sk = task?.sessionKey ?? task?.sessionRef
    setMsg(
      sk
        ? `任务 ${task?.taskKey ?? ''} 已入队（SessionKey ${sk}）`
        : `任务 ${task?.taskKey ?? ''} 已入队`,
    )
    delegate.prompt = ''
    // 切到任务台并自动选中新任务
    tab.value = 'tasks'
    await loadTasks()
    if (task?.id != null) selectTask(task.id)
  } catch (e) {
    setMsg(`发起失败：${(e as Error).message}`, 'err')
  } finally {
    submitting.value = false
  }
}

// ────────────────────────────── 任务台 ──────────────────────────────

const tasks = ref<TaskDto[]>([])
const loadingTasks = ref(false)
const stats = ref<Record<string, number>>({})
const statusFilter = ref('')
const activeTaskId = ref<number | null>(null)
const events = ref<TaskEventDto[]>([])
const loadingEvents = ref(false)
const activeTask = ref<TaskDto | null>(null)
const pendingPermissions = ref<PendingPermissionDto[]>([])
const activeTaskReply = computed(() => readableTaskReply(activeTask.value?.resultText, events.value))

/** 停止函数：切换任务/卸载时调用，防 SSE 连接泄漏。 */
let stopStream: (() => void) | null = null
let taskRequestSeq = 0
let pendingRequestSeq = 0
let taskListRequestSeq = 0
/** 有未终态任务时按间隔静默刷新列表，否则卡片状态会停在首轮快照上。 */
let taskPollTimer: number | null = null
const TASK_POLL_INTERVAL = 4000

const STATUS_FILTERS = [
  { value: '', label: '全部' },
  { value: 'Queued', label: '排队中' },
  { value: 'Running', label: '执行中' },
  { value: 'AwaitingPermission', label: '待审批' },
  { value: 'Succeeded', label: '成功' },
  { value: 'Failed', label: '失败' },
] as const

function stopTaskPoll() {
  if (taskPollTimer != null) {
    window.clearTimeout(taskPollTimer)
    taskPollTimer = null
  }
}

function hasUnfinishedTask(): boolean {
  return tasks.value.some((t) => !isFinalTaskStatus(t.status))
}

/** 列表里还有排队/执行中的任务时才继续静默轮询，全部终态即停。 */
function syncTaskPoll() {
  if (!hasUnfinishedTask()) {
    stopTaskPoll()
    return
  }
  if (taskPollTimer != null) return
  taskPollTimer = window.setTimeout(async () => {
    taskPollTimer = null
    await refreshTasksQuietly()
    syncTaskPoll()
  }, TASK_POLL_INTERVAL)
}

/** 与 refreshTask 同源但不亮加载态：用于后台轮询，避免列表每 4 秒闪一次。 */
async function refreshTasksQuietly() {
  const requestId = ++taskListRequestSeq
  try {
    const fresh = (await listTasks(statusFilter.value || undefined)) ?? []
    if (requestId !== taskListRequestSeq) return
    tasks.value = fresh
    if (activeTaskId.value != null) {
      const hit = fresh.find((t) => t.id === activeTaskId.value)
      if (hit) activeTask.value = hit
    }
    stats.value = (await taskStats()) ?? {}
  } catch {
    /* 轮询失败不打断界面，下个周期再试 */
  }
}

async function loadTasks() {
  const requestId = ++taskListRequestSeq
  loadingTasks.value = true
  try {
    const fresh = (await listTasks(statusFilter.value || undefined)) ?? []
    if (requestId !== taskListRequestSeq) return
    tasks.value = fresh
    stats.value = (await taskStats()) ?? {}
    syncTaskPoll()
  } catch (e) {
    if (requestId === taskListRequestSeq) setMsg(`加载任务失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === taskListRequestSeq) loadingTasks.value = false
  }
}

/** 选中任务：拉历史事件 → 起 SSE 续读。 */
async function selectTask(id: number) {
  const requestId = ++taskRequestSeq
  stopStream?.()
  stopStream = null
  stopSessionStream?.()
  stopSessionStream = null
  activeTaskId.value = id
  events.value = []
  loadingEvents.value = true
  activeTask.value = tasks.value.find((t) => t.id === id) ?? null
  // 任务与会话合并：选中任务即关联它的会话（控制按钮直接用，不额外拉记录）
  activeSessionKey.value = activeTask.value?.sessionKey || activeTask.value?.sessionRef || null
  sessionRecords.value = []

  try {
    const history = (await listTaskEvents(id, 0)) ?? []
    if (requestId !== taskRequestSeq) return
    events.value = history
    await refreshPending(id)
  } catch (e) {
    if (requestId === taskRequestSeq) setMsg(`加载事件失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === taskRequestSeq) loadingEvents.value = false
  }
  if (requestId !== taskRequestSeq) return

  // 终态任务不必再订阅流（不会有新事件）
  const st = activeTask.value?.status ?? ''
  if (['Succeeded', 'Failed', 'Cancelled', 'Timeout', 'Interrupted'].includes(st)) return

  // G1：带已有水位续读；SSE 断线时 onDone 收到 StreamError，这里做一次退化重连
  const from = resumeAfterSeq(events.value)
  startStream(id, from)
}

/** 收到任一事件即说明 Worker 已开工：把列表与详情里滞后的「排队中」当场改成「执行中」。 */
function markTaskRunning(id: number) {
  const targets = [tasks.value.find((t) => t.id === id), activeTask.value]
  let flipped = false
  for (const task of targets) {
    if (!task) continue
    const next = advanceTaskStatus(task.status)
    if (!next) continue
    task.status = next
    flipped = true
  }
  if (flipped) syncTaskPoll()
}

function startStream(id: number, fromSeq: number) {
  stopStream = streamTaskEvents(
    id,
    fromSeq,
    (evt) => {
      if (activeTaskId.value !== id) return
      // 去重：SSE 补历史时可能与已渲染的重叠
      if (!events.value.some((e) => e.seq === evt.seq)) events.value.push(evt)
      // 事件到达即证明 Worker 已开工，顺手纠正列表/详情里滞后的「排队中」
      markTaskRunning(id)
      // 权限申请事件到达 → 立刻刷新待审批列表（审批台要即时可见）
      if (evt.type === 'PermissionRequest') void refreshPending(id)
    },
    (payload) => {
      if (activeTaskId.value !== id) return
      stopStream = null
      if (payload.status === 'StreamError') {
        // 网络抖动：退避重连一次（水位 = 已渲染的最后一条序号，游标不含）
        const last = resumeAfterSeq(events.value) || fromSeq
        window.setTimeout(() => {
          if (activeTaskId.value === id) startStream(id, last)
        }, 2000)
        return
      }
      // 任务终态：刷新任务与统计，审批台清空
      void refreshTask(id)
    },
  )
}

async function refreshTask(id: number) {
  const requestId = ++taskListRequestSeq
  try {
    const fresh = await listTasks(statusFilter.value || undefined)
    if (requestId !== taskListRequestSeq) return
    tasks.value = fresh ?? []
    if (activeTaskId.value === id) activeTask.value = tasks.value.find((t) => t.id === id) ?? activeTask.value
    stats.value = (await taskStats()) ?? {}
    if (activeTaskId.value === id) await refreshPending(id)
    syncTaskPoll()
  } catch {
    /* 刷新失败不打断界面 */
  }
}

async function refreshPending(id: number) {
  const requestId = ++pendingRequestSeq
  try {
    const fresh = (await listPendingPermissions(id)) ?? []
    if (activeTaskId.value === id && requestId === pendingRequestSeq) pendingPermissions.value = fresh
  } catch {
    if (activeTaskId.value === id && requestId === pendingRequestSeq) pendingPermissions.value = []
  }
}

async function doCancel(t: TaskDto) {
  if (t.id == null) return
  const ok = await confirmAction({
    title: '取消任务',
    message: `确定请求取消任务 ${t.taskKey}？运行中的 Agent 将尽快退出。`,
    confirmText: '取消任务',
    danger: true,
  })
  if (!ok) return
  try {
    await cancelTask(t.id)
    setMsg(`已请求取消 ${t.taskKey}`)
    await refreshTask(t.id)
  } catch (e) {
    setMsg(`取消失败：${(e as Error).message}`, 'err')
  }
}

async function decidePermission(p: PendingPermissionDto, allowed: boolean) {
  if (activeTaskId.value == null) return
  try {
    await resolvePermission(activeTaskId.value, p.requestId, allowed)
    setMsg(allowed ? `已允许 ${p.kind}（仅本次）` : `已拒绝 ${p.kind}`)
    await refreshPending(activeTaskId.value)
  } catch (e) {
    setMsg(`裁决失败：${(e as Error).message}`, 'err')
  }
}

// ────────────────────────────── 通用 ──────────────────────────────

function setMsg(text: string, type: 'ok' | 'err' = 'ok') {
  message.value = text
  messageType.value = type
}

/** 状态中文名（与后端 TaskStatus 常量一一对应，改动须双端同步）。 */
function statusLabel(status?: string): string {
  const map: Record<string, string> = {
    Queued: '排队中',
    Running: '执行中',
    AwaitingPermission: '待审批',
    Succeeded: '成功',
    Failed: '失败',
    Cancelled: '已取消',
    Timeout: '超时',
    Interrupted: '被中断',
  }
  return status ? (map[status] ?? status) : '—'
}

/** 状态徽标样式后缀。 */
function statusClass(status?: string): string {
  if (status === 'Succeeded') return 'ok-badge--ok'
  if (status === 'Running') return 'ok-badge--run'
  if (status === 'AwaitingPermission') return 'ok-badge--wait'
  if (status === 'Queued') return 'ok-badge--idle'
  return 'ok-badge--bad'
}

/** 耗时展示（秒）。 */
function elapsedText(ms?: number): string {
  if (!ms || ms <= 0) return '—'
  return ms < 1000 ? `${ms}ms` : `${(ms / 1000).toFixed(1)}s`
}

async function loadRuntimes() {
  const requestId = ++runtimeRequestSeq
  loadingRuntimes.value = true
  try {
    const raw = (await listRuntimes()) ?? []
    if (requestId !== runtimeRequestSeq) return
    runtimes.value = raw.filter(isProductRuntime)
  } catch (e) {
    if (requestId === runtimeRequestSeq) setMsg(`加载 Runtime 失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === runtimeRequestSeq) loadingRuntimes.value = false
  }
}

async function loadSessions() {
  const requestId = ++surfaceRequestSeq
  loadingSessions.value = true
  try {
    const fresh = (await listSessions()) ?? []
    if (requestId !== surfaceRequestSeq) return
    sessions.value = fresh
  } catch (e) {
    if (requestId === surfaceRequestSeq) setMsg(`加载 Session 失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === surfaceRequestSeq) loadingSessions.value = false
  }
}

async function loadRuntimeSurface() {
  await Promise.allSettled([loadRuntimes(), loadSessions()])
}

/**
 * 对当前产品面列表一键探测：并发上限 PROBE_ALL_CONCURRENCY，
 * 逐条复用 POST …/runtimes/{id}/probe；与「刷新」（只 list）分离。
 * 结果只更新状态，不展开原始 JSON。
 */
async function runProbeAllRuntimes() {
  if (probingAll.value) return
  const ids = productRuntimes.value
    .map((r) => r.runtimeId)
    .filter((id): id is string => !!id && id.trim().length > 0)
  if (!ids.length) {
    await loadRuntimeSurface()
    return
  }
  probingAll.value = true
  probeAllProgress.value = { done: 0, total: ids.length, ok: 0, err: 0 }
  for (const id of ids) {
    runtimeProbeStatus[id] = 'idle'
    delete runtimeProbeErrors[id]
  }

  await mapPool(ids, PROBE_ALL_CONCURRENCY, async (id) => {
    runtimeProbeStatus[id] = 'running'
    try {
      const r = await probeRuntime(id)
      runtimeProbeMap[id] = r
      runtimeProbeStatus[id] = 'ok'
      probeAllProgress.value.ok += 1
    } catch (e) {
      const msg = (e as Error).message
      runtimeProbeStatus[id] = 'err'
      runtimeProbeErrors[id] = msg
      probeAllProgress.value.err += 1
    } finally {
      probeAllProgress.value.done += 1
    }
  })

  probingAll.value = false
  const summary = formatProbeAllMessage(probeAllProgress.value)
  setMsg(summary.text, summary.level === 'ok' ? undefined : 'err')
  await loadRuntimeSurface()
  await loadAgents()
}

function probeStatusLabel(runtimeId?: string | null): string {
  if (!runtimeId) return ''
  const st = runtimeProbeStatus[runtimeId]
  if (st === 'running') return '探测中…'
  if (st === 'ok') return '已探测'
  if (st === 'err') return '失败'
  return ''
}

function menuOf(runtimeId?: string): ModelMenu & { loading?: boolean } {
  if (!runtimeId) return { status: 'empty', models: [], message: '' }
  return modelMenus[runtimeId] ?? { status: 'empty', models: [], message: '' }
}

function chosenModelLabel(runtimeId?: string): string {
  if (!runtimeId) return ''
  const id = modelChoice[runtimeId]
  if (!id) return ''
  const label = menuOf(runtimeId).models.find((m) => m.id === id)?.label || id
  return label.length > 22 ? `${label.slice(0, 22)}…` : label
}

async function openModelDialog(r: RuntimeDescriptorDto) {
  if (!r.runtimeId) return
  modelDialog.value = { runtimeId: r.runtimeId, name: r.name || r.runtimeId }
  await ensureModels(r.runtimeId, true)
}

function pickModel(runtimeId: string, modelId: string) {
  modelChoice[runtimeId] = modelId
}

/** 点开下拉时才读模型，避免一进页面就把每个 CLI 都问一遍。 */
async function ensureModels(runtimeId?: string, force = false) {
  if (!runtimeId) return
  const current = modelMenus[runtimeId]
  if (!force && current?.loading) return
  if (!force && current && (current.status === 'ok' || current.status === 'unauthenticated' || current.status === 'unsupported')) return
  const requestId = (modelRequestSeq.get(runtimeId) ?? 0) + 1
  modelRequestSeq.set(runtimeId, requestId)
  modelLoadingId.value = runtimeId
  modelMenus[runtimeId] = { status: 'empty', models: [], message: '正在读取模型…', loading: true }
  try {
    const r = await listRuntimeModels(runtimeId)
    if (requestId !== modelRequestSeq.get(runtimeId)) {
      modelMenus[runtimeId] = { ...menuOf(runtimeId), loading: false }
      return
    }
    modelMenus[runtimeId] = { ...parseModelMenu(r?.payloadJson), loading: false }
  } catch (e) {
    if (requestId !== modelRequestSeq.get(runtimeId)) {
      modelMenus[runtimeId] = { ...menuOf(runtimeId), loading: false }
      return
    }
    const failure = modelFailure((e as Error).message)
    modelMenus[runtimeId] = { status: 'invalid', models: [], ...failure, loading: false }
  } finally {
    if (modelLoadingId.value === runtimeId && !menuOf(runtimeId).loading) modelLoadingId.value = null
  }
}

function authHint(runtimeId?: string): string {
  if (!runtimeId) return ''
  const err = runtimeProbeMap[runtimeId]?.authError
  return err ? '登录状态：需要处理' : ''
}

async function openInstallConfirm(runtimeId?: string) {
  if (!runtimeId) {
    setMsg('RuntimeId 为空', 'err')
    return
  }
  runtimeBusyId.value = runtimeId
  try {
    const plan = await getRuntimeInstallPlan(runtimeId)
    const name = productRuntimes.value.find((r) => r.runtimeId === runtimeId)?.name || runtimeId
    installDialog.value = {
      runtimeId,
      name,
      preview: parseInstallPreview(plan?.planJson),
      phase: 'preview',
      outcome: null,
    }
  } catch (e) {
    setMsg(`获取安装计划失败：${(e as Error).message}`, 'err')
  } finally {
    runtimeBusyId.value = null
  }
}

function closeInstall() {
  if (installDialog.value?.phase === 'running') return
  installDialog.value = null
}

async function confirmInstall() {
  const target = installDialog.value
  if (!target || !target.preview.canRun || target.phase !== 'preview') return
  installDialog.value = { ...target, phase: 'running' }
  try {
    const result = await installRuntime(target.runtimeId, true)
    const outcome = parseInstallOutcome(result?.resultJson)
    installDialog.value = { ...target, phase: 'done', outcome }
    setMsg(outcome.text, outcome.level === 'ok' ? 'ok' : 'err')
    await loadRuntimeSurface()
    if (outcome.level === 'ok') await ensureModels(target.runtimeId, true)
  } catch (e) {
    const outcome: InstallOutcome = { level: 'err', text: `安装没有完成：${(e as Error).message}` }
    installDialog.value = { ...target, phase: 'done', outcome }
    setMsg(outcome.text, 'err')
  }
}

async function selectSession(sessionKey?: string) {
  const requestId = ++sessionRecordRequestSeq
  stopSessionStream?.()
  stopSessionStream = null
  if (!sessionKey) {
    activeSessionKey.value = null
    sessionRecords.value = []
    loadingSessionRecords.value = false
    return
  }
  activeSessionKey.value = sessionKey
  sessionRecords.value = []
  loadingSessionRecords.value = true
  try {
    const records = (await listSessionRecords(sessionKey)) ?? []
    if (requestId !== sessionRecordRequestSeq || activeSessionKey.value !== sessionKey) return
    sessionRecords.value = records
    const from = resumeAfterSequence(records)
    stopSessionStream = streamSessionRecords(
      sessionKey,
      from,
      (rec) => {
        if (activeSessionKey.value === sessionKey) sessionRecords.value = [...sessionRecords.value, rec]
      },
      () => {
        /* done / error：保留已有 records */
      },
    )
  } catch (e) {
    if (requestId === sessionRecordRequestSeq && activeSessionKey.value === sessionKey)
      setMsg(`加载会话 Record 失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === sessionRecordRequestSeq) loadingSessionRecords.value = false
  }
}

async function selectOrphanSession(sessionKey?: string) {
  stopStream?.()
  stopStream = null
  taskRequestSeq += 1
  activeTaskId.value = null
  activeTask.value = null
  events.value = []
  loadingEvents.value = false
  await selectSession(sessionKey)
}

async function runSessionInput() {
  const key = activeSessionKey.value
  if (!key) return
  const steer = activeSteer.value
  if (!steer.ok) {
    setMsg(steer.reason || '不支持 Steer', 'err')
    return
  }
  const text = sessionInputText.value.trim()
  if (!text) {
    setMsg('请输入要投递的内容', 'err')
    return
  }
  const requestId = ++sessionActionSeq
  sessionBusy.value = true
  try {
    const r = await sendSessionInput(key, text)
    const recordRequestSeq = sessionRecordRequestSeq
    if (activeSessionKey.value !== key || requestId !== sessionActionSeq || recordRequestSeq !== sessionRecordRequestSeq) return
    setMsg(r?.accepted ? `已投递（${r.code ?? 'ok'}）` : `投递被拒：${r?.reason ?? r?.code ?? 'rejected'}`, r?.accepted ? 'ok' : 'err')
    sessionInputText.value = ''
    const records = (await listSessionRecords(key)) ?? sessionRecords.value
    if (activeSessionKey.value === key && requestId === sessionActionSeq && recordRequestSeq === sessionRecordRequestSeq)
      sessionRecords.value = records
  } catch (e) {
    if (activeSessionKey.value === key && requestId === sessionActionSeq)
      setMsg(`投递失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === sessionActionSeq) sessionBusy.value = false
  }
}

async function runSessionAbort() {
  const key = activeSessionKey.value
  if (!key) return
  const ab = activeAbort.value
  if (!ab.ok) {
    setMsg(ab.reason || '不支持 abort', 'err')
    return
  }
  const requestId = ++sessionActionSeq
  sessionBusy.value = true
  try {
    const r = await abortSession(key)
    if (activeSessionKey.value !== key || requestId !== sessionActionSeq) return
    setMsg(r?.accepted ? `已 abort（${r.code ?? 'ok'}）` : `abort 被拒：${r?.reason ?? r?.code}`, r?.accepted ? 'ok' : 'err')
    await loadRuntimeSurface()
  } catch (e) {
    if (activeSessionKey.value === key && requestId === sessionActionSeq)
      setMsg(`abort 失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === sessionActionSeq) sessionBusy.value = false
  }
}

async function runSessionClose() {
  const key = activeSessionKey.value
  if (!key || sessionClosed(activeSession.value)) return
  const ok = await confirmAction({
    title: '关闭会话',
    message: `关闭会话 ${key} 后将无法 Steer 续接。确定关闭？`,
    confirmText: '关闭',
    danger: true,
  })
  if (!ok) return
  const requestId = ++sessionActionSeq
  sessionBusy.value = true
  try {
    await closeSession(key)
    if (activeSessionKey.value !== key || requestId !== sessionActionSeq) return
    setMsg(`会话 ${key} 已关闭`)
    stopSessionStream?.()
    stopSessionStream = null
    activeSessionKey.value = null
    sessionRecords.value = []
    await loadRuntimeSurface()
  } catch (e) {
    if (activeSessionKey.value === key && requestId === sessionActionSeq)
      setMsg(`关闭失败：${(e as Error).message}`, 'err')
  } finally {
    if (requestId === sessionActionSeq) sessionBusy.value = false
  }
}

onMounted(async () => {
  const taskId = taskIdFromSearch(window.location.search)
  // 深链只依赖任务列表；本机 Agent 探测（listRuntimes）较慢，放后台并行，
  // 否则 ?id= 打开任务会被探测拖住十余秒。
  void Promise.allSettled([loadAgents(), loadRuntimeSurface(), loadSharedProjects()])
  void fetchPluginVersion('agent-hub')
    .then((version) => { pluginVersion.value = version })
    .catch(() => { pluginVersion.value = '' })
  if (Number.isInteger(taskId) && taskId > 0) {
    tab.value = 'tasks'
    statusFilter.value = ''
  }
  await loadTasks()
  if (Number.isInteger(taskId) && taskId > 0) await selectTask(taskId)
})

onBeforeUnmount(() => {
  // 铁律：卸载必须停流，否则宿主切页后仍有一条 SSE 长连接挂着
  stopStream?.()
  stopStream = null
  stopSessionStream?.()
  stopSessionStream = null
  stopTaskPoll()
})
</script>

<template>
  <div class="ok ok-root">
    <header class="ok-header">
      <div>
        <div class="ok-eyebrow">AGENT HUB · 中枢调度</div>
        <div class="ok-title">Agent 中枢 <span v-if="pluginVersion" class="ok-version">v{{ pluginVersion }}</span></div>
        <div class="ok-subtitle">
          本机装了哪些、有没有登记、用哪个模型，都在这一页。
        </div>
      </div>
      <div class="ok-stats">
        <span class="ok-stat"><b>{{ loadingAgents ? '—' : agents.length }}</b> 已登记</span>
        <span class="ok-stat"><b>{{ loadingTasks ? '—' : (stats.Running ?? 0) }}</b> 执行中</span>
        <span class="ok-stat" :class="{ 'ok-stat--alert': (stats.PendingApprovals ?? 0) > 0 }">
          <b>{{ loadingTasks ? '—' : (stats.PendingApprovals ?? 0) }}</b> 待审批
        </span>
      </div>
    </header>

    <div v-if="message" class="ok-alert" :class="messageType === 'err' ? 'ok-alert--err' : 'ok-alert--ok'">
      {{ message }}
    </div>

    <nav class="ok-tabs">
      <el-button text
        class="ok-tab"
        :class="{ 'ok-tab--on': tab === 'runtimes' }"
        @click="tab = 'runtimes'; loadRuntimeSurface()"
      >
        本机 Agent
      </el-button>
      <el-button text class="ok-tab" :class="{ 'ok-tab--on': tab === 'delegate' }" @click="tab = 'delegate'">
        发起委派
      </el-button>
      <el-button text
        class="ok-tab"
        :class="{ 'ok-tab--on': tab === 'tasks' }"
        @click="tab = 'tasks'; loadSessions()"
      >
        任务台
      </el-button>
    </nav>

    <!-- ─────────── 发起委派 ─────────── -->
    <section v-show="tab === 'delegate'" class="ok-panel">
      <div v-if="loadingRuntimes && !installedRuntimes.length" class="ok-empty">
        正在读取已安装的 Agent…
      </div>
      <div v-else-if="!installedRuntimes.length" class="ok-empty">
        没有已安装、可以发起的 Agent。未安装的先在「本机 Agent」安装。
      </div>

      <div v-else class="ok-form">
        <label class="ok-form__label" for="agent-hub-runtime">目标 Agent</label>
        <ElSelect
          id="agent-hub-runtime"
          v-model="delegate.runtimeId"
          class="ok-ep-field"
          placeholder="请选择…"
          filterable
          aria-label="目标 Agent"
        >
          <ElOption
            v-for="r in installedRuntimes"
            :key="r.runtimeId"
            :label="r.name || r.runtimeId || ''"
            :value="r.runtimeId || ''"
          />
        </ElSelect>

        <div class="ok-form__note">
          当前模型：{{ chosenModelLabel(delegate.runtimeId) || '尚未选择（由 Agent 使用自己的默认模型）' }}。
          在「本机 Agent」点「模型」选择后，本次新会话会使用该模型。
        </div>

        <label class="ok-form__label" for="agent-hub-prompt">提示词</label>
        <ElInput
          id="agent-hub-prompt"
          v-model="delegate.prompt"
          class="ok-ep-field"
          type="textarea"
          :rows="6"
          aria-label="提示词"
          placeholder="把要它做的事描述清楚：目标、约束、期望产出。"
        />

        <label class="ok-form__label" for="agent-hub-project">项目</label>
        <ElSelect
          id="agent-hub-project"
          v-model="delegate.cwd"
          class="ok-ep-field"
          filterable
          clearable
          data-testid="delegate-project"
          :placeholder="delegateProjectPlaceholder"
          :no-data-text="sharedProjectsNoDataText"
          aria-label="项目"
        >
          <ElOption
            v-for="p in sharedProjectOptions"
            :key="p.id ?? p.root"
            :label="p.name || p.root || ''"
            :value="p.root || ''"
          >
            <span class="ok-project-opt-name">{{ p.name || p.root }}</span>
            <span v-if="p.name && p.root" class="ok-project-opt-root">{{ p.root }}</span>
          </ElOption>
        </ElSelect>
        <div v-if="sharedProjectsLoadFailed" class="ok-form__note ok-form__note--warn">
          项目清单加载失败，请刷新页面重试；仍可不选项目直接委派。
        </div>
        <div v-else-if="!sharedProjects.length" class="ok-form__note">
          暂无已登记项目，请先在「项目档案」登记目录；不选则使用 Agent 默认目录。
        </div>
        <div v-else class="ok-form__note">
          与 sems / 智能体共用项目清单，可不选项目。
        </div>

        <label class="ok-form__label" for="agent-hub-permission">权限模式</label>
        <ElSelect
          id="agent-hub-permission"
          v-model="delegate.permissionMode"
          class="ok-ep-field"
          aria-label="权限模式"
        >
          <ElOption label="read-only（只读，最安全）" value="read-only" />
          <ElOption label="workspace-write（可写工作区）" value="workspace-write" />
          <ElOption label="accept-edits（自动接受编辑）" value="accept-edits" />
        </ElSelect>

        <label class="ok-form__label" for="agent-hub-session-key">SessionKey（可选，续接）</label>
        <ElInput
          id="agent-hub-session-key"
          v-model="delegate.sessionKey"
          class="ok-ep-field"
          clearable
          aria-label="SessionKey（可选，续接）"
          placeholder="留空开新会话；填入上次任务返回的 SessionKey 以续接"
        />

        <div class="ok-form__note">
          只列出探测结果里已安装的。提交时按这个运行时建立或补上 OAR 交互口，不依赖 CLI 配置是否存在。
          默认只读。越权的写操作会回到「任务台 → 审批台」等你裁决；授信后才自动放行。
        </div>

        <div class="ok-form__actions">
          <el-button type="primary" :disabled="submitting" @click="submitDelegate">
            {{ submitting ? '提交中…' : '发起委派' }}
          </el-button>
          <span class="ok-hint">任务在后台执行，界面会自动切到任务台跟随事件流。</span>
        </div>
      </div>
    </section>

    <!-- ─────────── 任务台 ─────────── -->
    <section v-show="tab === 'tasks'" class="ok-panel">
      <div class="ok-toolbar">
        <ElSelect
          id="agent-hub-status-filter"
          v-model="statusFilter"
          class="ok-ep-field ok-ep-field--inline"
          aria-label="按任务状态筛选"
          @change="loadTasks"
        >
          <ElOption v-for="f in STATUS_FILTERS" :key="f.value" :label="f.label" :value="f.value" />
        </ElSelect>
        <el-button @click="loadTasks">刷新</el-button>
        <span class="ok-hint">
          共 {{ tasks.length }} 条任务<template v-if="orphanSessions.length"> · {{ orphanSessions.length }} 个未关联会话</template>
        </span>
      </div>

      <div v-if="loadingTasks" class="ok-empty">正在读取委派记录…</div>
      <div v-else-if="!tasks.length && !orphanSessions.length" class="ok-empty">还没有委派记录。</div>

      <div v-else class="ok-split">
        <ul class="ok-tasklist">
          <li
            v-for="t in tasks"
            :key="t.id"
            :data-task-id="t.id"
            class="ok-task"
            :class="{ 'ok-task--on': t.id === activeTaskId }"
            @click="t.id != null && selectTask(t.id)"
          >
            <div class="ok-task__top">
              <span class="ok-badge" :class="statusClass(t.status)">{{ statusLabel(t.status) }}</span>
              <span class="ok-task__title">{{ taskHeadline(t.prompt) }}</span>
            </div>
            <div class="ok-task__prompt">{{ taskPreview(readablePayload(t.resultText), t.id === activeTaskId ? activeTaskReply : '', readablePayload(t.prompt)) }}</div>
            <div class="ok-task__meta">
              {{ t.agentName || ('agent #' + t.agentId) }} · {{ elapsedText(t.elapsedMs) }}
            </div>
          </li>

          <template v-if="orphanSessions.length">
            <li class="ok-tasklist__group">未关联任务的会话</li>
            <li
              v-for="s in orphanSessions"
              :key="'sess-' + s.sessionKey"
              :data-session-key="s.sessionKey || ''"
              class="ok-task"
              :class="{ 'ok-task--on': activeTaskId == null && s.sessionKey === activeSessionKey }"
              @click="selectOrphanSession(s.sessionKey)"
            >
              <div class="ok-task__top">
                <RuntimeBrandIcon :runtime-id="s.runtimeId" :name="s.runtimeId" :size="22" />
                <span class="ok-task__title">{{ sessionTitle(s) }}</span>
                <span class="ok-badge">{{ sessionStatusLabel(s.status) }}</span>
              </div>
              <div class="ok-task__meta">
                {{ runtimeName(s.runtimeId) }}{{ s.model ? ` · ${s.model}` : ' · 模型未记录' }}
              </div>
              <div class="ok-task__key">{{ s.cwd || '默认工作目录' }}</div>
            </li>
          </template>
        </ul>

        <div class="ok-detail">
          <div v-if="!activeTask && !activeSession" class="ok-empty">选一条任务，对话会显示在这里。</div>

          <template v-else>
            <div v-if="activeTask" class="ok-detail__head">
              <span class="ok-badge" :class="statusClass(activeTask.status)">
                {{ statusLabel(activeTask.status) }}
              </span>
              <span class="ok-task__title">{{ taskHeadline(activeTask.prompt) }}</span>
              <details class="ok-raw">
                <summary>任务与会话标识</summary>
                <code class="ok-code">{{ activeTask.taskKey }}</code>
                <code
                  v-if="activeTask.sessionKey || activeTask.sessionRef"
                  class="ok-code"
                  title="SessionKey"
                >{{ activeTask.sessionKey || activeTask.sessionRef }}</code>
              </details>
              <el-button type="danger" size="small"
                v-if="['Queued', 'Running', 'AwaitingPermission'].includes(activeTask.status ?? '')"
                @click="doCancel(activeTask)"
              >
                取消任务
              </el-button>
            </div>

            <div v-else-if="activeSession" class="ok-detail__head">
              <RuntimeBrandIcon
                :runtime-id="activeSession.runtimeId"
                :name="activeSession.runtimeId"
                :size="28"
              />
              <span class="ok-task__title">{{ sessionTitle(activeSession) }}</span>
              <span class="ok-badge">{{ sessionStatusLabel(activeSession.status) }}</span>
              <details class="ok-raw">
                <summary>会话标识与运行信息</summary>
                <code class="ok-code">{{ activeSession.sessionKey }}</code>
                <p class="ok-hint">
                  agent #{{ activeSession.agentId }} · {{ activeSession.transport || '—' }} · gen {{ activeSession.generation ?? 0 }}
                </p>
              </details>
            </div>

            <div v-if="activeSession" class="ok-sessline">
              <RuntimeBrandIcon
                :runtime-id="activeSession.runtimeId"
                :name="activeSession.runtimeId"
                :size="20"
              />
              <span class="ok-hint">
                {{ runtimeName(activeSession.runtimeId) }} · {{ activeSession.model || '模型未记录' }} · {{ sessionStatusLabel(activeSession.status) }}
              </span>
              <el-button size="small"
                :disabled="sessionClosed(activeSession)"
                :title="sessionClosed(activeSession) ? '会话已关闭，不能续接' : '用这条会话继续委派'"
                @click="delegate.sessionKey = (activeSession?.sessionKey || ''); tab = 'delegate'"
              >
                用此会话继续委派
              </el-button>
            </div>

            <!-- 审批台：人在回路 -->
            <div v-if="activeTask && pendingPermissions.length" class="ok-approvals">
              <div class="ok-approvals__title">待审批 {{ pendingPermissions.length }} 项</div>
              <div class="ok-approval" v-for="p in pendingPermissions" :key="p.requestId">
                <div class="ok-approval__body">
                  <span class="ok-approval__kind">{{ p.kind }}</span>
                  <span class="ok-approval__detail">{{ p.detail || '（无详情）' }}</span>
                </div>
                <div class="ok-approval__actions">
                  <el-button type="primary" size="small" @click="decidePermission(p, true)">
                    允许本次
                  </el-button>
                  <el-button size="small" @click="decidePermission(p, false)">拒绝</el-button>
                </div>
              </div>
            </div>

            <AgentHubConversation
              v-if="activeTask"
              :prompt="activeTask.prompt"
              :events="events"
              :running="!isFinalTaskStatus(activeTask.status)"
            />

            <!-- 任务会话输入：向该任务的会话投递新指令（Steer/续接），免切会话页签 -->
            <template v-if="activeTaskSession">
              <div class="ok-hint" v-if="!taskSteer.ok">发送已停用：{{ taskSteer.reason }}</div>
              <div class="ok-form__row" style="margin-top: 8px">
                <ElInput
                  v-model="taskInputText"
                  class="ok-ep-field"
                  data-test="task-input"
                  aria-label="向该任务会话发送新指令"
                  :disabled="!taskSteer.ok || taskInputBusy"
                  placeholder="向该任务会话发送新指令（执行中追加 / 结束后续接）"
                  @keyup.enter="runTaskInput"
                />
              </div>
              <div class="ok-form__actions">
                <el-button size="small"
                  :type="taskSteer.ok ? 'primary' : 'default'"
                  :disabled="!taskSteer.ok || taskInputBusy"
                  :title="taskSteer.reason || '发送'"
                  data-test="task-input-send"
                  @click="runTaskInput"
                >发送</el-button>
              </div>
            </template>

            <div v-else-if="activeTask && !isFinalTaskStatus(activeTask.status)" class="ok-hint">
              执行开始后此处可向会话发送新指令。
            </div>

            <template v-else>
              <div v-if="loadingSessionRecords" class="ok-empty">正在读取会话记录…</div>
              <AgentHubConversation v-else :records="sessionRecords" />
            </template>

            <div
              v-if="activeTask && !loadingEvents && !events.length && activeTask.resultText"
              class="ok-result"
            >
              <div class="ok-result__title">Agent 回复</div>
              <div class="ok-result__prose">{{ activeTaskReply || 'Agent 未返回可显示的文本。' }}</div>
            </div>

            <details v-if="activeTask" class="ok-raw ok-raw--events">
              <summary>查看原始事件（{{ events.length }} 条）</summary>
              <AgentHubEventStream :events="events" :loading="loadingEvents" />
            </details>

            <template v-if="activeSession">
              <div class="ok-hint" v-if="!activeSteer.ok">发送已停用：{{ activeSteer.reason }}</div>
              <div class="ok-hint" v-if="!activeAbort.ok">Abort 已停用：{{ activeAbort.reason }}</div>
              <div class="ok-hint" v-if="sessionClosed(activeSession)">关闭已停用：会话{{ sessionStatusLabel(activeSession.status) }}。</div>
              <div class="ok-form__row" style="margin-top: 8px">
                <ElInput
                  id="agent-hub-session-input"
                  v-model="sessionInputText"
                  class="ok-ep-field"
                  aria-label="向会话投递输入"
                  :disabled="!activeSteer.ok || sessionBusy"
                  placeholder="向会话投递输入（Steer）"
                  @keyup.enter="runSessionInput"
                />
              </div>
              <div class="ok-form__actions">
                <el-button size="small"
                  :type="activeSteer.ok ? 'primary' : 'default'"
                  :disabled="!activeSteer.ok || sessionBusy"
                  :title="activeSteer.reason || '发送'"
                  @click="runSessionInput"
                >发送</el-button>
                <el-button size="small"
                  :disabled="!activeAbort.ok || sessionBusy"
                  :title="activeAbort.reason || 'Abort'"
                  @click="runSessionAbort"
                >Abort</el-button>
                <el-button type="danger" size="small"
                  :disabled="sessionBusy || sessionClosed(activeSession)"
                  :title="sessionClosed(activeSession) ? '会话已经关闭，无需重复关闭' : '关闭会话'"
                  @click="runSessionClose"
                >关闭会话</el-button>
              </div>
            </template>
          </template>
        </div>
      </div>
    </section>

    <!-- ─────────── 本机 Agent（OAR 安装态；会话见独立页签） ─────────── -->
    <section v-show="tab === 'runtimes'" class="ok-panel ok-panel--stack ok-panel--live">
      <div class="ok-toolbar">
        <span class="ok-hint">
          已装 {{ loadingAgents || loadingRuntimes ? '—' : installedRuntimes.length }}
          · 未装 {{ loadingAgents || loadingRuntimes ? '—' : missingRuntimes.length }}
          · 已登记 {{ loadingAgents ? '—' : agents.length }}
        </span>
      </div>

      <div class="ok-section">
        <div class="ok-section__head ok-section__head--row">
          <div class="ok-section__head-text">
            <h3 class="ok-section__title">本机 Agent</h3>
            <p class="ok-section__desc">
              OAR 适配器已随插件内置。已安装的可直接「发起委派」，点「模型」可按需选型；还没有的点「安装」。登记只修改名称和策略，不是委派前置条件。复查用「一键探测」。
            </p>
          </div>
          <div class="ok-section__head-actions">
            <el-button type="primary"
              :disabled="probingAll || loadingRuntimes"
              :title="productRuntimes.length ? '复查当前列表的安装状态（同时最多 3 个）' : '再读一次本机 Agent'"
              @click="runProbeAllRuntimes"
            >
              {{ probingAll
                ? `探测中… ${probeAllProgress.done}/${probeAllProgress.total}`
                : '一键探测' }}
            </el-button>
            <span
              v-if="probeAllProgress.total > 0 && !probingAll"
              class="ok-hint"
            >
              上次：{{ probeAllProgress.ok }} 成功
              <template v-if="probeAllProgress.err"> · {{ probeAllProgress.err }} 失败</template>
            </span>
          </div>
        </div>

        <div v-if="loadingRuntimes && !productRuntimes.length" class="ok-empty">
          正在读取本机 Agent…
        </div>
        <template v-else-if="!productRuntimes.length">
          <div class="ok-empty">
            没有读到 Agent 列表。OAR 运行时底座随插件打包分发；确认插件已启动后点「一键探测」。
          </div>
        </template>

        <ul v-else class="ok-runtime-grid">
          <li
            v-for="(r, i) in productRuntimes"
            :key="(r.runtimeId || '') + '-' + i"
            :data-runtime-id="r.runtimeId || ''"
            class="ok-runtime-card"
            :class="{
              'ok-runtime-card--ok': isInstalledRuntime(r),
              'ok-runtime-card--probing': r.runtimeId && runtimeProbeStatus[r.runtimeId] === 'running',
              'ok-runtime-card--probe-err': r.runtimeId && runtimeProbeStatus[r.runtimeId] === 'err',
            }"
          >
            <div class="ok-runtime-card__head">
              <RuntimeBrandIcon
                :runtime-id="r.runtimeId"
                :vendor="r.vendor"
                :name="r.name"
                :size="36"
              />
              <div class="ok-runtime-card__ident">
                <div class="ok-runtime-card__name">{{ r.name || r.runtimeId }}</div>
                <div class="ok-runtime-card__meta">
                  <code class="ok-code">{{ r.runtimeId || '—' }}</code>
                  <span>· {{ r.transport || '—' }}</span>
                </div>
              </div>
              <div class="ok-runtime-card__badges">
                <span
                  v-if="r.runtimeId && probeStatusLabel(r.runtimeId)"
                  class="ok-badge"
                  :class="{
                    'ok-badge--busy': runtimeProbeStatus[r.runtimeId!] === 'running',
                    'ok-badge--ok': runtimeProbeStatus[r.runtimeId!] === 'ok',
                    'ok-badge--err': runtimeProbeStatus[r.runtimeId!] === 'err',
                  }"
                >{{ probeStatusLabel(r.runtimeId) }}</span>
                <span class="ok-badge" :class="installBadge(r).cls">{{ installBadge(r).label }}</span>
              </div>
            </div>
            <details v-if="r.unavailableReason || (r.runtimeId && runtimeProbeErrors[r.runtimeId])" class="ok-raw">
              <summary>查看状态详情</summary>
              <p class="ok-runtime-card__reason">{{ r.unavailableReason }}</p>
              <p v-if="r.runtimeId && runtimeProbeErrors[r.runtimeId]" class="ok-runtime-card__reason ok-runtime-card__reason--err">{{ runtimeProbeErrors[r.runtimeId] }}</p>
            </details>
            <p v-if="authHint(r.runtimeId)" class="ok-hint">{{ authHint(r.runtimeId) }}</p>
            <p v-if="chosenModelLabel(r.runtimeId)" class="ok-hint">已选 {{ chosenModelLabel(r.runtimeId) }}</p>
            <div class="ok-runtime-card__actions">
              <el-button size="small"
                v-if="isInstalledRuntime(r) && r.runtimeId"
                :disabled="probingAll || modelLoadingId === r.runtimeId"
                @click="openModelDialog(r)"
              >{{ modelLoadingId === r.runtimeId ? '读取中…' : '模型' }}</el-button>
              <el-button size="small"
                v-else-if="showInstall(r)"
                :disabled="!r.runtimeId || probingAll || runtimeBusyId === r.runtimeId"
                @click="openInstallConfirm(r.runtimeId)"
              >{{ runtimeBusyId === r.runtimeId ? '准备中…' : '安装' }}</el-button>
              <template v-if="agentOf(r)">
                <span class="ok-badge" :class="agentOf(r)?.trusted ? 'ok-badge--wait' : 'ok-badge--idle'">
                  {{ agentOf(r)?.trusted ? '已授信' : '已登记' }}
                </span>
                <el-button size="small" v-if="!agentOf(r)?.trusted" @click="openTrust(agentOf(r)!)">授信</el-button>
                <el-button size="small" v-else @click="revokeTrust(agentOf(r)!)">取消授信</el-button>
                <el-button size="small" @click="openEdit(agentOf(r)!)">编辑</el-button>
                <el-button type="danger" size="small" @click="removeAgent(agentOf(r)!)">删除</el-button>
              </template>
              <el-button size="small" v-else @click="openCreateFrom(r)">登记</el-button>
            </div>
          </li>
        </ul>
      </div>

      <div v-if="!loadingAgents && !loadingRuntimes && !loadingSessions && extraAgents.length" class="ok-section">
        <div class="ok-section__head">
          <h3 class="ok-section__title">已登记、未对应到上面的运行时</h3>
          <p class="ok-section__desc">这些登记还能授信和删除。本机检测以上面的列表为准。</p>
        </div>
        <AgentHubAgentCard
          v-for="a in extraAgents"
          :key="a.id"
          :agent="a"
          @edit="openEdit(a)"
          @remove="removeAgent(a)"
          @trust="openTrust(a)"
          @revoke="revokeTrust(a)"
        />
      </div>
    </section>

    <!-- 授信对话框 -->
    <ElDialog
      :model-value="trustTarget != null"
      :title="trustTarget ? `授信「${trustTarget.name}」` : ''"
      width="min(520px, 92vw)"
      class="ok-ep-dialog"
      destroy-on-close
      @update:model-value="(open) => { if (!open) trustTarget = null }"
    >
      <div class="ok-modal__desc">
        授信后，范围内（且仅范围内）的权限申请将自动放行、不再打断你。
        范围之外仍走人工审批。留空范围不予提交——空范围等于放开一切。
      </div>

      <div class="ok-scopes">
        <ElCheckbox
          v-for="s in SCOPE_OPTIONS"
          :key="s.value"
          :model-value="trustScopes.includes(s.value)"
          class="ok-scope-check"
          @update:model-value="(on: boolean) => setScope(s.value, on)"
        >
          {{ s.label }} <code class="ok-code">{{ s.value }}</code>
        </ElCheckbox>
      </div>

      <div class="ok-scope-add">
        <ElInput
          id="agent-hub-trust-draft"
          v-model="trustDraft"
          class="ok-ep-field"
          aria-label="自定义授权范围"
          placeholder="自定义范围（如 read_dir）"
          @keyup.enter="addCustomScope"
        />
        <el-button size="small" @click="addCustomScope">加入</el-button>
      </div>

      <div class="ok-scope-current">
        已选：<code class="ok-code">{{ trustScopes.join(', ') || '（空）' }}</code>
      </div>

      <template #footer>
        <el-button type="primary" @click="submitTrust">确认授信</el-button>
        <el-button @click="trustTarget = null">取消</el-button>
      </template>
    </ElDialog>

    <!-- 登记表单：跟在点击处用弹窗打开，不插到列表顶上 -->
    <ElDialog
      v-model="showForm"
      width="min(760px, 92vw)"
      class="ok-ep-dialog ok-ep-dialog--form"
      :show-close="true"
      destroy-on-close
    >
      <AgentHubAgentForm
        :agents="agents"
        :editing-id="editingId"
        :preset="createPreset"
        @submit="submitForm"
        @cancel="showForm = false"
      />
    </ElDialog>

    <!-- 模型详情：卡片上只留短名，完整列表在弹窗 -->
    <ElDialog
      :model-value="modelDialog != null"
      :title="modelDialog ? `模型「${modelDialog.name}」` : ''"
      width="min(560px, 92vw)"
      class="ok-ep-dialog ok-ep-dialog--models"
      aria-label="选择模型"
      destroy-on-close
      @update:model-value="(open) => { if (!open) modelDialog = null }"
    >
      <template v-if="modelDialog">
        <div class="ok-modal__desc">
          {{ menuOf(modelDialog.runtimeId).loading
            ? '正在读取模型…'
            : (menuOf(modelDialog.runtimeId).message || '点一条作为这次选用。完整名称只在这里展开。') }}
        </div>
        <div v-if="menuOf(modelDialog.runtimeId).loading" class="ok-empty" role="status">正在读取模型，请稍候…</div>
        <ul v-else-if="menuOf(modelDialog.runtimeId).models.length" class="ok-model-list">
          <li v-for="m in menuOf(modelDialog.runtimeId).models" :key="m.id">
            <el-button
              text
              class="ok-model-row"
              :data-model-id="m.id"
              :class="{ 'ok-model-row--on': modelChoice[modelDialog.runtimeId] === m.id }"
              :disabled="m.disabled"
              @click="pickModel(modelDialog.runtimeId, m.id)"
            >
              <span class="ok-model-row__label">{{ m.label }}</span>
              <code class="ok-code">{{ m.id }}</code>
            </el-button>
          </li>
        </ul>
        <details v-if="menuOf(modelDialog.runtimeId).detail" class="ok-raw">
          <summary>查看错误详情</summary>
          <pre class="ok-result__body">{{ menuOf(modelDialog.runtimeId).detail }}</pre>
        </details>
      </template>
      <template #footer>
        <el-button
          v-if="modelDialog"
          :disabled="!!menuOf(modelDialog.runtimeId).loading"
          @click="ensureModels(modelDialog.runtimeId, true)"
        >重新读取</el-button>
        <el-button type="primary" @click="modelDialog = null">完成</el-button>
      </template>
    </ElDialog>

    <!-- 安装对话框：计划、执行、结果 -->
    <ElDialog
      :model-value="installDialog != null"
      :title="installDialog ? `安装「${installDialog.name}」` : ''"
      width="min(520px, 92vw)"
      class="ok-ep-dialog"
      destroy-on-close
      @update:model-value="(open) => { if (!open) closeInstall() }"
    >
      <template v-if="installDialog">
        <div class="ok-modal__desc">
          {{ installDialog.phase === 'done' && installDialog.outcome
            ? installDialog.outcome.text
            : installDialog.preview.headline }}
        </div>
        <ol v-if="installDialog.phase !== 'done' && installDialog.preview.steps.length" class="ok-steps">
          <li v-for="(step, i) in installDialog.preview.steps" :key="i">
            <p class="ok-install-step__instruction">{{ step.instruction }}</p>
            <pre class="ok-install-step__command"><code>{{ step.command }}</code></pre>
          </li>
        </ol>
        <p v-if="installDialog.preview.source && installDialog.phase !== 'done'" class="ok-hint">
          说明：{{ installDialog.preview.source }}
        </p>
        <details v-if="installDialog.preview.detail && installDialog.phase !== 'done'" class="ok-raw">
          <summary>查看厂商原始说明</summary>
          <pre class="ok-result__body">{{ installDialog.preview.detail }}</pre>
        </details>
      </template>
      <template #footer>
        <template v-if="installDialog">
          <el-button
            v-if="installDialog.phase === 'preview' && installDialog.preview.canRun"
            type="primary"
            @click="confirmInstall"
          >开始安装</el-button>
          <el-button v-if="installDialog.phase === 'running'" type="primary" disabled>正在安装…</el-button>
          <el-button v-if="installDialog.phase === 'done'" type="primary" @click="closeInstall">完成</el-button>
          <el-button v-if="installDialog.phase === 'preview'" @click="closeInstall">
            {{ installDialog.preview.canRun ? '取消' : '知道了' }}
          </el-button>
        </template>
      </template>
    </ElDialog>
  </div>
</template>

<style>
/* 仅走 --el-* token，不定义独立色值；插件无 Tailwind，布局类自写。
   前缀 ok- 取自「其它 agent 中枢」的语义缩写，避免与宿主类名撞车。 */
.ok-root {
  font-family: var(--el-font-family, system-ui, sans-serif);
  color: var(--el-text-color-primary);
  background: var(--el-bg-color-page);
  padding: 20px;
  box-sizing: border-box;
}
.ok-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 16px;
  margin-bottom: 14px;
  flex-wrap: wrap;
}
.ok-eyebrow {
  font-size: 11px;
  font-weight: 600;
  letter-spacing: 0.12em;
  text-transform: uppercase;
  color: var(--el-text-color-secondary);
  margin-bottom: 6px;
}
.ok-title {
  font-size: 28px;
  font-weight: 600;
  font-family: var(--font-serif-cn, Georgia, 'Times New Roman', serif);
  line-height: 1.2;
}
.ok-version {
  font-size: 12px;
  font-weight: 500;
  padding: 1px 8px;
  border-radius: 10px;
  background: var(--el-fill-color-light);
  color: var(--el-text-color-secondary);
  vertical-align: middle;
}
.ok-subtitle {
  margin-top: 4px;
  font-size: 13px;
  color: var(--el-text-color-secondary);
  line-height: 1.5;
  max-width: 640px;
}
.ok-stats {
  display: flex;
  gap: 14px;
  font-size: 13px;
  color: var(--el-text-color-secondary);
}
.ok-stat b {
  color: var(--el-text-color-primary);
  font-size: 15px;
  margin-right: 2px;
}
.ok-stat--alert b {
  color: var(--el-color-warning);
}
.ok-alert {
  padding: 10px 14px;
  border-radius: var(--el-border-radius-base, 6px);
  margin-bottom: 14px;
  font-size: 13px;
}
.ok-alert--ok {
  background: var(--el-color-success-light-9);
  color: var(--el-color-success);
  border: 1px solid var(--el-color-success-light-5);
}
.ok-alert--err {
  background: var(--el-color-danger-light-9);
  color: var(--el-color-danger);
  border: 1px solid var(--el-color-danger-light-5);
}
.ok-panel {
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color-light);
  border-radius: 12px;
  padding: 20px;
  backdrop-filter: blur(12px);
}
.ok-panel--stack {
  display: flex;
  flex-direction: column;
  gap: 28px;
}
.ok-panel--stack > * {
  flex-shrink: 0;
}
.ok-section {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding-top: 4px;
  border-top: 1px solid var(--el-border-color-lighter);
}
.ok-section:first-of-type {
  border-top: none;
  padding-top: 0;
}
.ok-section__head {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.ok-section__head--row {
  flex-direction: row;
  flex-wrap: wrap;
  align-items: flex-start;
  justify-content: space-between;
  gap: 12px;
}
.ok-section__head-text {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
  flex: 1 1 240px;
}
.ok-section__head-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  flex: 0 0 auto;
}
.ok-section__title {
  margin: 0;
  font-size: 16px;
  font-weight: 600;
  font-family: var(--font-serif-cn, Georgia, 'Times New Roman', serif);
  color: var(--el-text-color-primary);
  letter-spacing: 0.02em;
}
.ok-section__desc {
  margin: 0;
  font-size: 12px;
  line-height: 1.5;
  color: var(--el-text-color-secondary);
  max-width: 720px;
}
.ok-runtime-grid {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(280px, 1fr));
  gap: 12px;
}
.ok-runtime-card {
  border: 1px solid var(--el-border-color-light);
  border-radius: var(--el-border-radius-base, 8px);
  background: var(--el-fill-color-blank, var(--el-bg-color));
  padding: 12px 14px;
  display: flex;
  flex-direction: column;
  gap: 8px;
}
.ok-runtime-card--ok {
  border-color: color-mix(in srgb, var(--el-color-success) 35%, var(--el-border-color-light));
}
.ok-runtime-card--probing {
  border-color: color-mix(in srgb, var(--el-color-primary) 40%, var(--el-border-color-light));
}
.ok-runtime-card--probe-err {
  border-color: color-mix(in srgb, var(--el-color-danger) 40%, var(--el-border-color-light));
}
.ok-runtime-card__badges {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 4px;
}
.ok-runtime-card__reason--err {
  color: var(--el-color-danger);
}
.ok-runtime-card__head {
  display: flex;
  align-items: flex-start;
  gap: 10px;
}
.ok-runtime-card__ident {
  flex: 1;
  min-width: 0;
}
.ok-runtime-card__name {
  font-size: 14px;
  font-weight: 600;
  color: var(--el-text-color-primary);
  line-height: 1.3;
}
.ok-runtime-card__meta {
  margin-top: 2px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  align-items: center;
}
.ok-runtime-card__reason {
  margin: 0;
  font-size: 12px;
  color: var(--el-text-color-secondary);
  line-height: 1.4;
}
.ok-runtime-card__actions {
  display: flex;
  flex-wrap: wrap;
  gap: 6px;
}
.ok-result--compact {
  margin-top: 4px;
}
.ok-result--compact .ok-result__body {
  max-height: 140px;
  overflow: auto;
}
.ok-tabs {
  display: flex;
  gap: 4px;
  border-bottom: 1px solid var(--el-border-color-lighter);
  margin-bottom: 16px;
}
.ok-tab {
  border: none;
  background: transparent;
  padding: 9px 16px;
  font-size: 14px;
  color: var(--el-text-color-regular);
  cursor: pointer;
  border-bottom: 2px solid transparent;
}
.ok-tab--on {
  color: color-mix(in srgb, var(--el-color-primary) 80%, var(--el-text-color-primary));
  border-bottom-color: var(--el-color-primary);
  font-weight: 500;
}
.ok-toolbar {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 14px;
  flex-wrap: wrap;
}
.ok-model-list {
  list-style: none;
  margin: 10px 0 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 360px;
  overflow: auto;
}
.ok-model-row {
  width: 100%;
  text-align: left;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 2px;
  padding: 8px 10px;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-base, 6px);
  background: var(--el-bg-color);
  color: var(--el-text-color-primary);
  cursor: pointer;
}
.ok-model-row--on {
  border-color: var(--el-color-primary);
  background: var(--el-color-primary-light-9);
}
.ok-model-row:disabled {
  cursor: default;
  color: var(--el-text-color-secondary);
}
.ok-model-row__label {
  white-space: normal;
  word-break: break-word;
}
.ok-steps {
  margin: 8px 0 0;
  padding-left: 1.2em;
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.ok-steps .ok-code {
  white-space: pre-wrap;
  word-break: break-word;
}
.ok-hint {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-code {
  font-family: var(--font-mono, monospace);
  font-size: 12px;
  background: var(--el-fill-color-light);
  padding: 1px 6px;
  border-radius: 4px;
  color: var(--el-text-color-regular);
}
.ok-empty {
  padding: 32px 16px;
  text-align: center;
  font-size: 13px;
  color: var(--el-text-color-secondary);
  background: var(--el-bg-color);
  border: 1px dashed var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
}
.ok-input {
  height: 32px;
  padding: 0 10px;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-base, 6px);
  background: var(--el-fill-color-blank);
  color: var(--el-text-color-primary);
  font-size: 13px;
  box-sizing: border-box;
  outline: none;
  font-family: inherit;
  width: 100%;
}
.ok-input:focus {
  border-color: var(--el-color-primary);
}
.ok-input--inline {
  width: auto;
  min-width: 130px;
}
.ok-input:disabled {
  opacity: 0.6;
  cursor: not-allowed;
  background: var(--el-disabled-bg-color, var(--el-fill-color-light));
}
.ok-textarea {
  height: auto;
  padding: 8px 10px;
  line-height: 1.6;
  resize: vertical;
}
.ok-badge {
  font-size: 12px;
  padding: 1px 8px;
  border-radius: 10px;
  font-weight: 500;
  white-space: nowrap;
}
.ok-badge--ok {
  background: var(--el-color-success-light-9);
  color: color-mix(in srgb, var(--el-color-success) 75%, var(--el-text-color-primary));
}
.ok-badge--run {
  background: var(--el-color-primary-light-9);
  color: color-mix(in srgb, var(--el-color-primary) 75%, var(--el-text-color-primary));
}
.ok-badge--wait {
  background: var(--el-color-warning-light-9);
  color: color-mix(in srgb, var(--el-color-warning) 75%, var(--el-text-color-primary));
}
.ok-badge--idle {
  background: var(--el-fill-color-light);
  color: var(--el-text-color-secondary);
}
.ok-badge--bad {
  background: var(--el-color-danger-light-9);
  color: color-mix(in srgb, var(--el-color-danger) 60%, var(--el-text-color-primary));
}
.ok-badge--err {
  background: var(--el-color-danger-light-9);
  color: color-mix(in srgb, var(--el-color-danger) 60%, var(--el-text-color-primary));
}
.ok-badge--busy {
  background: var(--el-color-primary-light-9);
  color: color-mix(in srgb, var(--el-color-primary) 60%, var(--el-text-color-primary));
}

/* 附加扫描目录配置 */
.ok-scan-dirs {
  background: var(--el-bg-color);
  border: 1px dashed var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 12px 14px;
  margin-bottom: 14px;
}
.ok-scan-dirs__head {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
  margin-bottom: 8px;
}
.ok-scan-dirs__label {
  font-size: 13px;
  font-weight: 600;
}
.ok-scan-dirs__input {
  font-family: var(--font-mono, monospace);
  font-size: 12px;
}

/* 扫描候选 */
.ok-discovered {
  background: var(--el-bg-color);
  border: 1px solid var(--el-color-primary-light-7);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 12px 14px;
  margin-bottom: 14px;
}
.ok-discovered__title {
  font-size: 13px;
  font-weight: 600;
  margin-bottom: 8px;
}
.ok-discovered__row {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 6px 0;
  font-size: 13px;
}
.ok-discovered__name {
  min-width: 120px;
  font-weight: 500;
}

/* 表单 */
.ok-form {
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 18px;
  max-width: 720px;
}
.ok-form__label {
  display: block;
  font-size: 13px;
  color: var(--el-text-color-regular);
  margin: 12px 0 6px;
}
.ok-form__label:first-child {
  margin-top: 0;
}
.ok-ep-field {
  width: 100%;
}
.ok-ep-field--inline {
  width: auto;
  min-width: 160px;
}
.ok-project-opt-name {
  display: block;
  font-size: 13px;
  line-height: 1.4;
}
.ok-project-opt-root {
  display: block;
  font-size: 11px;
  line-height: 1.35;
  color: var(--el-text-color-secondary);
}
.ok-form__note {
  margin-top: 12px;
  padding: 10px 12px;
  font-size: 12px;
  line-height: 1.7;
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-light);
  border-radius: var(--el-border-radius-base, 6px);
}
.ok-form__note--warn {
  color: var(--el-color-warning);
}
.ok-form__actions {
  display: flex;
  align-items: center;
  gap: 12px;
  margin-top: 16px;
}

/* 任务台左右分栏 */
.ok-split {
  display: grid;
  grid-template-columns: 320px 1fr;
  gap: 14px;
  align-items: start;
}
@media (max-width: 900px) {
  .ok-split {
    grid-template-columns: 1fr;
  }
}
.ok-tasklist {
  list-style: none;
  margin: 0;
  padding: 0;
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  overflow: hidden;
  max-height: 620px;
  overflow-y: auto;
}
.ok-task {
  padding: 10px 12px;
  border-bottom: 1px solid var(--el-border-color-lighter);
  cursor: pointer;
}
.ok-record-more {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
  padding: 8px 12px;
  border-bottom: 1px solid var(--el-border-color-lighter);
  cursor: default;
}
.ok-record-more:hover {
  background: transparent;
}
.ok-task:last-child {
  border-bottom: none;
}
.ok-task:hover {
  background: var(--el-fill-color-light);
}
.ok-task--on {
  background: var(--el-color-primary-light-9);
  box-shadow: inset 3px 0 0 var(--el-color-primary);
}
.ok-task__top {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 4px;
}
.ok-task__key {
  font-family: var(--font-mono, monospace);
  font-size: 11px;
  color: var(--el-text-color-secondary);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.ok-task__title {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: 13px;
  font-weight: 600;
  color: var(--el-text-color-primary);
}
.ok-task__prompt {
  font-size: 13px;
  line-height: 1.5;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}
.ok-task__meta {
  margin-top: 4px;
  font-size: 11px;
  color: var(--el-text-color-secondary);
}
.ok-detail {
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 14px;
  min-width: 0;
  min-height: 320px;
}
.ok-detail__head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
  padding-bottom: 10px;
  border-bottom: 1px solid var(--el-border-color-lighter);
  margin-bottom: 12px;
}
/* 标题占满剩余宽度后，右侧折叠摘要默认会被挤到单字换行；窄屏时允许换行并收缩 */
.ok-detail__head > .ok-raw {
  flex-shrink: 1;
  min-width: 0;
  margin-top: 0;
}
.ok-detail__head > .ok-raw > summary {
  white-space: nowrap;
}
.ok-detail__head .ok-code {
  max-width: 100%;
  word-break: break-all;
}
.ok-tasklist__group {
  padding: 12px 12px 4px;
  font-size: 11px;
  letter-spacing: 0.06em;
  color: var(--el-text-color-regular);
  background: var(--el-fill-color-lighter);
  border-bottom: 1px solid var(--el-border-color-lighter);
}
.ok-sessline {
  display: flex;
  align-items: center;
  gap: 8px;
  margin: -4px 0 10px;
  min-width: 0;
}
.ok-sessline .ok-hint {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.ok-sessline .el-button {
  flex: none;
}
.ok-raw--events {
  margin-top: 12px;
  border-top: 1px solid var(--el-border-color-lighter);
  padding-top: 8px;
}

/* 审批台 */
.ok-approvals {
  border: 1px solid var(--el-color-warning-light-5);
  background: var(--el-color-warning-light-9);
  border-radius: var(--el-border-radius-base, 6px);
  padding: 12px;
  margin-bottom: 12px;
}
.ok-approvals__title {
  font-size: 13px;
  font-weight: 600;
  color: var(--el-color-warning);
  margin-bottom: 8px;
}
.ok-approval {
  display: flex;
  justify-content: space-between;
  align-items: center;
  gap: 12px;
  padding: 8px 0;
  border-top: 1px solid var(--el-color-warning-light-7);
}
.ok-approval:first-of-type {
  border-top: none;
}
.ok-approval__body {
  display: flex;
  align-items: baseline;
  gap: 8px;
  min-width: 0;
}
.ok-approval__kind {
  font-family: var(--font-mono, monospace);
  font-size: 12px;
  font-weight: 600;
  color: var(--el-color-warning);
  white-space: nowrap;
}
.ok-approval__detail {
  font-size: 12px;
  color: var(--el-text-color-regular);
  word-break: break-all;
}
.ok-approval__actions {
  display: flex;
  gap: 6px;
  flex: none;
}

.ok-result {
  margin-top: 12px;
  border-top: 1px solid var(--el-border-color-lighter);
  padding-top: 10px;
}
.ok-result__title {
  font-size: 13px;
  font-weight: 600;
  margin-bottom: 6px;
}
.ok-result__prose {
  white-space: pre-wrap;
  word-break: break-word;
  line-height: 1.7;
  color: var(--el-text-color-primary);
}
.ok-raw {
  margin-top: 8px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-raw summary {
  cursor: pointer;
}
.ok-raw[open] summary {
  margin-bottom: 6px;
}
.ok-install-step__instruction {
  margin: 0 0 6px;
  line-height: 1.6;
}
.ok-install-step__command {
  margin: 0;
  padding: 10px 12px;
  max-height: 180px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-word;
  background: var(--el-fill-color-light);
  border-radius: var(--el-border-radius-base, 6px);
  color: var(--el-text-color-primary);
}
.ok-result__body {
  margin: 0;
  padding: 10px;
  background: var(--el-fill-color-light);
  border-radius: var(--el-border-radius-base, 6px);
  font-family: var(--font-mono, monospace);
  font-size: 12px;
  line-height: 1.6;
  max-height: 260px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-word;
}

/* 对话框正文（壳层已换 ElDialog） */
/* 图片模式把 --el-bg-color 置成透明，弹窗若沿用页面底，背后的卡片字会叠进表单。
   浮层改用玻璃强面。单层只有 0.55/0.62，字仍透得见，故同一 token 叠三层
   （等效不透明度约 0.91–0.95）。blur 用设计档，不加大。
   控件的边框/填充在这一模式下也被抽空，在弹窗内就地补回，不影响页面上的卡片。 */
.app-layout.has-bg-image .ok-ep-dialog.el-dialog {
  background-color: var(--glass-strong-bg);
  background-image:
    linear-gradient(var(--glass-strong-bg), var(--glass-strong-bg)),
    linear-gradient(var(--glass-strong-bg), var(--glass-strong-bg));
  backdrop-filter: blur(var(--glass-blur-strong)) saturate(var(--glass-saturate-strong));
  -webkit-backdrop-filter: blur(var(--glass-blur-strong)) saturate(var(--glass-saturate-strong));
  border: var(--glass-border);
  box-shadow: var(--el-box-shadow-dark);
  --el-border-color: color-mix(in srgb, var(--el-text-color-primary) 22%, transparent);
  --el-border-color-light: color-mix(in srgb, var(--el-text-color-primary) 14%, transparent);
  --el-border-color-lighter: color-mix(in srgb, var(--el-text-color-primary) 12%, transparent);
  --el-fill-color-blank: color-mix(in srgb, var(--el-text-color-primary) 8%, transparent);
  --el-fill-color-light: color-mix(in srgb, var(--el-text-color-primary) 6%, transparent);
}
/* 登记表单自带卡片描边。图片模式下这圈主色边会悬在玻璃面上，变成第二层框。 */
.app-layout.has-bg-image .ok-ep-dialog--form .ok-formbox {
  margin: 0;
  padding: 0;
  border: 0;
  background: transparent;
  border-radius: 0;
  box-shadow: none;
}
.ok-modal__desc {
  font-size: 12px;
  line-height: 1.7;
  color: var(--el-text-color-secondary);
  margin-bottom: 14px;
}
.ok-scopes {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-bottom: 12px;
}
.ok-scope {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 13px;
  cursor: pointer;
}
.ok-scope-check {
  display: flex;
  align-items: flex-start;
  height: auto;
  margin-right: 0;
  white-space: normal;
}
.ok-ep-dialog--form .el-dialog__header {
  display: none;
}
.ok-ep-dialog--form .el-dialog__body {
  padding-top: 8px;
}
.ok-ep-dialog--models .el-dialog__body {
  max-height: min(60vh, 520px);
  overflow-y: auto;
}
.ok-scope-add {
  display: flex;
  gap: 8px;
  margin-bottom: 10px;
}
.ok-scope-current {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  margin-bottom: 16px;
}
/* 键盘焦点环：浏览器默认黑色描边在暗底上不可见；亮色下主色原值对浅底仅 2.1:1，用 dark-2 压深 */
:where(.el-button, .ok-tab, .ok-input):focus-visible {
  outline: 2px solid var(--el-color-primary-dark-2);
  outline-offset: 2px;
}
html.dark :where(.el-button, .ok-tab, .ok-input):focus-visible {
  outline-color: var(--el-color-primary);
}
</style>
