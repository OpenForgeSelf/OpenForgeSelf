/**
 * Git 状态栏 HTTP（第六栏，只读，需求 03-git-panel）。
 * 成功体 { success, data } 经 http.ts 解封 → data；设计内不可用（非 git 仓库 / 未装 git /
 * 超时）HTTP 200 + { success: false, message } 没有 data 字段 → 原样返回，可区分（G-AC1.2）。
 * 本模块零写操作（G-AC2）。
 */
import { apiGet } from './http'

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

interface GitStatusEnvelope {
  success?: boolean
  data?: GitStatusData
  message?: string
}

export interface GitStatusResult {
  /** true = data 可用；false = 设计内不可用，见 reason */
  available: boolean
  reason?: string
  data?: GitStatusData
}

export async function getGitStatus(projectId: number): Promise<GitStatusResult> {
  const resp = await apiGet<GitStatusEnvelope>(`/api/projects/${projectId}/git/status`)
  if (resp && typeof resp === 'object' && resp.data) {
    return { available: true, data: resp.data }
  }
  if (resp && typeof resp === 'object' && resp.success === false) {
    return { available: false, reason: resp.message ?? 'Git 状态不可用' }
  }
  throw new Error('读取 Git 状态失败：后端未返回 data')
}
