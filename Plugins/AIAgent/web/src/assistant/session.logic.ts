import type {
  AgentApproval,
  AgentCatalogAgent,
  AgentEventEnvelope,
  AgentSessionStatus,
  AgentStuck,
  AgentThreadItem,
  AgentToolCall,
  AgentToolScope,
  AgentWorkspaceItemStatus,
  AgentWorkspacePanelId,
} from './types'
import { DEFAULT_UNIVERSAL_TOOLS } from '../defaultUniversalTools'

/** /ai-agent 默认工具白名单（含 read_file：write 先读后写、读码定位依赖）。嵌入方 toolScope 只能收缩。 */
const PAGE_DEFAULT_TOOLS = ['list_files', 'read_file', 'write_file', ...DEFAULT_UNIVERSAL_TOOLS]

export const PAGE_TOOL_SCOPE: AgentToolScope = {
  allow: [...PAGE_DEFAULT_TOOLS],
  allowTools: [...PAGE_DEFAULT_TOOLS],
}

/**
 * 默认智能体：嵌入方指定名称优先（如智能终端侧栏要求默认「通用助手」），
 * 名单里没有该名称时退回清单首项（与 AiAgentView 的恢复口径一致）。
 */
export function pickDefaultAgentId(agents: AgentCatalogAgent[], name?: string): string {
  const wanted = name ? agents.find((a) => a.name === name || a.id === name) : undefined
  return (wanted ?? agents[0])?.id ?? ''
}

/** 嵌入面（如终端页签）恢复助手对话：记住的 id 仍有效则用，否则取列表首条（已按 updatedAt 降序）。 */
export function pickSurfaceSessionId(
  sessions: Array<{ id: string }>,
  rememberedId?: string | null
): string | null {
  if (!sessions.length) return null
  const remembered = (rememberedId ?? '').trim()
  if (remembered && sessions.some((s) => s.id === remembered)) return remembered
  return sessions[0]?.id ?? null
}

/** 宿主上下文附注的分隔标记（withContextNote 写入、stripContextNote 读回，两处共用同一字面量）。 */
const CONTEXT_NOTE_MARK = '\n\n[宿主上下文] '

/**
 * 嵌入场景把宿主上下文随每条消息带上去（模型侧没有别的通道拿到宿主对象 id）。
 * 展示气泡仍用用户原文，避免这段说明污染对话记录。
 */
export function withContextNote(text: string, note?: string): string {
  const body = text.trim()
  const tail = (note ?? '').trim()
  return tail ? `${body}${CONTEXT_NOTE_MARK}${tail}` : body
}

/**
 * withContextNote 的逆操作：会话历史里存的是「正文 + 附注」的整串（TaskInput 只有这一条通道），
 * 重新打开会话时要把附注摘掉，气泡只展示用户真正写的那句话。
 */
export function stripContextNote(text: string): string {
  const at = text.indexOf(CONTEXT_NOTE_MARK)
  return at < 0 ? text : text.slice(0, at).trimEnd()
}

export type ProsePart =
  | { type: 'text'; text: string }
  | { type: 'code'; language: string; content: string }

export function extractCodeFences(text: string): Array<{ language: string; content: string }> {
  const parts = splitProse(text)
  return parts
    .filter((p): p is Extract<ProsePart, { type: 'code' }> => p.type === 'code')
    .map((p) => ({ language: p.language, content: p.content }))
}

export function splitProse(text: string): ProsePart[] {
  const parts: ProsePart[] = []
  const re = new RegExp('```([^\\n`]*)\\n([\\s\\S]*?)```', 'g')
  let last = 0
  let m: RegExpExecArray | null
  while ((m = re.exec(text))) {
    if (m.index > last) parts.push({ type: 'text', text: text.slice(last, m.index) })
    const language = m[1].trim()
    const content = m[2].replace(/\n$/, '')
    if (content.trim()) parts.push({ type: 'code', language, content })
    last = m.index + m[0].length
  }
  if (last < text.length) parts.push({ type: 'text', text: text.slice(last) })
  if (!parts.length && text) parts.push({ type: 'text', text })
  return parts
}

