import type { PermissionMode, SessionKind } from './types'

export interface TerminalAssistantSessionHint {
  id: string
  title: string
  kind?: SessionKind
  cwd?: string | null
  host?: string | null
  port?: number | null
  user?: string | null
  permissionMode?: PermissionMode
}

/** 随每条助手消息发给模型的终端绑定说明（气泡不展示）。 */
export function buildTerminalAssistantContextNote(s: TerminalAssistantSessionHint): string {
  const kind = s.kind === 'ssh' ? 'SSH' : s.kind === 'local' ? '本地' : '未知类型'
  const hostPart =
    s.kind === 'ssh' && (s.user || s.host)
      ? `${s.user ?? ''}@${s.host ?? ''}${s.port ? `:${s.port}` : ''}`
      : ''
  const endpoint = hostPart ? `，连接 ${hostPart}` : ''
  const cwd = s.cwd?.trim() || '未知'
  const mode = s.permissionMode ?? 'AskWrite'
  return (
    `本对话挂在智能终端插件，当前终端会话 id=${s.id}（标题「${s.title}」，类型 ${kind}${endpoint}，` +
    `cwd=${cwd}，权限模式 ${mode}）。执行命令用 st_run_command 且 sessionId=${s.id}；` +
    `读回显用 st_get_output（同一 sessionId）。不要调用 st_list_sessions 寻找当前终端——当前终端就是本条附注中的 id。` +
    `写命令与高风险命令须人在界面审批，不得自行批准。`
  )
}