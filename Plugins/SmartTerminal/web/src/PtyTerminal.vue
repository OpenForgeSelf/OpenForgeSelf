<script setup lang="ts">
/**
 * PTY 真终端面板：xterm.js 渲染 ANSI，WebSocket 对接后端 ttyd 风格协议
 * （二进制帧=原始字节流双向；文本帧=JSON 控制 {"type":"ready"/"exit"}，客户发 {"type":"resize"}）。
 * 断线只 detach、服务端进程保留；重连需重新签发一次性 ticket（60s），
 * 环形缓冲会自动回放尾部输出。自动重试有限次，之后转为手动「重新连接」。
 */
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { ElButton } from 'element-plus'
import { Terminal } from '@xterm/xterm'
import { FitAddon } from '@xterm/addon-fit'
import '@xterm/xterm/css/xterm.css'
import { api } from './api'
import { parseServerFrame, resizeFrame, retryDelayMs, shouldAutoRetry, wsUrl } from './ptyProtocol'

const props = defineProps<{ ptyId: string }>()
const emit = defineEmits<{
  (e: 'status', status: 'connected' | 'disconnected'): void
  (e: 'exit', code: number | null): void
  (e: 'openNew', ptyId: string): void
}>()

type PanelState = 'connecting' | 'connected' | 'reconnecting' | 'closed' | 'exited'

const hostEl = ref<HTMLDivElement | null>(null)
const state = ref<PanelState>('connecting')
const exitCode = ref<number | null>(null)
const lastSize = ref('')

let term: Terminal | undefined
let fit: FitAddon | undefined
let ws: WebSocket | undefined
let ro: ResizeObserver | undefined
let retryTimer: ReturnType<typeof setTimeout> | undefined
let attempt = 0
let disposed = false
let exited = false
const encoder = new TextEncoder()

function setState(next: PanelState) {
  state.value = next
  if (next === 'connected') emit('status', 'connected')
  else if (next === 'exited' || next === 'closed') emit('status', 'disconnected')
}

/**
 * 解析终端面配色供 xterm 使用（它不解析 CSS 变量）。
 * 画布底色恒为全透明：衬底完全交给 CSS 的 .pty-panel 单层承担，
 * 这样宿主切换背景图模式时纯 CSS 即可透出背景图，无需重建终端或重设主题。
 * 纯色模式下 .pty-panel 仍是实色底，视觉与之前一致。
 * 前景仍取 --pty-fg token，保持与主题 token 单一真源。
 */
function resolvePanelTheme(): { background?: string; foreground?: string } {
  const el = hostEl.value
  if (!el) return {}
  const src = el.closest('.pty-panel') ?? el
  const cs = getComputedStyle(src)
  const bg = cs.getPropertyValue('--pty-canvas-bg').trim()
  const fg = cs.getPropertyValue('--pty-fg').trim()
  const out: { background?: string; foreground?: string } = {}
  if (bg) out.background = bg
  if (fg) out.foreground = fg
  return out
}

function ensureTerminal(): Terminal {
  if (term) return term
  term = new Terminal({
    convertEol: false,
    cursorBlink: true,
    // 允许非不透明背景：画布恒透明，衬底交给 .pty-panel CSS（背景图模式透出背景图）。必须在 open() 前设。
    allowTransparency: true,
    // xterm 自绘字体，CSS 变量不会被解析，必须给真实字体栈
    fontFamily: 'ui-monospace, "Cascadia Mono", Consolas, "Courier New", monospace',
    fontSize: 13,
    scrollback: 5000,
    // 底色/字色同理：运行时读固定深色终端面，保持与主题 token 单一真源
    theme: resolvePanelTheme(),
  })
  fit = new FitAddon()
  term.loadAddon(fit)
  // Windows Terminal 惯例：有选区时 Ctrl+C / Ctrl+Shift+C 复制选区（不静默失败也不误发 ^C）；
  // 无选区的 Ctrl+C 保持原样直达 shell（中断信号）。走查实测 xterm 内建复制在本场景不落剪贴板。
  term.attachCustomKeyEventHandler((ev) => {
    const t = term
    if (!t) return true
    if (ev.type === 'keydown' && ev.ctrlKey && ev.key.toLowerCase() === 'c' && t.hasSelection()) {
      void navigator.clipboard.writeText(t.getSelection()).catch(() => {})
      ev.preventDefault()
      return false
    }
    return true
  })
  term.onData((data) => {
    if (ws && ws.readyState === WebSocket.OPEN) ws.send(encoder.encode(data))
  })
  term.onResize(({ cols, rows }) => {
    if (ws && ws.readyState === WebSocket.OPEN) ws.send(resizeFrame(cols, rows))
  })
  if (hostEl.value) term.open(hostEl.value)
  return term
}

