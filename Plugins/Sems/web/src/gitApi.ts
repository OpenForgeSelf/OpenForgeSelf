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

export async function getGitStatus(projectId: number): Promise<GitStatusResult> {
  // http.ts request() 已解封 {success, data} → data（G-AC1.1）；success=false 无 data 字段时原样透传。
  const resp = await apiGet<GitStatusData | GitUnavailable>(`/api/projects/${projectId}/git/status`)
  if (resp && typeof resp === 'object' && Array.isArray((resp as GitStatusData).groups)) {
    return { available: true, data: resp as GitStatusData }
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
