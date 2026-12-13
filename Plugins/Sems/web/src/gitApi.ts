/**
 * Git 状态栏 HTTP（第六栏，需求 03-git-panel）+ 分支管理 HTTP（需求 04-git-branches）。
 * 成功体 { success, data } 经 http.ts 解封 → data；设计内不可用（非 git 仓库 / 未装 git /
 * 超时）HTTP 200 + { success: false, message } 没有 data 字段 → 原样返回，可区分（G-AC1.2）。
 * 状态栏模块零写操作；分支模块提供 列表 / 创建 / 切换 / 删除（写操作失败经 http.ts 抛
 * 「请求失败(4xx): 原因」，409/400 的中文原因由后端给出）。
 */
import { apiDelete, apiGet, apiPost } from './http'

export interface GitTreeNode {
  /** 'dir' | 'file'（§5 契约） */
  type: 'dir' | 'file'
  name: string
  /** 目录节点：子节点 */
  children?: GitTreeNode[]
  /** 目录节点：子树内文件数（G-AC3.1） */
  count?: number
  /** 目录节点：是否因达到层级上限折叠（深层子目录不返回，2026-12-10） */
  folded?: boolean
  /** 目录节点：折叠未展开的深层条目数（提示用） */
  foldedCount?: number
  /** 文件节点：状态字母 M / A / D / R / ? / U */
  status?: string
  /** 文件节点：重命名前的路径（G-AC2.3） */
  oldPath?: string
}

export interface GitStatusGroup {
  /** 'unstaged' | 'staged' */
  key: 'unstaged' | 'staged'
  /** 「更改」/「暂存的更改」（G-AC6.1） */
  label: string
  count: number
  tree: GitTreeNode[]
}

export interface GitStatusData {
  isGitRepo: boolean
  branch: string | null
  /** HEAD 前 7 位；无提交（initial）为 null */
  head: string | null
  /** 上游分支短名（如 origin/main）；未设置上游 / detached 为 null（前端据此隐藏 ↑↓ 徽标） */
  upstream: string | null
  /** 待推送（本地领先上游 ↑N）；未设置上游为 null */
  ahead: number | null
  /** 待拉取（落后上游 ↓N）；未设置上游为 null */
  behind: number | null
  groups: GitStatusGroup[]
  /** 超过上限 500 被截断（G-AC9.4） */
  truncated: boolean
  /**
   * S4「写与读解耦」：写操作已落地、但操作后的状态回读失败。
   * true = 写**成功**，但本对象只是兜底值（groups 为空、计数全空）——界面须提示用户并单独再刷一次。
   */
  refreshFailed?: boolean
  /** 回读失败时的中文提示（可展示给用户）；正常路径为 undefined。 */
  refreshMessage?: string
}

export interface GitStatusResult {
  /** true = data 可用；false = 设计内不可用，见 reason */
  available: boolean
  reason?: string
  data?: GitStatusData
}

/** 设计内不可用体（HTTP 200 + success=false，无 data 字段，http.ts 原样透传）。 */
interface GitUnavailable {
  success?: boolean
  message?: string
}

/** GitStatusData 判别：后端成功体必有 groups 数组（与 getGitStatus 同口径）。 */
function isStatusData(resp: unknown): resp is GitStatusData {
  return !!resp && typeof resp === 'object' && Array.isArray((resp as GitStatusData).groups)
}

/* ------------------------------------------------------------------ *
 * 展示前脱敏（S10 安全缺陷）
 * 界面只展示后端给的**分类文案**（后端 GitRemoteErrors / GitBranchErrors 已把
 * git stderr 归类、不回显原文）；这里再兜一层，把可能混入的 URL 内嵌凭据
 * 与本机绝对路径遮掉（规则与后端 GitErrorSanitizer 同口径）。
 * ------------------------------------------------------------------ */

/** URL 凭据段占位：userinfo 整段替换（不只遮密码）。 */
const CREDENTIAL_PLACEHOLDER = '***'
/** 本机绝对路径占位（避免泄漏盘符与用户名）。 */
const PATH_PLACEHOLDER = '<项目根>'