function safeFit(): { cols: number; rows: number } | null {
  const el = hostEl.value
  if (!el || !fit || el.clientWidth < 8 || el.clientHeight < 8) return null
  try {
    fit.fit()
  } catch {
    return null
  }
  const t = term
  if (!t || t.cols < 2 || t.rows < 1) return null
  return { cols: t.cols, rows: t.rows }
}

function pushSize() {
  const size = safeFit()
  if (!size) return
  lastSize.value = `${size.cols}x${size.rows}`
  if (ws && ws.readyState === WebSocket.OPEN) ws.send(resizeFrame(size.cols, size.rows))
}

/** 文本直达 shell（粘贴通路共用）：多行统一成 \r，与手敲回车一致 */
function sendToPty(text: string) {
  if (ws && ws.readyState === WebSocket.OPEN) ws.send(encoder.encode(text.replace(/\r\n?/g, '\r')))
}

/**
 * Ctrl+V 粘贴：capture 拦在 xterm 内部通路之前，有剪贴板文本即直发 PTY 并阻断，
 * 避免双通路重复粘贴；拿不到文本（剪贴板为空/权限受限）则保持 xterm 内建行为兜底。
 */
function onPasteCapture(e: Event) {
  const ce = e as ClipboardEvent
  const text = ce.clipboardData?.getData('text')
  if (!text) return
  ce.preventDefault()
  ce.stopPropagation()
  sendToPty(text)
}

/** Windows Terminal 惯例右键：有选区先复制，无选区粘贴；剪贴板权限被拒时回退提示 Ctrl+V */
async function onContextMenu(e: MouseEvent) {
  e.preventDefault()
  const t = term
  if (!t) return
  if (t.hasSelection()) {
    try {
      await navigator.clipboard.writeText(t.getSelection())
    } catch {
      /* 剪贴板写被拒：选区仍在，用户可自行 Ctrl+C */
    }
    return
  }
  try {
    const text = await navigator.clipboard.readText()
    if (text) sendToPty(text)
  } catch {
    t.write('\r\n\x1b[90m[右键粘贴不可用（剪贴板权限被拒），请用 Ctrl+V]\x1b[0m\r\n')
  }
}

function teardownSocket() {
  if (retryTimer) {
    clearTimeout(retryTimer)
    retryTimer = undefined
  }
  const sock = ws
  ws = undefined
  if (!sock) return
  sock.onopen = sock.onmessage = sock.onerror = sock.onclose = null
  try {
    if (sock.readyState === WebSocket.OPEN || sock.readyState === WebSocket.CONNECTING) sock.close()
  } catch {
    // 已断开即终态
  }
}

async function connect() {
  if (disposed || exited) return
  setState(attempt > 0 ? 'reconnecting' : 'connecting')
  teardownSocket()
  let target = ''
  try {
    const t = await api.ptyTicket(props.ptyId)
    if (!t?.wsPath) throw new Error('ticket missing wsPath')
    target = wsUrl(t.wsPath, location.protocol, location.host)
  } catch {
    // 会话不存在/已回收：按终态处理，转手动
    if (!disposed) setState(exited ? 'exited' : 'closed')
    return
  }
  if (disposed) return
  const sock = new WebSocket(target)
  sock.binaryType = 'arraybuffer'
  ws = sock
  sock.onopen = () => {
    if (disposed || ws !== sock) return
    attempt = 0
    setState('connected')
    ensureTerminal().focus()
    pushSize()
  }
  sock.onmessage = (ev: MessageEvent) => {
    if (disposed || ws !== sock) return
    const t = ensureTerminal()
    if (typeof ev.data === 'string') {
      const frame = parseServerFrame(ev.data)
      if (!frame) return // 杂帧（如 conpty 初始化前言泄漏）直接忽略
      if (frame.type === 'exit') {
        exited = true
        exitCode.value = frame.code
        t.write(`\r\n\u001b[90m[进程已退出${frame.code == null ? '' : ` code=${frame.code}`}]\u001b[0m\r\n`)
        setState('exited')
        emit('exit', frame.code)
        return
      }
      if (frame.type === 'ready') {
        // 首连按前端实际视口覆盖后端默认尺寸；重连也补一次，防标签页隐藏期间尺寸漂移
        pushSize()
      }
      return
    }
    if (ev.data instanceof ArrayBuffer) t.write(new Uint8Array(ev.data))
  }
  sock.onclose = () => {
    if (disposed || ws !== sock || exited) return
    ws = undefined
    if (shouldAutoRetry(attempt + 1)) {
      attempt += 1
      setState('reconnecting')
      retryTimer = setTimeout(() => void connect(), retryDelayMs(attempt))
    } else {
      attempt = 0
      setState('closed')
    }
  }
}