export function asToolDetail(value: unknown): string {
  if (typeof value === 'string') return value
  if (typeof value === 'number' && Number.isFinite(value)) return String(value)
  if (value && typeof value === 'object') {
    try {
      return JSON.stringify(value, null, 2)
    } catch {
      return ''
    }
  }
  return ''
}

export function toolExpandText(tool: { detail?: string; summary?: string }): string {
  return (tool.detail || tool.summary || '').trim()
}

export function isSettledStatus(status: AgentSessionStatus): boolean {
  return (
    status === 'completed' ||
    status === 'failed' ||
    status === 'cancelled' ||
    status === 'stuck' ||
    status === 'awaiting_plan' ||
    status === 'awaiting_approval'
  )
}

export const WORKSPACE_PANEL_DEFS: Array<{
  id: Exclude<AgentWorkspacePanelId, 'catalog'>
  name: string
  description: string
  emptyStatus: string
}> = [
  { id: 'plan', name: '计划', description: '先看步骤，确认后再执行', emptyStatus: '无计划' },
  { id: 'records', name: '执行记录', description: '本轮步骤、工具结果与轮次', emptyStatus: '暂无' },
  { id: 'workflow', name: '工作流', description: '关联工作流的执行与控制', emptyStatus: '未启动' },
  { id: 'memory', name: '记忆', description: '本轮检索到的条目，可写回', emptyStatus: '暂无' },
  { id: 'design', name: '设计', description: '组件与令牌预览，默认不写库', emptyStatus: '无预览' },
  { id: 'suggest', name: '建议', description: '按最近习惯推荐下一步', emptyStatus: '暂无' },
  { id: 'project', name: '项目', description: '当前工作目录、档案与命令', emptyStatus: '未绑定' },
  { id: 'todo', name: '待办', description: '可下发给智能体的任务', emptyStatus: '暂无' },
  { id: 'skills', name: '技能', description: '本智能体已启用的技能', emptyStatus: '未启用' },
  { id: 'tools', name: '工具', description: '本轮可见的宿主与 MCP 工具', emptyStatus: '可见范围' },
  { id: 'snippets', name: '代码片段', description: '本轮产出或收藏的片段', emptyStatus: '暂无' },
]

export const ATTACH_KINDS = [
  { kind: 'skill', name: '技能' },
  { kind: 'prompt', name: '提示词' },
  { kind: 'memory', name: '记忆' },
  { kind: 'mcp', name: 'MCP' },
  { kind: 'project', name: '项目' },
  { kind: 'image', name: '图片' },
] as const

export function statusLabel(status: AgentSessionStatus): string {
  switch (status) {
    case 'idle':
      return '刚刚'
    case 'running':
      return '进行中'
    case 'planning':
      return '正在规划'
    case 'awaiting_plan':
      return '计划待确认'
    case 'awaiting_approval':
      return '待审批'
    case 'stuck':
      return '已卡住'
    case 'completed':
      return '已完成'
    case 'failed':
      return '失败'
    case 'cancelled':
      return '已取消'
    default:
      return status
  }
}

export type PrimaryKind = 'new' | 'confirm-plan' | 'approve' | 'retry'

/** 运行实况打开 /ai-agent?session= 时，把这条会话里还没决定的工具审批放进对话。 */
export function toolApprovalCards(rows: unknown, sessionId: string): AgentApproval[] {
  const list = Array.isArray(rows)
    ? rows
    : rows && typeof rows === 'object' && Array.isArray((rows as { data?: unknown }).data)
      ? (rows as { data: unknown[] }).data
      : []
  const want = sessionId.trim()
  const cards: AgentApproval[] = []
  for (const row of list) {
    if (!row || typeof row !== 'object') continue
    const rec = row as Record<string, unknown>
    const sid = String(rec.sessionId ?? '')
    if (want && sid && sid !== want) continue
    const status = String(rec.status ?? 'pending').trim().toLowerCase()
    if (status !== 'pending') continue
    const id = String(rec.id ?? '').trim()
    if (!id) continue
    const tool = String(rec.toolName ?? '').trim()
    const description = String(rec.description ?? '').trim()
    const risk = String(rec.riskLevel ?? '').trim()
    cards.push({
      id,
      summary: [tool, description].filter(Boolean).join(' · ') || '需要确认',
      risk: risk || undefined,
      action: tool || undefined,
    })
  }
  return cards
}

