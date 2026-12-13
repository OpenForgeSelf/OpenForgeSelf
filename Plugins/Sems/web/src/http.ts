/**
 * 插件界面用的极简 HTTP 封装（与 AIAgent 插件一致）。
 * 插件是独立构建的产物，不从宿主 `@/services` 复用时，直连后端 HTTP 接口。
 * 认证：从 localStorage 读宿主写入的 token（键名与宿主 services/request.ts 一致）。
 */
import type {
  BrowseResp,
  PluginRow,
  ProjectInfo,
  RegisterProjectReq,
  RegisterResp,
} from './types'

/** 宿主写入 token 的 localStorage 键名（与 ForgeSelf.Web/src/services/request.ts 保持一致）。 */
const TOKEN_KEY = 'forge_api_token'

export interface ApiEnvelope<T> {
  code?: number
  message?: string
  data?: T
  /**
   * S4「写与读解耦」：写命令已落地、但操作后的回读失败。
   * 这两个字段由后端放在**信封层**（分支路径同时在 data 层也带一份）。
   */
  refreshFailed?: boolean
  refreshMessage?: string | null
}

/**
 * 把信封上的 refreshFailed / refreshMessage 带到 data 上（S4 写与读解耦）。
 *
 * 后端把「写已落地但回读失败」放在信封层，而 http.ts 会把信封拆封成 data ——
 * 不搬运的话这两个字段到不了界面，界面会把兜底空列表当成真相（用户以为分支没建上）。
 * 分支路径的 data 自带同名字段（后端在业务层写的），以 data 为准；信封只补空缺。
 * data 不是普通对象（null / 数组 / 基本类型）时不动。
 */
function carryRefreshMeta<T>(data: T | undefined, envelope: Record<string, unknown>): T | undefined {
  if (data === null || data === undefined || typeof data !== 'object' || Array.isArray(data)) return data
  const d = data as Record<string, unknown>
  const hasFailed = 'refreshFailed' in envelope
  const hasMsg = 'refreshMessage' in envelope
  if (!hasFailed && !hasMsg) return data
  const out: Record<string, unknown> = { ...d }
  if (hasFailed && out.refreshFailed === undefined) out.refreshFailed = envelope.refreshFailed === true
  if (hasMsg && out.refreshMessage === undefined) {
    out.refreshMessage = (envelope.refreshMessage as string | null | undefined) ?? undefined
  }
  return out as T
}

/**
 * 401 专门指引（S7 · 错误可恢复）。
 * 此前 401 会退化成「请求失败(401): 未知错误」——用户既不知道是令牌问题，也没有下一步动作。
 * 这里给一条可执行的排查方向（重新登录 / 检查宿主 API 令牌）。
 */
export const UNAUTHORIZED_HINT =
  '未通过身份验证（宿主 API 令牌缺失或已过期）——请重新登录，或到宿主「设置 → 安全」检查 API 令牌后重试'

/**
 * HTTP 层错误：带状态码与（可选）业务错误码。
 * - status：HTTP 状态码（401 / 409 / 500 …）。
 * - code：后端错误体里的业务错误码（后端契约新增 { code, message }；旧后端可能不带 → undefined）。
 *   前端**不依赖** code 做分流（拿不到时按现有文案兜底），先把它带出来，等契约稳定后再按码分流。
 */
export class ApiError extends Error {
  readonly status: number
  readonly code?: string | number

  constructor(message: string, status: number, code?: string | number) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.code = code
  }
}

/** 是否 401：ApiError 精确判定；退化为文案匹配（兼容非 ApiError 的抛出点）。 */
export function isUnauthorizedError(e: unknown): boolean {
  if (e instanceof ApiError) return e.status === 401
  const msg = e instanceof Error ? e.message : String(e)
  return /\(401\)/.test(msg)
}

/** 取业务错误码（后端契约）；拿不到返回 undefined → 调用方按文案兜底。 */
export function apiErrorCode(e: unknown): string | number | undefined {
  return e instanceof ApiError ? e.code : undefined
}

