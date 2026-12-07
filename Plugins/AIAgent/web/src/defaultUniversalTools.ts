/**
 * MCP 中心万能工具三件套（本轮有效需求：默认能力包，缺一不可）。
 *
 * 它们是发现/按名转发的网关，不是提权。前端三档都可挂载；
 * 目标工具是否允许由当前档位与后端转发校验决定，不得把 universal_tool 整项锁在「完全访问」。
 * 不包含 run_terminal_command。
 */
export const DEFAULT_UNIVERSAL_TOOLS = ['universal_tool', 'list_tools', 'search_tools'] as const

export type DefaultUniversalTool = (typeof DEFAULT_UNIVERSAL_TOOLS)[number]

export function isDefaultUniversalTool(name: string | undefined | null): boolean {
  const n = String(name ?? '').toLowerCase()
  return (DEFAULT_UNIVERSAL_TOOLS as readonly string[]).some((t) => t === n)
}

/** 把已保存但不在候选里的工具名补进下拉，防止编辑保存时被 ElSelect 丢掉。 */
export function mergeToolSelectOptions<T extends { name?: string }>(
  options: T[],
  selected: string[],
): Array<T | { name: string; pluginId?: string; description?: string }> {
  const list: Array<T | { name: string; pluginId?: string; description?: string }> = options.filter((t) => !!t.name)
  const seen = new Set(list.map((t) => t.name as string))
  for (const name of selected) {
    if (name && !seen.has(name)) {
      list.push({ name, description: '已保存，当前候选未列出' })
      seen.add(name)
    }
  }
  return list
}