function reconnect() {
  attempt = 0
  void connect()
}

/** 只读观测口（e2e 冒烟专用，插件界面上本就可读终端内容）：不提供任何写入口 */
interface PtyDebug {
  bufferText: () => string
  size: () => { cols: number; rows: number } | null
  state: () => PanelState
}
let debugInstalled = false

function installDebugHook() {
  const w = window as unknown as { __ST_PTY_DEBUG__?: PtyDebug }
  w.__ST_PTY_DEBUG__ = {
    bufferText: () => {
      const t = term
      if (!t) return ''
      const buf = t.buffer.active
      const lines: string[] = []
      for (let i = 0; i < buf.length; i++) lines.push(buf.getLine(i)?.translateToString(true) ?? '')
      return lines.join('\n')
    },
    size: () => (term ? { cols: term.cols, rows: term.rows } : null),
    state: () => state.value,
  }
  debugInstalled = true
}

onMounted(() => {
  ensureTerminal()
  installDebugHook()
  void connect()
  if (hostEl.value) {
    hostEl.value.addEventListener('paste', onPasteCapture, true)
    hostEl.value.addEventListener('contextmenu', onContextMenu)
  }
  if (hostEl.value && typeof ResizeObserver !== 'undefined') {
    ro = new ResizeObserver(() => {
      const size = safeFit()
      if (!size) return
      const key = `${size.cols}x${size.rows}`
      if (key === lastSize.value) return
      lastSize.value = key
      if (ws && ws.readyState === WebSocket.OPEN) ws.send(resizeFrame(size.cols, size.rows))
    })
    ro.observe(hostEl.value)
  }
})

onBeforeUnmount(() => {
  disposed = true
  if (debugInstalled) {
    delete (window as unknown as { __ST_PTY_DEBUG__?: PtyDebug }).__ST_PTY_DEBUG__
    debugInstalled = false
  }
  teardownSocket() // 仅 detach：服务端进程保留，切回标签页重连回放
  if (hostEl.value) {
    hostEl.value.removeEventListener('paste', onPasteCapture, true)
    hostEl.value.removeEventListener('contextmenu', onContextMenu)
  }
  ro?.disconnect()
  ro = undefined
  term?.dispose()
  term = undefined
  fit = undefined
})

defineExpose({ reconnect })
</script>

<template>
  <div class="pty-panel" data-testid="st-pty-panel">
    <div class="pty-bar" :data-testid="`st-pty-state-${state}`">
      <span class="muted">
        <template v-if="state === 'connecting'">正在接入 PTY…</template>
        <template v-else-if="state === 'reconnecting'">连接断开，正在自动重连（进程仍在）…</template>
        <template v-else-if="state === 'closed'">连接已断开（进程仍在后台，重连将回放最近输出）</template>
        <template v-else-if="state === 'exited'">进程已退出{{ exitCode == null ? '' : `（code=${exitCode}）` }}</template>
        <template v-else>{{ lastSize || '就绪' }} · 真终端：按键直达 shell，不经命令闸 · 选区 Ctrl+C 复制 · Ctrl+V/右键粘贴</template>
      </span>
      <!-- exited 进程已死，「重新连接」点了只能回到退出态（走查实测）——改为关掉死标签并新开默认终端 -->
      <el-button v-if="state === 'exited'" class="btn" size="small" data-testid="st-pty-open-new" @click="emit('openNew', props.ptyId)">
        打开新终端
      </el-button>
      <el-button v-else-if="state === 'closed'" class="btn" size="small" data-testid="st-pty-reconnect" @click="reconnect">
        重新连接
      </el-button>
    </div>
    <div ref="hostEl" class="pty-host" data-testid="st-pty-host" />
  </div>
</template>
