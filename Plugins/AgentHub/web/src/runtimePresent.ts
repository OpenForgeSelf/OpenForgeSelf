/**
 * 把 OAR 的 models / installPlan / install 结果收成界面能直接用的结构。
 * 页面不铺原始 JSON。
 */

export interface ModelChoice {
  id: string
  label: string
  isDefault: boolean
  disabled: boolean
}

export interface ModelMenu {
  status: 'ok' | 'empty' | 'unauthenticated' | 'unsupported' | 'invalid'
  models: ModelChoice[]
  message: string
  detail?: string
}

export interface InstallStep {
  instruction: string
  command: string
}

export interface InstallPreview {
  /** 插件可以代为执行（kind=plan）。 */
  canRun: boolean
  headline: string
  steps: InstallStep[]
  source: string
  detail?: string
}

export interface InstallOutcome {
  level: 'ok' | 'err'
  text: string
}

const UNSUPPORTED_REASON: Record<string, string> = {
  platform: '当前系统不能由插件自动安装，请按厂商说明自行安装。',
  requires_privileges: '安装需要更高权限，插件不会代为执行。',
  requires_gui: '安装需要图形界面，插件不会代为执行。',
  missing_tool: '本机缺少安装所需的工具。',
  location_unknown: '还不知道要装到哪里。',
  configuration: '当前配置不允许自动安装。',
  bundled: '这是内置运行时，不需要单独安装。',
  line_required: '这个 Agent 有多个版本线，需要先选定再安装。',
  unknown_line: '不认识所请求的版本线。',
}

function asRecord(value: unknown): Record<string, unknown> | null {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return null
  return value as Record<string, unknown>
}

function parseJson(raw?: string | null): unknown {
  if (!raw || !raw.trim()) return null
  try {
    return JSON.parse(raw) as unknown
  } catch {
    return null
  }
}

/** Worker 把业务对象包在 plan / result 下，页面两种都认。 */
function unwrap(raw: unknown, key: 'plan' | 'result'): Record<string, unknown> | null {
  const root = asRecord(raw)
  if (!root) return null
  const inner = asRecord(root[key])
  if (inner) return inner
  if (typeof root.kind === 'string') return root
  return null
}

function modelLabel(entry: Record<string, unknown>): string {
  const id = typeof entry.id === 'string' ? entry.id : ''
  const display = typeof entry.displayName === 'string' ? entry.displayName.trim() : ''
  const provider = asRecord(entry.provider)
  const providerName = typeof provider?.displayName === 'string'
    ? provider.displayName
    : typeof provider?.id === 'string'
      ? provider.id
      : ''
  const name = display || id
  const suffix = entry.default === true ? '（默认）' : ''
  const prefix = providerName ? `${providerName} · ` : ''
  return `${prefix}${name}${suffix}` || id
}

export function modelFailure(detail: string): { message: string; detail: string } {
  const text = detail.trim()
  if (!text) return { message: '模型列表读取失败，请重试。', detail: '' }
  if (/unknown arguments|unsupported control|list_models|not supported/i.test(text))
    return { message: '当前 Agent 版本不支持读取模型列表。', detail: text }
  if (/login|log in|unauthenticated|authentication|401/i.test(text))
    return { message: '这个 Agent 还没登录，登录后才能读取模型。', detail: text }
  if (text.length <= 60 && !text.includes('\n') && /[\u3400-\u9fff]/.test(text))
    return { message: text, detail: text }
  return { message: '模型列表读取失败，请展开详情后重试。', detail: text }
}

export function parseModelMenu(payloadJson?: string | null): ModelMenu {
  const body = unwrap(parseJson(payloadJson), 'result')
  if (!body) {
    return { status: 'invalid', models: [], message: '没有读到模型列表。' }
  }
  const kind = typeof body.kind === 'string' ? body.kind : ''
  if (kind === 'unauthenticated') {
    const detail = typeof body.detail === 'string' ? body.detail : ''
    const failure = modelFailure(detail || '这个 Agent 还没登录，登录后才能列出模型。')
    return { status: 'unauthenticated', models: [], ...failure }
  }
  if (kind === 'unsupported') {
    const reason = typeof body.reason === 'string' ? body.reason : ''
    const detail = typeof body.detail === 'string' ? body.detail : ''
    const failure = modelFailure(detail || reason || '当前不提供模型列表。')
    return { status: 'unsupported', models: [], ...failure }
  }
  if (kind !== 'ok' || !Array.isArray(body.models)) {
    const detail = typeof body.message === 'string'
      ? body.message
      : typeof body.error === 'string' ? body.error : ''
    return { status: 'invalid', models: [], ...modelFailure(detail || '模型列表的格式无法识别。') }
  }
  const models: ModelChoice[] = []
  for (const item of body.models) {
    const entry = asRecord(item)
    if (!entry || typeof entry.id !== 'string' || !entry.id) continue
    const disabled = asRecord(entry.disabled)
    models.push({
      id: entry.id,
      label: modelLabel(entry),
      isDefault: entry.default === true,
      disabled: disabled != null,
    })
  }
  if (!models.length) {
    return { status: 'empty', models: [], message: '已安装，但当前没有可选模型。' }
  }
  return { status: 'ok', models, message: '' }
}