export async function apiGet<T>(path: string, init?: RequestInit): Promise<T | undefined> {
  return request<T>(path, { ...init, method: 'GET' })
}

export async function apiPost<T>(path: string, body: unknown): Promise<T | undefined> {
  return request<T>(path, { method: 'POST', body: JSON.stringify(body) })
}

export async function apiPut<T>(path: string, body: unknown): Promise<T | undefined> {
  return request<T>(path, { method: 'PUT', body: JSON.stringify(body) })
}

export async function apiDelete<T>(path: string): Promise<T | undefined> {
  return request<T>(path, { method: 'DELETE' })
}

export function withQuery(path: string, query: Record<string, string | number | null | undefined>): string {
  const qs = Object.entries(query)
    .filter(([, v]) => v != null && v !== '')
    .map(([k, v]) => `${encodeURIComponent(k)}=${encodeURIComponent(String(v))}`)
    .join('&')
  return qs ? `${path}?${qs}` : path
}

/* ------------------------------------------------------------------ *
 * 项目工作区操作（与后端 IProjectService 一一对应；界面不直连宿主接缝）
 * ------------------------------------------------------------------ */

/** 插件内部登记一个项目（来源 manual）。返回登记后的项目档案。 */
export async function registerProject(req: RegisterProjectReq): Promise<ProjectInfo> {
  const resp = await apiPost<RegisterResp>('/api/projects', req)
  if (!resp?.project) throw new Error('登记失败：后端未返回项目档案')
  return resp.project
}

/** 移除项目档案（级联删命令；不触碰磁盘文件）。 */
export async function removeProject(id: number): Promise<void> {
  await apiDelete(`/api/projects/${id}`)
}

/** 目录浏览：path 省略即列举本机驱动器。 */
export async function browseDirectories(path?: string): Promise<BrowseResp> {
  const resp = await apiGet<BrowseResp>(withQuery('/api/projects/browse', { path }))
  return resp ?? { path: null, parent: null, directories: [] }
}

/**
 * 本插件版本号（铁律 13：根视图标题旁徽标）。
 * GET /api/plugin 已由 request() 解过信封，直接是插件清单数组。
 */
export async function fetchPluginVersion(pluginId: string): Promise<string> {
  const list = (await apiGet<PluginRow[]>('/api/plugin')) ?? []
  const mine = Array.isArray(list) ? list.find((p) => p?.id === pluginId) : undefined
  return mine?.version ?? ''
}

async function request<T>(path: string, init: RequestInit): Promise<T | undefined> {
  const token = localStorage.getItem(TOKEN_KEY)
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
    ...((init.headers as Record<string, string>) ?? {}),
  }
  if (token) headers.Authorization = `Bearer ${token}`

  const res = await fetch(path, { ...init, headers })
  if (!res.ok) {
    let detail = ''
    let code: string | number | undefined
    try {
      const body = (await res.json()) as { message?: string; title?: string; code?: string | number }
      detail = body?.message ?? body?.title ?? ''
      // 后端错误体若带业务错误码就带出来（前端暂按文案兜底，契约稳定后再按码分流）
      if (body?.code !== undefined && body?.code !== null && body?.code !== '') code = body.code
    } catch {
      // 非 JSON 忽略
    }
    if (res.status === 401) {
      // 401 走专门指引（此前退化成「未知错误」）：先给可执行的排查方向，再附服务端原文
      const tail = detail ? `（服务端：${detail}）` : ''
      throw new ApiError(`请求失败(401): ${UNAUTHORIZED_HINT}${tail}`, 401, code)
    }
    throw new ApiError(
      `请求失败(${res.status}): ${detail || res.statusText || '未知错误'}`,
      res.status,
      code,
    )
  }

  const json = (await res.json()) as unknown
  if (json !== null && typeof json === 'object' && !Array.isArray(json)) {
    const o = json as Record<string, unknown>
    if ('data' in o && ('success' in o || 'code' in o)) {
      // 拆封成 data，但保留信封上的 refreshFailed / refreshMessage（S4 写与读解耦）
      return carryRefreshMeta((json as ApiEnvelope<T>).data, o)
    }
  }
  return json as T
}