/** URL 内嵌凭据：scheme://<userinfo>@ → scheme://***@。 */
function maskUrlCredentials(text: string): string {
  return text.replace(/:\/\/[^\s/@'"<>]+@/g, () => `://${CREDENTIAL_PLACEHOLDER}@`)
}

/**
 * Windows 盘符绝对路径（<盘符>:\... / <盘符>:/...）。
 * 前一个字符是字母数字下划线时视为 URL 片段（如 https: 的 s:），不动。
 */
function maskWindowsPath(text: string): string {
  return text.replace(/[A-Za-z]:[\\/][^\r\n'"<>]*/g, (m: string, offset: number, full: string) => {
    const prev = offset > 0 ? full.charAt(offset - 1) : ''
    return /[A-Za-z0-9_]/.test(prev) ? m : PATH_PLACEHOLDER
  })
}

/**
 * POSIX / MSYS 绝对路径（斜杠起始的多段系统路径）。
 * 前一个字符是字母数字下划线或 :/ 时视为 URL 路径段，不动。
 */
function maskPosixPath(text: string): string {
  return text.replace(/\/(?:[^\s/'"<>\\]+\/)+[^\r\n'"<>]*/g, (m: string, offset: number, full: string) => {
    const prev = offset > 0 ? full.charAt(offset - 1) : ''
    return /[A-Za-z0-9_:/\\]/.test(prev) ? m : PATH_PLACEHOLDER
  })
}

/** 展示前脱敏：URL 内嵌凭据 → ://***@；本机绝对路径 → <项目根>；其余原样保留。 */
export function sanitizeGitMessage(message: string): string {
  if (!message) return message
  return maskPosixPath(maskWindowsPath(maskUrlCredentials(message)))
}

export async function getGitStatus(projectId: number): Promise<GitStatusResult> {
  // http.ts request() 已解封 {success, data} → data（G-AC1.1）；success=false 无 data 字段时原样透传。
  const resp = await apiGet<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/status`)
  if (isStatusData(resp)) {
    return { available: true, data: resp }
  }
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    return { available: false, reason: sanitizeGitMessage((resp as GitUnavailable).message ?? 'Git 状态不可用') }
  }
  if (resp && typeof resp === 'object' && (resp as { data?: GitStatusData }).data) {
    // 防御：http.ts 未解封时兜底取 data
    return { available: true, data: (resp as { data: GitStatusData }).data }
  }
  throw new Error('读取 Git 状态失败：后端未返回 data')
}

/* ------------------------------------------------------------------ *
 * 分支管理（需求 04-git-branches）：列表 / 创建 / 切换 / 删除
 * ------------------------------------------------------------------ */

export interface GitBranchInfo {
  name: string
  /** 是否当前检出分支 */
  current: boolean
  /** 分支头短哈希（7 位），异常缺省为 null */
  head: string | null
}

export interface GitBranchListData {
  /** 本地分支（按名升序）；空仓库（尚无分支）为空列表 */
  branches: GitBranchInfo[]
  /** HEAD 游离（detached）：有分支但无一为当前 */
  detached: boolean
  /**
   * S4「写与读解耦」：写操作已落地、但操作后的列表回读失败。
   * true = 写**成功**，但 branches 只是兜底值（可能是空列表）——界面须提示用户并单独再刷一次列表。
   */
  refreshFailed?: boolean
  /** 回读失败时的中文提示（可展示给用户）；正常路径为 undefined。 */
  refreshMessage?: string
}

export interface GitBranchListResult {
  /** true = data 可用；false = 设计内不可用（非仓库 / 未装 git / 超时），见 reason */
  available: boolean
  reason?: string
  data?: GitBranchListData
}

function isBranchList(resp: unknown): resp is GitBranchListData {
  return !!resp && typeof resp === 'object' && Array.isArray((resp as GitBranchListData).branches)
}

/**
 * 写操作统一拆包：成功返回刷新后的列表；success=false（200 设计内不可用）转抛中文原因。
 *
 * 「刷新失败」元信息（S4）在两条来源上取，data 自带的优先、信封的补位：
 * - 分支路径：后端把 refreshFailed / refreshMessage 写进 data（GitBranchListData）；
 * - 远端路径：只在信封上 → http.ts 拆封时已搬到 data。
 * 兼容路径（http.ts 未解封、data 套在 resp.data 里）时，从信封补位。
 */
function unwrapBranchOp(resp: unknown, fallback: string): GitBranchListData {
  if (isBranchList(resp)) return resp
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    throw new Error(sanitizeGitMessage((resp as GitUnavailable).message ?? fallback))
  }
  const inner = (resp as { data?: unknown })?.data
  if (isBranchList(inner)) {
    const d = inner as GitBranchListData
    const env = (resp ?? {}) as { refreshFailed?: boolean; refreshMessage?: string }
    if (d.refreshFailed === undefined && env.refreshFailed !== undefined) {
      return { ...d, refreshFailed: env.refreshFailed, refreshMessage: d.refreshMessage ?? env.refreshMessage }
    }
    return d
  }
  throw new Error(`${fallback}：后端未返回分支数据`)
}

/**
 * 写操作结果的「刷新失败」判据（S4 写与读解耦）。
 *
 * 后端在写成功但回读失败时返回 success=true，并带 refreshFailed / refreshMessage：
 * - 分支路径：字段同时在 data 内（GitBranchListData.RefreshFailed）与信封上；
 * - 远端路径：字段只在信封上（GitStatusData 无此字段）→ http.ts 已把它们搬到 data 上。
 * 两种路径统一从 data 上读；都没有 → 视为刷新正常。
 */
export function refreshFailedOf(d: { refreshFailed?: boolean } | undefined): boolean {
  return d?.refreshFailed === true
}

/**
 * 刷新失败的**原因**部分（不含「已X，但状态刷新失败：」前缀）。
 *
 * 后端原文形如「已创建分支，但状态刷新失败：xxx。请手动刷新分支列表后确认。」——
 * 前端自己要拼「已提交，但状态刷新失败：」这句统一文案，直接用原文会重复，
 * 故剥掉前导从句只取原因；后端没给原因时用兜底（不编造原因）。
 */
export function refreshMessageOf(d: { refreshMessage?: string } | undefined, fallback: string): string {
  const m = d?.refreshMessage?.trim()
  if (!m) return fallback
  return m.replace(/^已[^，]*，但状态刷新失败：/, '')
}

export async function getGitBranches(projectId: number): Promise<GitBranchListResult> {
  const resp = await apiGet<GitBranchListData | GitUnavailable>(`/api/projects/${projectId}/git/branches`)
  if (isBranchList(resp)) return { available: true, data: resp }
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    return { available: false, reason: sanitizeGitMessage((resp as GitUnavailable).message ?? 'Git 分支不可用') }
  }
  if (isBranchList((resp as { data?: unknown })?.data)) {
    // 防御：http.ts 未解封时兜底取 data
    return { available: true, data: (resp as { data: GitBranchListData }).data }
  }
  throw new Error('读取分支列表失败：后端未返回 data')
}

/** 创建分支；checkout=true 创建后立即切换。返回操作后的最新列表。 */
export async function createGitBranch(
  projectId: number, name: string, checkout: boolean,
): Promise<GitBranchListData> {
  const resp = await apiPost<GitBranchListData | GitUnavailable>(
    `/api/projects/${projectId}/git/branches`, { name, checkout })
  return unwrapBranchOp(resp, '创建分支失败')
}

/** 切换分支（git switch）。返回操作后的最新列表。 */
export async function switchGitBranch(projectId: number, name: string): Promise<GitBranchListData> {
  const resp = await apiPost<GitBranchListData | GitUnavailable>(
    `/api/projects/${projectId}/git/branches/switch`, { name })
  return unwrapBranchOp(resp, '切换分支失败')
}

/** 删除分支（git branch -d，安全删除）。返回操作后的最新列表。 */
export async function deleteGitBranch(projectId: number, name: string): Promise<GitBranchListData> {
  const resp = await apiDelete<GitBranchListData | GitUnavailable>(
    `/api/projects/${projectId}/git/branches?name=${encodeURIComponent(name)}`)
  return unwrapBranchOp(resp, '删除分支失败')
}

/* ------------------------------------------------------------------ *
 * 远端同步（需求 05-git-remote）：fetch / push / pull --ff-only
 * 三个操作成功体均为「刷新后的 GitStatusData」（↑↓ 与待提交计数一次拿全）；
 * 设计内不可用（200 + success=false，含 push 被拒 / 分叉 / 认证失败等分类文案）转抛中文原因。
 * ------------------------------------------------------------------ */

/**
 * 远端操作统一拆包：成功返回刷新后状态；success=false 转抛后端中文分类文案。
 *
 * 「刷新失败」元信息（S4）：远端路径的 refreshFailed / refreshMessage **只在信封上**
 * （GitStatusData 无此字段）→ http.ts 拆封时已搬到 data 上；兼容路径（未解封）从信封补位。
 */
function unwrapRemoteOp(resp: unknown, fallback: string): GitStatusData {
  if (isStatusData(resp)) return resp
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    throw new Error(sanitizeGitMessage((resp as GitUnavailable).message ?? fallback))
  }
  const inner = (resp as { data?: unknown })?.data
  if (isStatusData(inner)) {
    const d = inner as GitStatusData
    const env = (resp ?? {}) as { refreshFailed?: boolean; refreshMessage?: string }
    if (d.refreshFailed === undefined && env.refreshFailed !== undefined) {
      return { ...d, refreshFailed: env.refreshFailed, refreshMessage: d.refreshMessage ?? env.refreshMessage }
    }
    return d
  }
  throw new Error(`${fallback}：后端未返回 Git 状态`)
}

/** 获取（git fetch）：仅刷新远端认知，不改本地分支与工作区。返回刷新后状态。 */
export async function fetchGitRemote(projectId: number): Promise<GitStatusData> {
  const resp = await apiPost<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/fetch`, {})
  return unwrapRemoteOp(resp, '获取远端状态失败')
}

/** 推送（git push；未设置上游自动 push -u origin HEAD 首推）。返回刷新后状态。 */
export async function pushGitRemote(projectId: number): Promise<GitStatusData> {
  const resp = await apiPost<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/push`, {})
  return unwrapRemoteOp(resp, '推送失败')
}

/** 拉取（git pull --ff-only，仅快进合并；分叉被拒给中文引导）。返回刷新后状态。 */
export async function pullGitRemote(projectId: number): Promise<GitStatusData> {
  const resp = await apiPost<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/pull`, {})
  return unwrapRemoteOp(resp, '拉取失败')
}

/* ------------------------------------------------------------------ *
 * 分支提交分页（需求 04-git-branches 追加）：展开分支 → 每批 50 条，「更多」续载
 * ------------------------------------------------------------------ */

export interface GitCommitInfo {
  /** 提交短哈希（7 位） */
  sha: string
  author: string
  /** 严格 ISO 8601（含时区偏移）；异常缺省为 null */
  date: string | null
  /** 提交标题（首行） */
  subject: string
}

export interface GitCommitListData {
  /** 本页提交（从新到旧） */
  commits: GitCommitInfo[]
  /** 还有更旧的提交未加载（后端 take+1 探测） */
  hasMore: boolean
}

/** 每批条数（后端 GitCommits.DefaultPageSize 同口径，用户 2026-12-02 拍板）。 */
export const GIT_COMMIT_PAGE_SIZE = 50

function isCommitList(resp: unknown): resp is GitCommitListData {
  return !!resp && typeof resp === 'object' && Array.isArray((resp as GitCommitListData).commits)
}

/**
 * 读取某分支的提交一页（skip 为已加载条数偏移）。
 * 失败抛中文原因（404 分支不存在 / 400 非法名 / 200+success=false 设计内不可用），界面行内留痕。
 */
export async function getGitBranchCommits(
  projectId: number, name: string, skip = 0, take = GIT_COMMIT_PAGE_SIZE,
): Promise<GitCommitListData> {
  const qs = `name=${encodeURIComponent(name)}&skip=${skip}&take=${take}`
  const resp = await apiGet<GitCommitListData | GitUnavailable>(
    `/api/projects/${projectId}/git/branches/commits?${qs}`)
  if (isCommitList(resp)) return resp
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    throw new Error(sanitizeGitMessage((resp as GitUnavailable).message ?? '读取提交历史失败'))
  }
  if (isCommitList((resp as { data?: unknown })?.data)) {
    // 防御：http.ts 未解封时兜底取 data
    return (resp as { data: GitCommitListData }).data
  }
  throw new Error('读取提交历史失败：后端未返回 data')
}

/**
 * 提交时间 → 相对时间文案（竞品 GitHub 口径）：刚刚 / x 分钟前 / x 小时前 / x 天内显示「x 天前」，
 * 更早显示绝对日期「YYYY年M月D日」。iso 无效时原样返回（空值返回 ''），不抛。
 */
export function formatCommitTime(iso: string | null | undefined, now: number = Date.now()): string {
  if (!iso) return ''
  const t = Date.parse(iso)
  if (Number.isNaN(t)) return iso
  const diff = now - t
  if (diff < 0) return '刚刚'
  const min = Math.floor(diff / 60_000)
  if (min < 1) return '刚刚'
  if (min < 60) return `${min} 分钟前`
  const hours = Math.floor(min / 60)
  if (hours < 24) return `${hours} 小时前`
  const days = Math.floor(hours / 24)
  if (days <= 30) return `${days} 天前`
  const d = new Date(t)
  return `${d.getFullYear()}年${d.getMonth() + 1}月${d.getDate()}日`
}