export function isInstalledRuntime(runtime: {
  available?: boolean
  installationKind?: string
  installationVia?: string
  unavailableReason?: string
}): boolean {
  return runtime.available === true
    && (runtime.installationVia || '').toLowerCase() === 'executable'
}

export function installBadge(runtime: {
  available?: boolean
  installationKind?: string
  installationVia?: string
  unavailableReason?: string
}): { label: string; cls: string } {
  const kind = (runtime.installationKind || '').toLowerCase()
  const via = (runtime.installationVia || '').toLowerCase()
  const reason = (runtime.unavailableReason || '').toLowerCase()
  if (via === 'bundled') return { label: '随插件内置', cls: 'ok-badge--idle' }
  if (kind === 'not_found' || reason.includes('not_found')) return { label: '未安装', cls: 'ok-badge--idle' }
  if (kind === 'unsupported' || reason.includes('unsupported')) return { label: '当前版本不支持', cls: 'ok-badge--idle' }
  if (isInstalledRuntime(runtime)) return { label: '已安装', cls: 'ok-badge--ok' }
  return { label: '待确认', cls: 'ok-badge--idle' }
}

function cleanText(value: string): string {
  const text = value.trim()
  const suspicious = text.match(/\?{3,}|\uFFFD/g)?.length ?? 0
  if (!text || suspicious > 0 || suspicious / Math.max(text.length, 1) > 0.1)
    return '这条内容无法正常显示。'
  return text
}

function textField(row: Record<string, unknown>, keys: string[]): string {
  for (const key of keys) {
    const value = row[key]
    if (typeof value === 'string' && value.trim()) return cleanText(value)
  }
  return ''
}

