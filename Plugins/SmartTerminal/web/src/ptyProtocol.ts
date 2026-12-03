/**
 * PTY WebSocket 协议的纯逻辑层（与 PtyWebSocketPump.cs 后端真源对齐）：
 * 二进制帧 = 终端原始字节流；文本帧 = JSON 控制消息。
 * 这里只做「编码/解码/URL 拼装/重连策略」，不触碰 DOM，供 vitest 直测。
 */

export type PtyServerFrame =
  | { type: 'ready'; cols: number; rows: number }
  | { type: 'exit'; code: number | null }

/** 解析服务端文本控制帧；非 JSON / 未知类型返回 null（容忍 conpty 前言等杂帧）。 */
export function parseServerFrame(raw: string): PtyServerFrame | null {
  if (!raw) return null
  let node: unknown
  try {
    node = JSON.parse(raw)
  } catch {
    return null
  }
  if (node === null || typeof node !== 'object' || Array.isArray(node)) return null
  const o = node as Record<string, unknown>
  if (o.type === 'ready') {
    const cols = typeof o.cols === 'number' && o.cols > 0 ? o.cols : 0
    const rows = typeof o.rows === 'number' && o.rows > 0 ? o.rows : 0
    return { type: 'ready', cols, rows }
  }
  if (o.type === 'exit') {
    return { type: 'exit', code: typeof o.code === 'number' ? o.code : null }
  }
  return null
}

/** 客户→服务 resize 控制帧（后端要求 cols/rows 均为正整数才会生效）。 */
export function resizeFrame(cols: number, rows: number): string {
  return JSON.stringify({ type: 'resize', cols: Math.max(1, Math.trunc(cols)), rows: Math.max(1, Math.trunc(rows)) })
}

/**
 * 把后端返回的 wsPath（形如 /api/smart-terminal/pty/sessions/{id}/ws?ticket=…）
 * 拼成绝对 WebSocket URL。https 页面必须走 wss（混合内容会被浏览器拦截）。
 */
export function wsUrl(wsPath: string, protocol: string, host: string): string {
  const scheme = protocol === 'https:' || protocol === 'wss:' ? 'wss:' : 'ws:'
  const path = wsPath.startsWith('/') ? wsPath : `/${wsPath}`
  return `${scheme}//${host}${path}`
}

/** ticket 是 60 秒一次性凭证：断线重连必须重新签发，不能复用旧 URL。 */
export const PTY_AUTO_RETRIES = 3

/** 自动重连退避（毫秒）：500 / 1000 / 2000，第 N 次尝试对应 500·2^(N-1)。 */
export function retryDelayMs(attempt: number): number {
  if (attempt <= 0) return 0
  return Math.min(500 * 2 ** (attempt - 1), 8000)
}

/** 是否还允许自动重试（exceed 后转为「手动重连」提示，不再无意义地烧 ticket）。 */
export function shouldAutoRetry(attempt: number): boolean {
  return attempt < PTY_AUTO_RETRIES
}
