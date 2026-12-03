import type { SessionRecordDto, TaskEventDto } from './http'
import { isTextDelta, readablePayload, taskEventPayload } from './runtimePresent'

/** 对话块：界面只消费这几种语义，不再出现 seq / 原始 JSON。 */
export type ConversationKind = 'text' | 'thought' | 'tool' | 'perm' | 'error' | 'exit' | 'note'

export interface ConversationBlock {
  key: string
  kind: ConversationKind
  label: string
  text: string
  detail?: string
  time?: string
  count: number
  code?: number | null
}

type SourceItem = Pick<
  TaskEventDto,
  'type' | 'payload' | 'payloadJson' | 'timestamp' | 'seq'
> & Pick<SessionRecordDto, 'agentHubSequence'>

const TOOL_TYPES = new Set([
  'toolcall', 'tool_call', 'toolresult', 'tool_result', 'filechange', 'file_change', 'diff',
])

function oneLine(text: string, max = 180): string {
  const flat = text.replace(/\s+/g, ' ').trim()
  return flat.length > max ? `${flat.slice(0, max)}…` : flat
}

function asRecord(value: unknown): Record<string, unknown> | null {
  if (!value || typeof value !== 'object' || Array.isArray(value)) return null
  return value as Record<string, unknown>
}

function parseJsonObject(raw?: string | null): unknown {
  if (!raw || !raw.trim()) return null
  try {
    return JSON.parse(raw) as unknown
  } catch {
    return null
  }
}

const CJK = '\u3400-\u9fff'

/** 中英文之间补一个空格，只作用于正文文本（代码内容不经过这里）。 */
export function spaceCjk(text: string): string {
  return text
    .replace(new RegExp(`([${CJK}])([.@#]?[A-Za-z0-9])`, 'g'), '$1 $2')
    .replace(new RegExp(`([A-Za-z0-9])([${CJK}])`, 'g'), '$1 $2')
}