function readableRecord(payload?: string | null, type = ''): string {
  const raw = payload?.trim() ?? ''
  if (!raw) return ''
  if (/^[\[{]/.test(raw) && /[\r\n]/.test(raw)) {
    const lines = raw.split(/\r?\n/).filter((line) => line.trim())
    const parsed = lines.map((line) => ({ line, value: parseJson(line) }))
    const complete = parsed.filter((entry) => entry.value != null)
    if (lines.length > 1 && complete.length > 0) {
      return complete
        .map(({ line, value }) => {
          const row = asRecord(value)
          const event = asRecord(row?.event) ?? row
          const kind = typeof event?.kind === 'string' ? event.kind.toLowerCase() : ''
          if (!type && ['reasoning', 'thought', 'thinking'].includes(kind)) return ''
          return readableRecord(line, type)
        })
        .filter((text) => text && text !== '这条记录没有可读正文。')
        .join('\n')
    }
  }
  if (type === 'Exit') {
    try {
      const row = asRecord(JSON.parse(raw))
      const code = row?.exitCode
      return typeof code === 'number' ? `退出码 ${code}` : '进程已退出'
    } catch { return '进程已退出' }
  }
  let value: unknown
  try { value = JSON.parse(raw) as unknown }
  catch {
    return /^[\[{]/.test(raw) ? '这条记录的原文已损坏，无法完整读取。' : cleanText(raw)
  }
  const visit = (node: unknown, depth = 0): string => {
    if (depth > 5) return ''
    if (Array.isArray(node)) return node.map((item) => visit(item, depth + 1)).filter(Boolean).join('\n')
    const row = asRecord(node)
    if (!row) return cleanText(typeof node === 'string' ? node : '')
    const event = asRecord(row.event) ?? row
    if (row.truncated === true && typeof row.text === 'string')
      return '这条回复已超长截断，仅保留了开头，完整原文未保存。'
    const wrappedText = typeof row.text === 'string' ? row.text.trim() : ''
    if (wrappedText && /^[\[{]/.test(wrappedText)) {
      const wrapped = asRecord(parseJson(wrappedText))
      if (wrapped?.event || wrapped?.kind) return visit(wrapped, depth + 1)
    }
    const outcome = asRecord(event.outcome)
    if (outcome?.kind === 'failed') {
      const reason = [
        typeof outcome.failure === 'string' ? outcome.failure : '',
        typeof outcome.reason === 'string' ? outcome.reason : '',
      ].filter(Boolean).join(' ')
      const status = typeof outcome.status === 'number' ? outcome.status : null
      if (/billing|quota|payment|credit/i.test(reason))
        return `Agent 执行失败：计费或额度出现问题${status ? `（HTTP ${status}）` : ''}。`
      if (/cancel|abort/i.test(reason)) return 'Agent 执行已取消。'
      if (/timeout|timed out/i.test(reason)) return 'Agent 执行超时。'
      if (/internal error/i.test(reason)) return 'Agent 执行失败：内部错误。'
      return `Agent 执行失败${status ? `（HTTP ${status}）` : ''}。`
    }
    const recordKind = textField(event, ['kind', 'type'])
    if (['reasoning', 'thought', 'thinking'].includes(recordKind.toLowerCase())) return ''
    const runtimeId = textField(row, ['runtimeId'])
    const model = textField(row, ['model'])
    if ((recordKind === 'session.open' || type === 'session.open') && runtimeId) {
      return `已打开运行时 ${runtimeId}${model ? `，模型 ${model}` : ''}`
    }
    const keys = type === 'ToolCall'
      ? ['tool', 'command', 'name', 'text', 'message', 'detail']
      : type === 'Error'
        ? ['message', 'detail', 'reason', 'text']
        : ['text', 'message', 'content', 'detail', 'reason', 'command', 'path', 'name', 'output', 'outputDelta']
    const direct = textField(row, keys)
    if (direct) return direct
    for (const key of ['event', 'payload', 'result', 'data', 'message', 'content', 'output', 'outputDelta']) {
      if (row[key] != null && typeof row[key] !== 'string') {
        const nested = visit(row[key], depth + 1)
        if (nested) return nested
      }
    }
    const tool = textField(row, ['tool', 'name'])
    if (tool) return `工具：${tool}`
    return ''
  }
  return visit(value)
}

export function taskEventPayload(event: { payload?: string | null; payloadJson?: string | null }): string | undefined {
  return event.payloadJson ?? event.payload ?? undefined
}

export function readablePayload(payload?: string | null, type = ''): string {
  return readableRecord(payload, type)
}

export function readableTaskReply(
  resultText?: string | null,
  events: ReadonlyArray<{ type?: string; payload?: string | null; payloadJson?: string | null }> = [],
): string {
  const result = readablePayload(resultText)
  if (result) return result
  let reply = ''
  for (const event of events) {
    if (event.type !== 'Text' && event.type !== 'Output') continue
    const payload = taskEventPayload(event)
    const text = readablePayload(payload, event.type)
    if (!text) continue
    if (!reply) reply = text
    else reply += isTextDelta(payload) ? text : `\n${text}`
  }
  return reply
}

export function isTextDelta(payload?: string | null): boolean {
  let value = parseJson(payload)
  for (let depth = 0; depth < 3 && value != null; depth++) {
    const row = asRecord(value)
    if (!row) return false
    const wrapped = asRecord(parseJson(typeof row.text === 'string' ? row.text : null))
    if (wrapped) {
      value = wrapped
      continue
    }
    if (!row.event && typeof row.text === 'string' && Object.keys(row).length === 1) return true
    const event = asRecord(row.event) ?? row
    return typeof event.kind === 'string' && event.kind.toLowerCase() === 'text_delta'
  }
  return false
}

export function hasReadablePayload(payload?: string | null, type = ''): boolean {
  const text = readablePayload(payload, type)
  return !!text
}

const FINAL_TASK_STATUSES = ['Succeeded', 'Failed', 'Cancelled', 'Timeout', 'Interrupted']

export function isFinalTaskStatus(status?: string | null): boolean {
  return !!status && FINAL_TASK_STATUSES.includes(status)
}

/** 事件流是实时的、任务列表有轮询间隔：收到事件即说明 Worker 已开工，纠正列表里滞后的「排队中」。 */
export function advanceTaskStatus(current?: string | null): 'Running' | null {
  return current === 'Queued' ? 'Running' : null
}

/** 事件流续读水位：后端游标为「不含」（Seq > fromSeq），必须传最后一条序号本身，+1 会漏事件。 */
export function resumeAfterSeq(items: ReadonlyArray<{ seq: number }>): number {
  const last = items[items.length - 1]
  return last ? last.seq : 0
}

/** 会话 Record 续读水位：同上，游标为「不含」（AgentHubSequence > after）。 */
export function resumeAfterSequence(items: ReadonlyArray<{ agentHubSequence?: number }>): number {
  const last = items[items.length - 1]
  return last ? (last.agentHubSequence ?? 0) : 0
}

export function taskTitle(prompt?: string): string {
  const text = cleanText(prompt ?? '').replace(/\s+/g, ' ')
  if (!text || text.startsWith('这条内容')) return '无法显示的任务内容'
  return text.length > 52 ? `${text.slice(0, 52)}…` : text
}

function installStep(step: unknown): InstallStep {
  const row = asRecord(step)
  const display = row ? textField(row, ['display', 'instruction', 'description']) : ''
  const command = row && Array.isArray(row.command) ? row.command.map(String).join(' ') : ''
  return {
    instruction: display && display !== command ? display : command ? '运行下面的安装命令' : '查看安装说明',
    command: command || display,
  }
}

function manualInstallSteps(detail: string): InstallStep[] {
  const command = detail.match(/\b(?:irm|iwr|curl|wget|npm|pnpm|yarn|bun|pipx?|winget|choco|brew)\b[^\r\n]*/i)?.[0]?.trim()
  if (!command) return []
  return [{
    instruction: /PowerShell/i.test(detail)
      ? '可在 PowerShell 中手动运行下面的命令。'
      : '可在终端中手动运行下面的命令。',
    command,
  }]
}

export function parseInstallPreview(planJson?: string | null): InstallPreview {
  const plan = unwrap(parseJson(planJson), 'plan')
  if (!plan) {
    return {
      canRun: false,
      headline: '没有拿到安装计划，没有改动本机。',
      steps: [],
      source: '',
    }
  }
  const source = typeof plan.source === 'string' ? plan.source : ''
  if (plan.kind === 'plan' && Array.isArray(plan.steps)) {
    const steps = plan.steps.map(installStep).filter((step) => step.command)
    return {
      canRun: steps.length > 0,
      headline: steps.length
        ? 'OAR 适配器已随插件内置。确认后将联网执行下面的命令，安装这个 Agent 本身。'
        : '安装计划里没有可执行的命令。',
      steps,
      source,
    }
  }
  const reason = typeof plan.reason === 'string' ? plan.reason : ''
  const detail = typeof plan.detail === 'string' ? plan.detail.trim() : ''
  const manual = Array.isArray(plan.steps)
    ? plan.steps.map(installStep).filter((step) => step.command).map((step) => ({
      ...step,
      instruction: step.instruction === step.command
        || step.instruction === '运行下面的安装命令'
        || step.instruction === '查看安装说明'
        ? (UNSUPPORTED_REASON[reason] || '按下面的说明自行安装')
        : step.instruction,
    }))
    : manualInstallSteps(detail)
  return {
    canRun: false,
    headline: UNSUPPORTED_REASON[reason] || '插件不能自动安装这一项，请按厂商说明手动安装。',
    steps: manual,
    source,
    detail: detail.replace(/\b(?:irm|iwr|curl|wget|npm|pnpm|yarn|bun|pipx?|winget|choco|brew)\b[^\r\n]*/i, '').trim() || undefined,
  }
}

export function parseInstallOutcome(resultJson?: string | null): InstallOutcome {
  const result = unwrap(parseJson(resultJson), 'result')
  if (!result) {
    return { level: 'err', text: '安装结束，但没有可读的结果。请再检查一次本机状态。' }
  }
  const kind = typeof result.kind === 'string' ? result.kind : ''
  if (kind === 'installed') {
    return { level: 'ok', text: '已经安装好。可以在这一行选择模型。' }
  }
  if (kind === 'already_installed') {
    return { level: 'ok', text: '本机已经有这一份，没有重复安装。' }
  }
  if (kind === 'failed') {
    const code = result.exitCode
    const codeText = typeof code === 'number' ? `（退出码 ${code}）` : ''
    return { level: 'err', text: `安装没有成功${codeText}。本机状态未改变为已安装。` }
  }
  if (kind === 'unsupported') {
    const detail = typeof result.detail === 'string' ? result.detail.trim() : ''
    const reason = typeof result.reason === 'string' ? result.reason : ''
    return {
      level: 'err',
      text: detail || UNSUPPORTED_REASON[reason] || '插件没有执行安装。',
    }
  }
  return { level: 'err', text: '安装结果无法识别。请再检查一次本机状态。' }
}
