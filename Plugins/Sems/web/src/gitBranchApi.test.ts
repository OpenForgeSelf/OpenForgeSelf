/**
 * 分支管理 API 语义测试（需求 04-git-branches）：
 * 列表沿用「设计内不可用 → available=false + reason」口径（同 getGitStatus）；
 * 写操作把 success=false（HTTP 200 设计内不可用）转成抛错，供界面统一 catch 留痕；
 * 删除走 query 参数并对含 / 的分支名做 URL 编码；取消确认 → 一个请求都不发。
 * 提交分页（需求 04 追加）：query 参数 name/skip/take、success=false 转抛、相对时间文案边界。
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  createGitBranch, deleteGitBranch, formatCommitTime, getGitBranches, getGitBranchCommits, switchGitBranch,
  GIT_COMMIT_PAGE_SIZE,
  type GitBranchListData, type GitCommitListData,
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

/* ---------------- 提交分页（需求 04 追加） ---------------- */

const commitPage: GitCommitListData = {
  commits: [
    { sha: 'a1b2c3d', author: 't', date: '2026-12-02T10:00:00+08:00', subject: 'feat: 页签化' },
    { sha: '9f8e7d6', author: 'lily', date: null, subject: 'fix: 修一个 bug' },
  ],
  hasMore: true,
}

describe('getGitBranchCommits', () => {
  it('默认每批 50，query 带 name/skip/take 且分支名 URL 编码', async () => {
    vi.mocked(apiGet).mockResolvedValue(commitPage)
    const r = await getGitBranchCommits(42, 'feature/x', 50)
    expect(GIT_COMMIT_PAGE_SIZE).toBe(50)
    expect(vi.mocked(apiGet)).toHaveBeenCalledWith(
      '/api/projects/42/git/branches/commits?name=feature%2Fx&skip=50&take=50')
    expect(r.commits).toHaveLength(2)
    expect(r.hasMore).toBe(true)
    expect(r.commits[1].date).toBeNull()
  })

  it('后端 success=false（设计内不可用）→ 抛中文原因', async () => {
    vi.mocked(apiGet).mockResolvedValue({ success: false, message: '该目录不是 Git 仓库' })
    await expect(getGitBranchCommits(1, 'main')).rejects.toThrow('不是 Git 仓库')
  })

  it('兼容未解封 envelope（防御 http.ts 行为变化）', async () => {
    vi.mocked(apiGet).mockResolvedValue({ success: true, data: commitPage } as never)
    const r = await getGitBranchCommits(1, 'main')
    expect(r.commits).toHaveLength(2)
  })

  it('后端未返回提交数据 → 抛错', async () => {
    vi.mocked(apiGet).mockResolvedValue(undefined)
    await expect(getGitBranchCommits(1, 'main')).rejects.toThrow('后端未返回')
  })
})

describe('formatCommitTime', () => {
  const now = Date.parse('2026-12-02T12:00:00Z')

  it('空值 → 空串；非法 ISO → 原样返回', () => {
    expect(formatCommitTime(null, now)).toBe('')
    expect(formatCommitTime(undefined, now)).toBe('')
    expect(formatCommitTime('not-a-date', now)).toBe('not-a-date')
  })

  it('GitHub 口径：刚刚 / 分钟前 / 小时前 / 天前', () => {
    expect(formatCommitTime(new Date(now - 30_000).toISOString(), now)).toBe('刚刚')
    expect(formatCommitTime(new Date(now + 60_000).toISOString(), now)).toBe('刚刚') // 未来时间兜底
    expect(formatCommitTime(new Date(now - 5 * 60_000).toISOString(), now)).toBe('5 分钟前')
    expect(formatCommitTime(new Date(now - 2 * 3600_000).toISOString(), now)).toBe('2 小时前')
    expect(formatCommitTime(new Date(now - 3 * 86400_000).toISOString(), now)).toBe('3 天前')
    expect(formatCommitTime(new Date(now - 30 * 86400_000).toISOString(), now)).toBe('30 天前')
  })

  it('超过 30 天 → 绝对日期 YYYY年M月D日', () => {
    expect(formatCommitTime(new Date(now - 31 * 86400_000).toISOString(), now))
      .toMatch(/^\d{4}年\d{1,2}月\d{1,2}日$/)
  })
})
