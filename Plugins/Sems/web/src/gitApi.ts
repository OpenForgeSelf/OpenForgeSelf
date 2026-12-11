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

export async function getGitStatus(projectId: number): Promise<GitStatusResult> {
  // http.ts request() 已解封 {success, data} → data（G-AC1.1）；success=false 无 data 字段时原样透传。
  const resp = await apiGet<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/status`)
  if (isStatusData(resp)) {
    return { available: true, data: resp }
  }
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    return { available: false, reason: (resp as GitUnavailable).message ?? 'Git 状态不可用' }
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

/** 写操作统一拆包：成功返回刷新后的列表；success=false（200 设计内不可用）转抛中文原因。 */
function unwrapBranchOp(resp: unknown, fallback: string): GitBranchListData {
  if (isBranchList(resp)) return resp
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    throw new Error((resp as GitUnavailable).message ?? fallback)
  }
  if (isBranchList((resp as { data?: unknown })?.data)) {
    return (resp as { data: GitBranchListData }).data
  }
  throw new Error(`${fallback}：后端未返回分支数据`)
}

export async function getGitBranches(projectId: number): Promise<GitBranchListResult> {
  const resp = await apiGet<GitBranchListData | GitUnavailable>(`/api/projects/${projectId}/git/branches`)
  if (isBranchList(resp)) return { available: true, data: resp }
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    return { available: false, reason: (resp as GitUnavailable).message ?? 'Git 分支不可用' }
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

/** 远端操作统一拆包：成功返回刷新后状态；success=false 转抛后端中文分类文案。 */
function unwrapRemoteOp(resp: unknown, fallback: string): GitStatusData {
  if (isStatusData(resp)) return resp
  if (resp && typeof resp === 'object' && (resp as GitUnavailable).success === false) {
    throw new Error((resp as GitUnavailable).message ?? fallback)
  }
  if (isStatusData((resp as { data?: unknown })?.data)) {
    // 防御：http.ts 未解封时兜底取 data
    return (resp as { data: GitStatusData }).data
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
    throw new Error((resp as GitUnavailable).message ?? '读取提交历史失败')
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
