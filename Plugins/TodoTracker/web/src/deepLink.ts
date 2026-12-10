/** 运行实况「来自待办」。主参数 id，旧名 todoId 仍接受。 */
export function todoIdFromSearch(search: string): number {
  const raw = search.startsWith('?') ? search.slice(1) : search
  const params = new URLSearchParams(raw)
  const n = Number(params.get('id') || params.get('todoId') || '')
  return Number.isInteger(n) && n > 0 ? n : 0
}

/**
 * 解析下发会话标识为会话页跳转目标（049）。
 * - builtin：agentTaskKey 形如 `run:{runId}`（TodoDispatchService 约定）→ `/ai-agent?planId={runId}`；
 * - agenthub：TaskKey 是 GUID，深链要数字任务 id，返回 null 由调用方经 by-key 端点换取后再跳。
 */
export function sessionLinkTarget(engine: string | undefined, taskKey: string | null | undefined): string | null {
  if (!taskKey) return null
  if (engine === 'builtin' || taskKey.startsWith('run:')) {
    const runId = taskKey.startsWith('run:') ? taskKey.slice(4) : taskKey
    return runId ? `/ai-agent?planId=${encodeURIComponent(runId)}` : null
  }
  return null
}