/**
 * 把本会话的 pending 工具审批卡并入线程（纯函数，可单测）。
 * 2026-12-08 审批内联：openSession / openToolApprovals 共用——
 * pending 卡并进线程状态；未解决项在输入框上方 ComposerAskStack 处理，线程只留已解决摘要。
 * 有任一 pending 卡时会话状态翻 awaiting_approval（运行回合确实被 Suspended 挂着）。
 */
export function applyPendingApprovalCards(state: ThreadState, cards: AgentApproval[]): ThreadState {
  if (!cards.length) return state
  const s: ThreadState = { ...state, items: state.items.slice() }
  for (const approval of cards) {
    if (s.items.some((it) => it.kind === 'approval' && it.id === approval.id)) continue
    s.items.push({ kind: 'approval', id: approval.id, approval })
    s.approval = approval
    s.status = 'awaiting_approval'
  }
  return s
}

export function primaryKind(input: {
  status: AgentSessionStatus
  hasPlan: boolean
  approvalPending: boolean
}): PrimaryKind {
  if (input.approvalPending || input.status === 'awaiting_approval') return 'approve'
  if (input.hasPlan && input.status === 'awaiting_plan') return 'confirm-plan'
  if (input.status === 'failed') return 'retry'
  return 'new'
}

export function defaultCatalog(): AgentWorkspaceItemStatus[] {
  return WORKSPACE_PANEL_DEFS.map((d) => ({
    id: d.id,
    name: d.name,
    description: d.description,
    statusText: d.emptyStatus,
    tone: 'default',
  }))
}

export function mergeCatalog(
  current: AgentWorkspaceItemStatus[],
  incoming: AgentWorkspaceItemStatus[] | undefined
): AgentWorkspaceItemStatus[] {
  const base = current.length ? current : defaultCatalog()
  if (!incoming?.length) return base
  const map = new Map(incoming.map((i) => [i.id, i]))
  return base.map((item) => {
    const next = map.get(item.id)
    return next ? { ...item, ...next } : item
  })
}

export interface ThreadState {
  items: AgentThreadItem[]
  lastSeq: number
  status: AgentSessionStatus
  runId: string | null
  plan: { goal?: string; note?: string; steps?: Array<{ id?: string; title: string; detail?: string; status?: string }>; constraints?: string[] } | null
  approval: AgentApproval | null
  stuck: AgentStuck | null
  catalog: AgentWorkspaceItemStatus[]
  autoOpenPanel: Exclude<AgentWorkspacePanelId, 'catalog'> | null
}

export function emptyThreadState(status: AgentSessionStatus = 'idle'): ThreadState {
  return {
    items: [],
    lastSeq: 0,
    status,
    runId: null,
    plan: null,
    approval: null,
    stuck: null,
    catalog: defaultCatalog(),
    autoOpenPanel: null,
  }
}

function str(v: unknown, fallback = ''): string {
  return typeof v === 'string' ? v : fallback
}

function sealOpenText(items: AgentThreadItem[]) {
  const last = items[items.length - 1]
  if (last?.kind === 'assistant' && last.streaming !== false) {
    items[items.length - 1] = { ...last, streaming: false }
  }
}

/** 文字只接在末尾还开着的那段上。工具或别的条目已经插进来之后，下一段文字另起一条。 */
function appendTextDelta(items: AgentThreadItem[], chunk: string, seq: number, messageId: string): AgentThreadItem[] {
  if (!chunk) return items
  const next = items.slice()
  const last = next[next.length - 1]
  if (last?.kind === 'assistant' && last.streaming !== false) {
    next[next.length - 1] = { ...last, text: last.text + chunk, streaming: true }
    return next
  }
  const used = next.some((it) => it.kind === 'assistant' && it.id === messageId)
  const id = messageId && !used ? messageId : `${messageId || 'asst'}#${seq}`
  next.push({ kind: 'assistant', id, text: chunk, streaming: true })
  return next
}

