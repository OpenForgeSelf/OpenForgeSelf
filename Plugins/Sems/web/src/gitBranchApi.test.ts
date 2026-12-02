/**
 * 分支管理 API 语义测试（需求 04-git-branches）：
 * 列表沿用「设计内不可用 → available=false + reason」口径（同 getGitStatus）；
 * 写操作把 success=false（HTTP 200 设计内不可用）转成抛错，供界面统一 catch 留痕；
 * 删除走 query 参数并对含 / 的分支名做 URL 编码；取消确认 → 一个请求都不发。
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  createGitBranch, deleteGitBranch, getGitBranches, switchGitBranch,
  type GitBranchListData,
} from './gitApi'
import { apiDelete, apiGet, apiPost } from './http'
import { deleteBranchMessage, runWithConfirm } from './confirmOps'

vi.mock('./http', () => ({
  apiGet: vi.fn(),
  apiPost: vi.fn(),
  apiDelete: vi.fn(),
}))

const list: GitBranchListData = {
  branches: [
    { name: 'main', current: true, head: 'abc1234' },
    { name: 'feature/x', current: false, head: 'def5678' },
  ],
  detached: false,
}

afterEach(() => {
  vi.mocked(apiGet).mockReset()
  vi.mocked(apiPost).mockReset()
  vi.mocked(apiDelete).mockReset()
})

describe('getGitBranches', () => {
  it('成功体（已解封 data）→ available=true', async () => {
    vi.mocked(apiGet).mockResolvedValue(list)
    const r = await getGitBranches(1)
    expect(r.available).toBe(true)
    expect(r.data?.branches).toHaveLength(2)
    expect(r.data?.branches[0].current).toBe(true)
  })

  it('非 git 仓库（success=false 无 data）→ available=false + 原因', async () => {
    vi.mocked(apiGet).mockResolvedValue({ success: false, message: '该目录不是 Git 仓库' })
    const r = await getGitBranches(1)
    expect(r.available).toBe(false)
    expect(r.reason).toContain('不是 Git 仓库')
  })

  it('后端未返回分支数据 → 抛错', async () => {
    vi.mocked(apiGet).mockResolvedValue(undefined)
    await expect(getGitBranches(1)).rejects.toThrow('后端未返回')
  })

  it('请求路径为 /api/projects/{id}/git/branches', async () => {
    vi.mocked(apiGet).mockResolvedValue(list)
    await getGitBranches(42)
    expect(vi.mocked(apiGet)).toHaveBeenCalledWith('/api/projects/42/git/branches')
  })
})

describe('写操作拆包', () => {
  it('createGitBranch 成功返回最新列表，POST 体含 name/checkout', async () => {
    vi.mocked(apiPost).mockResolvedValue(list)
    const r = await createGitBranch(1, 'dev', false)
    expect(r.branches.map((b) => b.name)).toEqual(['main', 'feature/x'])
    expect(vi.mocked(apiPost)).toHaveBeenCalledWith('/api/projects/1/git/branches', { name: 'dev', checkout: false })
  })

  it('createGitBranch 撞 HTTP 200 + success=false → 抛中文原因', async () => {
    vi.mocked(apiPost).mockResolvedValue({ success: false, message: '该目录不是 Git 仓库' })
    await expect(createGitBranch(1, 'dev', false)).rejects.toThrow('不是 Git 仓库')
  })

  it('createGitBranch 撞 409（http.ts 已抛）→ 原因原样上抛', async () => {
    vi.mocked(apiPost).mockRejectedValue(new Error('请求失败(409): 分支已存在：创建分支失败，目标分支名已被占用。'))
    await expect(createGitBranch(1, 'main', false)).rejects.toThrow('分支已存在')
  })

  it('switchGitBranch 走 /git/branches/switch', async () => {
    vi.mocked(apiPost).mockResolvedValue(list)
    await switchGitBranch(7, 'dev')
    expect(vi.mocked(apiPost)).toHaveBeenCalledWith('/api/projects/7/git/branches/switch', { name: 'dev' })
  })

  it('deleteGitBranch 对含 / 的分支名做 URL 编码', async () => {
    vi.mocked(apiDelete).mockResolvedValue(list)
    await deleteGitBranch(3, 'feature/x')
    expect(vi.mocked(apiDelete)).toHaveBeenCalledWith('/api/projects/3/git/branches?name=feature%2Fx')
  })

  it('兼容未解封 envelope（防御 http.ts 行为变化）', async () => {
    vi.mocked(apiPost).mockResolvedValue({ success: true, data: list } as never)
    const r = await createGitBranch(1, 'dev', true)
    expect(r.branches).toHaveLength(2)
  })
})

describe('删除分支确认编排', () => {
  it('确认文案写明安全删除语义', () => {
    const msg = deleteBranchMessage('dev')
    expect(msg).toContain('dev')
    expect(msg).toContain('安全删除')
    expect(msg).toContain('未合并')
  })

  it('用户取消 → 一个请求都不发', async () => {
    const action = vi.fn()
    const r = await runWithConfirm({
      title: '删除分支',
      message: deleteBranchMessage('dev'),
      confirm: async () => false,
      action,
    })
    expect(r.outcome).toBe('cancelled')
    expect(action).not.toHaveBeenCalled()
  })

  it('确认 → 执行并回传数据', async () => {
    const r = await runWithConfirm({
      title: '删除分支',
      message: deleteBranchMessage('dev'),
      confirm: async () => true,
      action: async () => list,
    })
    expect(r.outcome).toBe('done')
    expect(r.data).toBe(list)
  })
})
