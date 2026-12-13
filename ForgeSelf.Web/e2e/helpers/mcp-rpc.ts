/**
 * 极简 MCP 客户端（Streamable HTTP POST，JSON-RPC 2.0）。
 * ------------------------------------------------------------------
 * 用途：e2e 里以「外部 MCP 客户端」的身份调宿主 McpCenter 网关。
 *
 * 为什么必须按 content-type 分支（S5 断点 3）：
 * 官方 SDK 的 Streamable HTTP 传输在请求头带 `Accept: application/json, text/event-stream`
 * 时，**应答是 SSE**（`event: message` + `data: {...}`）；不带该 Accept 头时才回纯 JSON。
 * 旧用例无条件 `res.json()` → 解析 SSE 直接 SyntaxError（用例自己声明了 SSE 的 Accept 头，
 * 却只按 JSON 解析）。本模块两种封套都按协议解析。
 */
import { expect } from '@playwright/test'

/** 解析 Streamable HTTP 应答体：纯 JSON 或 SSE（event: message / data: {...}）均为协议合法，统一取 JSON。 */
export function parseRpcJson(res: Response, text: string): unknown {
  const ctype = res.headers.get('content-type') ?? ''
  const payload = ctype.includes('text/event-stream')
    ? text.split('\n').find((l) => l.startsWith('data:'))?.slice(5).trim()
    : text
  return JSON.parse(payload ?? text) as unknown
}

/** 发一次 JSON-RPC 请求并返回解析后的应答体（JSON / SSE 都支持）。 */
export async function mcpPost(base: string, method: string, params: unknown, id: number): Promise<unknown> {
  const res = await fetch(`${base}/mcp`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json, text/event-stream' },
    body: JSON.stringify({ jsonrpc: '2.0', id, method, params }),
  })
  const text = await res.text()
  expect(res.ok, `MCP POST /mcp 应成功（${method}，HTTP ${res.status}），原始返回：${text.slice(0, 400)}`).toBeTruthy()
  try {
    return parseRpcJson(res, text)
  } catch (e) {
    throw new Error(`MCP 应答解析失败（${method}，content-type=${res.headers.get('content-type') ?? '-'}）：${text.slice(0, 400)}`, { cause: e })
  }
}