/** 去掉 Markdown 标记，得到适合摘要展示的一行纯文本。 */
export function flattenMarkdown(text: string): string {
  return text
    .replace(/```[^\n]*\n?([\s\S]*?)```/g, '$1')
    .replace(/`([^`\n]+)`/g, '$1')
    .replace(/\*\*([^*\n]+)\*\*/g, '$1')
    .replace(/^#{1,6}\s+/gm, '')
    .replace(/^[-*]\s+/gm, '')
    .replace(/\s+/g, ' ')
    .trim()
}

export function previewText(text?: string | null, max = 120): string {
  const flat = spaceCjk(flattenMarkdown(text ?? ''))
  if (!flat) return ''
  return flat.length > max ? `${flat.slice(0, max)}…` : flat
}

interface ToolEventInfo {
  kind: string
  callId: string
  tool: string
  input: Record<string, unknown> | null
  output: string
}

const TOOL_RESULT_TEXT_LIMIT = 140

function toolEventInfo(payload?: string | null): ToolEventInfo | null {
  const row = asRecord(parseJsonObject(payload))
  if (!row) return null
  const event = asRecord(row.event) ?? row
  if (!event) return null
  let input: Record<string, unknown> | null = null
  if (typeof event.input === 'string') input = asRecord(parseJsonObject(event.input))
  else input = asRecord(event.input)
  const chunks: string[] = []
  if (Array.isArray(event.content)) {
    for (const item of event.content) {
      const value = asRecord(asRecord(item)?.value)
      if (typeof value?.text === 'string' && value.text.trim()) chunks.push(value.text.trim())
    }
  }
  const kind = typeof event.kind === 'string' ? event.kind : ''
  if (!chunks.length && /ended|result|completed/i.test(kind) && typeof event.text === 'string' && event.text.trim()) {
    chunks.push(event.text.trim())
  }
  const flat = oneLine(chunks.join(' '), TOOL_RESULT_TEXT_LIMIT)
  const exit = flat.match(/Exited with code (-?\d+)/i)
  return {
    kind,
    callId: typeof event.callId === 'string' ? event.callId : '',
    tool: typeof event.tool === 'string' ? event.tool : '',
    input,
    output: exit ? `退出码 ${exit[1]}` : flat,
  }
}

const SUMMARY_KEYS = ['command', 'file_path', 'path', 'query', 'pattern', 'url', 'description'] as const

function toolSummary(tool: string, input: Record<string, unknown> | null, output: string): string {
  let detail = ''
  for (const key of SUMMARY_KEYS) {
    const value = input?.[key]
    if (typeof value === 'string' && value.trim()) {
      detail = value.trim()
      break
    }
  }
  if (!detail && input && Object.keys(input).length) {
    try {
      const compact = JSON.stringify(input)
      if (compact && compact !== '{}') detail = compact
    } catch {
      detail = ''
    }
  }
  const head = oneLine([tool || '工具', detail].filter(Boolean).join(' · '), 90)
  /** 行内只保留可读状态（退出码），终端原文留给折叠区，避免乱码与超长行。 */
  const status = /^退出码/.test(output) ? output : ''
  return status ? `${head} · ${status}` : head
}

function typeLabel(type: string): string {
  switch (type) {
    case 'toolcall':
    case 'tool_call':
      return '工具调用'
    case 'toolresult':
    case 'tool_result':
      return '工具结果'
    case 'filechange':
    case 'file_change':
      return '文件变更'
    case 'diff':
      return '差异'
    default:
      return type || '事件'
  }
}

function exitCodeOf(payload?: string | null): number | null {
  try {
    const row = JSON.parse(payload ?? '{}') as { exitCode?: unknown }
    return typeof row.exitCode === 'number' ? row.exitCode : null
  } catch {
    return null
  }
}

const HTML_ESCAPE: Record<string, string> = {
  '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;',
}

/** 正文段：行内代码先换成占位符，避免被粗体/标题替换改写，最后再还原。 */
function renderInlineLite(text: string): string {
  const codes: string[] = []
  const masked = text.replace(/`([^`\n]+)`/g, (_match, body: string) => {
    codes.push(body)
    return `\u0000${codes.length - 1}\u0000`
  })
  const html = spaceCjk(
    masked
      .replace(/\*\*([^*\n]+)\*\*/g, '<strong>$1</strong>')
      .replace(/^#{1,6}\s+(.+)$/gm, '<span class="ok-md__h">$1</span>')
      .replace(/^[-*]\s+/gm, '• '),
  )
  return html.replace(/\u0000(\d+)\u0000/g, (_match, index: string) =>
    `<code class="ok-md__code-inline">${codes[Number(index)] ?? ''}</code>`)
}

/**
 * 轻量 Markdown → HTML：只处理代码块、行内代码、粗体、标题、列表符。
 * 先整体转义再做替换，注入的 HTML 只来自本函数生成的标签。
 * 代码块与行内代码内容原样保留，其余正文补中英文间距。
 */
export function renderMarkdownLite(text: string): string {
  const escaped = text.replace(/[&<>"']/g, (c) => HTML_ESCAPE[c] ?? c)
  const parts = escaped.split(/(```[^\n]*\n[\s\S]*?(?:```|$))/)
  return parts
    .map((part, index) => {
      if (index % 2 === 1) {
        const body = part
          .replace(/^```[^\n]*\n?/, '')
          .replace(/```\s*$/, '')
          .replace(/\n$/, '')
        return `<pre class="ok-md__code">${body}</pre>`
      }
      return renderInlineLite(part)
    })
    .join('')
}

/**
 * 把任务事件或会话记录压成可读对话：连续 Text 分片合并成一段，
 * 思考/工具/元数据折叠，重复序号去重。界面不再渲染原始事件行。
 */
export function buildConversationBlocks(
  items: ReadonlyArray<SourceItem> | undefined,
): ConversationBlock[] {
  const blocks: ConversationBlock[] = []
  const seen = new Set<string>()
  let fallbackKey = 0
  /** 同一次调用的开始/输入/结束事件收成一行，按 callId 归并。 */
  const toolCalls = new Map<string, { index: number; tool: string; input: Record<string, unknown> | null }>()

  for (const item of items ?? []) {
    const marker = item.seq ?? item.agentHubSequence
    if (marker != null) {
      const key = String(marker)
      if (seen.has(key)) continue
      seen.add(key)
    }
    const type = (item.type ?? '').trim()
    const normalized = type.toLowerCase().replace(/[\s-]/g, '_')
    if (normalized === 'meta') continue

    const payload = taskEventPayload(item)
    const key = `b-${marker ?? `x${fallbackKey++}`}`
    const time = item.timestamp
    const last = blocks[blocks.length - 1]

    if (normalized === 'text' || normalized === 'output' || normalized === 'text_delta' || normalized === 'textdelta') {
      const text = readablePayload(payload, type)
      if (!text) continue
      if (last?.kind === 'text') {
        last.text = isTextDelta(payload)
          ? last.text + text
          : `${last.text.replace(/\s+$/, '')}\n\n${text.replace(/^\s+/, '')}`
        last.count += 1
        if (time) last.time = time
      } else {
        blocks.push({ key, kind: 'text', label: 'Agent', text, detail: payload, time, count: 1 })
      }
      continue
    }

    if (normalized === 'thought' || normalized === 'reasoning' || normalized === 'thinking') {
      const text = readablePayload(payload, type)
      if (!text) continue
      if (last?.kind === 'thought') {
        last.text += `\n${text}`
        last.count += 1
        if (time) last.time = time
      } else {
        blocks.push({ key, kind: 'thought', label: '思考', text, detail: payload, time, count: 1 })
      }
      continue
    }

    if (TOOL_TYPES.has(normalized)) {
      const info = toolEventInfo(payload)
      const known = info?.callId ? toolCalls.get(info.callId) : undefined
      if (known && info) {
        if (info.tool) known.tool = info.tool
        if (info.input) known.input = { ...(known.input ?? {}), ...info.input }
        const block = blocks[known.index]
        block.text = toolSummary(known.tool, known.input, info.output)
        if (payload) block.detail = payload
        if (time) block.time = time
        block.count += 1
        continue
      }
      const bare = !info || (!info.tool && !info.output && !info.input)
      const summary = bare
        ? oneLine(readablePayload(payload, type))
        : toolSummary(info.tool, info.input, info.output)
      blocks.push({
        key,
        kind: 'tool',
        label: typeLabel(normalized),
        text: summary || '（无摘要）',
        detail: payload,
        time,
        count: 1,
      })
      if (info?.callId) {
        toolCalls.set(info.callId, {
          index: blocks.length - 1,
          tool: info.tool,
          input: info.input,
        })
      }
      continue
    }

    if (normalized === 'permissionrequest' || normalized === 'permission_request') {
      blocks.push({
        key,
        kind: 'perm',
        label: '权限申请',
        text: oneLine(readablePayload(payload, type)) || '需要你确认一项权限',
        detail: payload,
        time,
        count: 1,
      })
      continue
    }

    if (normalized === 'error') {
      blocks.push({
        key,
        kind: 'error',
        label: '错误',
        text: oneLine(readablePayload(payload, type)) || '执行错误',
        detail: payload,
        time,
        count: 1,
      })
      continue
    }

    if (normalized === 'exit') {
      blocks.push({
        key,
        kind: 'exit',
        label: '进程退出',
        text: '',
        code: exitCodeOf(payload),
        time,
        count: 1,
      })
      continue
    }

    const note = readablePayload(payload, type)
    if (!note) continue
    blocks.push({
      key,
      kind: 'note',
      label: type || '事件',
      text: oneLine(note),
      detail: payload,
      time,
      count: 1,
    })
  }

  return blocks
}