/** 思考增量只接在末尾还开着的那条思考上；没有就新开一条（与 appendTextDelta 同语义）。 */
function appendThinkingDelta(items: AgentThreadItem[], chunk: string, seq: number, thinkingId: string): AgentThreadItem[] {
  if (!chunk) return items
  const next = items.slice()
  const last = next[next.length - 1]
  if (last?.kind === 'thinking' && !last.thinking.done) {
    next[next.length - 1] = { ...last, thinking: { ...last.thinking, text: last.thinking.text + chunk } }
    return next
  }
  const id = thinkingId || `think-${seq}`
  next.push({ kind: 'thinking', id, thinking: { text: chunk, done: false } })
  return next
}

/** 收束末尾开着的那条思考（done + 耗时可选）。 */
function finishThinking(
  items: AgentThreadItem[],
  seq: number,
  thinkingId: string,
  text: string,
  durationMs?: number
): AgentThreadItem[] {
  const next = items.slice()
  const last = next[next.length - 1]
  if (last?.kind === 'thinking' && !last.thinking.done) {
    next[next.length - 1] = {
      ...last,
      thinking: {
        ...last.thinking,
        text: text ? last.thinking.text + text : last.thinking.text,
        done: true,
        durationMs: durationMs ?? last.thinking.durationMs,
      },
    }
    return next
  }
  // 未见增量直接收到完成事件：单独成条（冷恢复/丢帧兜底）
  if (text) next.push({ kind: 'thinking', id: thinkingId || `think-${seq}`, thinking: { text, done: true, durationMs } })
  return next
}

/** 长回复折叠阈值：超过任一即默认折叠（行数优先，字符兜底）。流式中的消息不折。 */
export const LONG_REPLY_MAX_LINES = 24
export const LONG_REPLY_MAX_CHARS = 1200

export function splitLines(text: string): string[] {
  return text.split('\n')
}

export function isLongReply(text: string): boolean {
  return splitLines(text).length > LONG_REPLY_MAX_LINES || text.length > LONG_REPLY_MAX_CHARS
}

/** 折叠态预览：取前 N 行，保证不把折叠提示顶成正文主体。 */
export function replyPreview(text: string, maxLines = LONG_REPLY_MAX_LINES): string {
  const lines = splitLines(text)
  return lines.length <= maxLines ? text : lines.slice(0, maxLines).join('\n')
}

/** 收束末尾还开着的那段。已有正文时，完成事件里的整段全文不再盖回去。没有增量时，完成文本单独成段。 */
function finishText(items: AgentThreadItem[], text: string, seq: number, messageId: string): AgentThreadItem[] {
  const next = items.slice()
  const last = next[next.length - 1]
  if (last?.kind === 'assistant' && last.streaming !== false) {
    next[next.length - 1] = { ...last, streaming: false }
    return next
  }
  if (next.some((it) => it.kind === 'assistant')) return next
  if (!text) return next
  next.push({ kind: 'assistant', id: messageId || `asst-${seq}`, text, streaming: false })
  return next
}

/**
 * plan.proposed 的线上形状：后端 DTO 同时给 name/objective 与 title/detail。
 * 卡片只读 title/detail，这里把两套名字收成一套，缺一边时用另一边。
 */
export function planFromWire(payload: Record<string, unknown>): NonNullable<ThreadState['plan']> {
  const steps = Array.isArray(payload.steps)
    ? payload.steps.map((raw) => {
        const step = raw && typeof raw === 'object' ? (raw as Record<string, unknown>) : {}
        const title = str(step.title) || str(step.name)
        const detail = str(step.detail) || str(step.objective)
        const id = str(step.id)
        const status = str(step.status)
        return {
          id: id || undefined,
          title,
          detail: detail || undefined,
          status: status || undefined,
        }
      })
    : []
  const goal = str(payload.goal)
  const note = str(payload.note)
  return {
    goal: goal || undefined,
    note: note || undefined,
    steps,
    constraints: Array.isArray(payload.constraints)
      ? payload.constraints.filter((item): item is string => typeof item === 'string')
      : undefined,
  }
}

/** 收起输入框上方卡住卡：介入成功 / 会话恢复运行后调用。 */
export function resolveActiveStuckState(
  state: ThreadState,
  outcome: NonNullable<AgentStuck['outcome']>,
): ThreadState {
  const hasOpen =
    !!state.stuck || state.items.some((it) => it.kind === 'stuck' && !it.stuck.resolved)
  if (!hasOpen) return state
  return {
    ...state,
    stuck: null,
    items: state.items.map((it) =>
      it.kind === 'stuck' && !it.stuck.resolved
        ? { ...it, stuck: { ...it.stuck, resolved: true, outcome } }
        : it
    ),
  }
}

export function applyEvent(state: ThreadState, ev: AgentEventEnvelope): ThreadState {
  const s: ThreadState = {
    ...state,
    items: state.items.slice(),
    catalog: state.catalog.slice(),
    lastSeq: ev.seq > state.lastSeq ? ev.seq : state.lastSeq,
    autoOpenPanel: null,
  }
  if (ev.runId) s.runId = ev.runId
  const p = ev.payload ?? {}

  switch (ev.type) {
    case 'session.status': {
      const status = str(p.status) as AgentSessionStatus
      const prev = state.status
      if (status) s.status = status
      if (status === 'planning') s.autoOpenPanel = 'plan'
      const action = str(p.action)
      if (
        status === 'running' &&
        (prev === 'stuck' || prev === 'awaiting_approval' || s.stuck)
      ) {
        const outcome =
          action === 'skip' ? 'skipped' : action === 'continue' ? 'continued' : 'continued'
        return { ...resolveActiveStuckState(s, outcome), autoOpenPanel: s.autoOpenPanel }
      }
      break
    }
    case 'message.delta': {
      const id = str(p.messageId, str(p.id, `asst-${ev.seq}`))
      s.items = appendTextDelta(s.items, str(p.text, str(p.delta)), ev.seq, id)
      if (s.status === 'idle') s.status = 'running'
      break
    }
    case 'message.completed': {
      const id = str(p.messageId, str(p.id, `asst-${ev.seq}`))
      s.items = finishText(s.items, str(p.text), ev.seq, id)
      break
    }
    case 'thinking.delta': {
      // 思考增量（后端 TurnFrame 暂无思考帧，事件为预留契约；后端接入后前端零改动生效）
      const id = str(p.thinkingId, str(p.id, `think-${ev.seq}`))
      s.items = appendThinkingDelta(s.items, str(p.text, str(p.delta)), ev.seq, id)
      sealOpenText(s.items)
      break
    }
    case 'thinking.completed': {
      const id = str(p.thinkingId, str(p.id, `think-${ev.seq}`))
      const dur = typeof p.durationMs === 'number' ? p.durationMs : undefined
      s.items = finishThinking(s.items, ev.seq, id, str(p.text), dur)
      break
    }
    case 'tool.started':
    case 'tool.completed': {
      const id = str(p.toolCallId, str(p.id, `tool-${ev.seq}`))
      const tool: AgentToolCall = {
        id,
        name: str(p.name, '工具'),
        summary: str(p.summary, ev.type === 'tool.completed' ? '已完成' : '进行中'),
        detail: asToolDetail(p.detail) || asToolDetail(p.result) || asToolDetail(p.output) || undefined,
        status: ev.type === 'tool.completed' ? (str(p.status) === 'failed' ? 'failed' : 'done') : 'running',
      }
      const idx = s.items.findIndex((it) => it.kind === 'tool' && it.id === id)
      if (idx >= 0 && s.items[idx].kind === 'tool' && !tool.detail && s.items[idx].tool.detail) {
        tool.detail = s.items[idx].tool.detail
      }
      const item: AgentThreadItem = { kind: 'tool', id, tool }
      if (idx >= 0) s.items[idx] = item
      else {
        sealOpenText(s.items)
        s.items.push(item)
      }
      break
    }
    case 'plan.proposed':
    case 'plan.updated': {
      s.plan = planFromWire(p)
      if (ev.type === 'plan.proposed') {
        s.status = 'awaiting_plan'
        s.autoOpenPanel = 'plan'
      }
      break
    }
    case 'step.started':
    case 'step.progress':
    case 'step.completed':
    case 'step.failed': {
      if (s.plan?.steps && p.stepId) {
        s.plan = {
          ...s.plan,
          steps: s.plan.steps.map((st) =>
            st.id === p.stepId || st.title === p.title
              ? { ...st, status: ev.type === 'step.failed' ? 'failed' : ev.type === 'step.completed' ? 'done' : 'running' }
              : st
          ),
        }
      }
      if (ev.type === 'step.started' && (s.stuck || s.status === 'stuck')) {
        return { ...resolveActiveStuckState(s, 'continued'), autoOpenPanel: s.autoOpenPanel }
      }
      if (ev.type !== 'step.failed' && s.status !== 'awaiting_approval' && s.status !== 'stuck') {
        s.status = 'running'
      }
      break
    }
    case 'approval.required': {
      if (s.status === 'cancelled') break
      const approval: AgentApproval = {
        id: str(p.approvalId, str(p.id, `appr-${ev.seq}`)),
        summary: str(p.summary, str(p.action, '需要确认')),
        risk: str(p.risk) || undefined,
        action: str(p.action) || undefined,
      }
      s.approval = approval
      s.status = 'awaiting_approval'
      sealOpenText(s.items)
      s.items.push({ kind: 'approval', id: approval.id, approval })
      break
    }
    case 'approval.resolved': {
      const id = str(p.approvalId, str(p.id, s.approval?.id ?? ''))
      const approved = Boolean(p.approved)
      if (s.approval && s.approval.id === id) {
        s.approval = { ...s.approval, resolved: true, approved }
      }
      s.items = s.items.map((it) =>
        it.kind === 'approval' && it.id === id
          ? { ...it, approval: { ...it.approval, resolved: true, approved } }
          : it
      )
      if (s.status === 'awaiting_approval') s.status = approved ? 'running' : s.status
      if (approved && (s.stuck || s.status === 'stuck')) {
        return { ...resolveActiveStuckState(s, 'continued'), autoOpenPanel: s.autoOpenPanel }
      }
      break
    }
    case 'run.stuck': {
      if (s.status === 'cancelled') break
      const stuck: AgentStuck = {
        runId: ev.runId ?? str(p.runId),
        reason: str(p.reason, '无法继续'),
        allowedActions: Array.isArray(p.allowedActions)
          ? (p.allowedActions as AgentStuck['allowedActions'])
          : ['continue', 'skip', 'cancel'],
        stepId: str(p.stepId) || undefined,
      }
      s.stuck = stuck
      s.status = 'stuck'
      sealOpenText(s.items)
      s.items.push({ kind: 'stuck', id: `stuck-${ev.seq}`, stuck })
      s.autoOpenPanel = 'records'
      break
    }
    case 'run.failed':
      if (s.status === 'cancelled') break
      s.status = 'failed'
      break
    case 'run.completed':
      if (s.status === 'cancelled') break
      s.status = 'completed'
      s.stuck = null
      break
    case 'run.cancelled':
      s.status = 'cancelled'
      s.stuck = null
      s.items = s.items.map((it) =>
        it.kind === 'stuck'
          ? { ...it, stuck: { ...it.stuck, resolved: true, outcome: 'cancelled' } }
          : it
      )
      break
    case 'workspace.updated': {
      const items = Array.isArray(p.items) ? (p.items as AgentWorkspaceItemStatus[]) : undefined
      s.catalog = mergeCatalog(s.catalog, items)
      break
    }
    default:
      break
  }
  return s
}

export const MODE_LABEL: Record<'open' | 'planned', string> = {
  open: '开放任务',
  planned: '计划任务',
}

function queryValue(query: Record<string, unknown>, key: string): string {
  const value = query[key]
  const raw = Array.isArray(value) ? value[0] : value
  return raw == null ? '' : String(raw).trim()
}

/** 智能体页深链。主参数 id 打开对话，planId 打开计划 Run，agent 指定角色（id 或名称）。旧名 session、runId、agentId 仍接受。 */
export function agentFocusFromQuery(query: Record<string, unknown>): { sessionId: string; planId: string; agent: string } {
  return {
    sessionId: queryValue(query, 'id') || queryValue(query, 'session'),
    planId: queryValue(query, 'planId') || queryValue(query, 'runId'),
    agent: queryValue(query, 'agent') || queryValue(query, 'agentId'),
  }
}

/**
 * 活动会话写回 URL（persist 卡 AC6）：保留全部既有 query（layout/planId/runId…），
 * 覆盖 id；sessionId 为空（新会话未落库/清空）时移除 id，回到无深链状态。
 */
export function agentRouteQuery(query: Record<string, unknown>, sessionId: string | null): Record<string, unknown> {
  const next: Record<string, unknown> = { ...query }
  if (sessionId) next.id = sessionId
  else delete next.id
  return next
}

/* ------------------------------------------------------------------ */
/* 项目面板（右侧「项目」）：下拉选项解析 + 锁定判定（纯函数，可单测）    */
/* ------------------------------------------------------------------ */

/** 项目面板下拉选项（来自后端 project 面板 detail.projects）。 */
export interface ProjectPanelOption {
  root: string
  name?: string
  id?: number
  type?: string
  description?: string
}

/** 从后端 project 面板 detail 解析项目清单（含大写/小写字段兼容）。 */
export function parseProjectOptions(detail: Record<string, unknown> | null): ProjectPanelOption[] {
  const list = detail?.projects
  if (!Array.isArray(list)) return []
  return (list as Array<Record<string, unknown>>)
    .map((p) => ({
      root: String(p.root ?? p.Root ?? ''),
      name: String(p.name ?? p.Name ?? ''),
      id: typeof p.id === 'number' ? p.id : undefined,
      type: String(p.type ?? p.Type ?? ''),
      description: String(p.description ?? p.Description ?? ''),
    }))
    .filter((p) => !!p.root)
}

/** 从后端 project 面板 detail.context 读取当前绑定根（未绑定为空）。 */
export function projectBoundRoot(detail: Record<string, unknown> | null): string {
  const ctx = (detail?.context ?? null) as Record<string, unknown> | null
  if (!ctx) return ''
  return String(ctx.cwd ?? ctx.Cwd ?? '')
}

/** 路径归一（下拉匹配用）：去尾分隔符 + 小写（与宿主 HostProjectRegistry 同语义）。 */
export function normalizeProjectRoot(root: string): string {
  return root.trim().replace(/[\\/]+$/, '').toLowerCase()
}

/**
 * 是否「已绑定登记项目」：cwd 命中 projects 清单才算（大小写不敏感、容忍尾分隔符差异）。
 * 终端嵌入会话的 context.cwd 是终端工作目录（不在清单内时），视为未绑定，
 * 下拉保持可选；用户从下拉选过项目 → cwd 与某条登记 Root 一致 → 锁定。
 */
export function isProjectBound(detail: Record<string, unknown> | null): boolean {
  const cwd = projectBoundRoot(detail)
  if (!cwd) return false
  const target = normalizeProjectRoot(cwd)
  return parseProjectOptions(detail).some((p) => normalizeProjectRoot(p.root) === target)
}

/**
 * 解析宿主共享项目清单响应（GET /api/projects）。
 * 响应是裸对象 { success, total, projects }（Sems ProjectsController，非标准信封），
 * 但个别场景可能拿到数组或信封 data，统一归一成 ProjectPanelOption[]。
 */
export function parseHostProjectsResponse(raw: unknown): ProjectPanelOption[] {
  const list = Array.isArray(raw)
    ? raw
    : raw && typeof raw === 'object' && Array.isArray((raw as { projects?: unknown }).projects)
      ? (raw as { projects: unknown[] }).projects
      : []
  return list
    .map((p) => {
      const rec = (p ?? {}) as Record<string, unknown>
      return {
        root: String(rec.root ?? rec.Root ?? ''),
        name: String(rec.name ?? rec.Name ?? ''),
        id: typeof rec.id === 'number' ? rec.id : undefined,
        type: String(rec.type ?? rec.Type ?? ''),
        description: String(rec.description ?? rec.Description ?? ''),
      }
    })
    .filter((p) => !!p.root)
}

/**
 * 无会话时的项目面板 detail：宿主共享清单直接作下拉选项（会话级端点此时不可达，
 * 不发请求也拿不到清单——2026-12-06 实测网络面板零请求、下拉空白）。
 */
export function noSessionProjectDetail(
  projects: ProjectPanelOption[],
  loadFailed: boolean
): Record<string, unknown> {
  return { panel: 'project', projects, projectsLoadFailed: loadFailed }
}
