/**
 * gitApi 语义测试：成功体解封 data；设计内不可用（HTTP 200 + success=false，无 data 字段）
 * 返回 available=false + reason（G-AC1.2）；异常路径抛错。
 * 远端同步（需求 05）：fetch/push/pull 成功解封刷新后状态；success=false（含被拒/分叉/认证分类文案）转抛。
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import {
  getGitStatus, fetchGitRemote, pushGitRemote, pullGitRemote,
  type GitStatusData,
} from './gitApi'
import { apiGet, apiPost } from './http'

vi.mock('./http', () => ({ apiGet: vi.fn(), apiPost: vi.fn() }))

const data: GitStatusData = {
  isGitRepo: true,
  branch: 'main',
  head: 'abc1234',
  upstream: 'origin/main',
  ahead: 2,
  behind: 3,
  groups: [
    { key: 'unstaged', label: '更改', count: 1, tree: [{ type: 'file', name: 'a.ts', status: 'M' }] },
    { key: 'staged', label: '暂存的更改', count: 0, tree: [] },
  ],
  truncated: false,
}

/** 无上游变体：契约字段为 null（前端据此隐藏 ↑↓ 徽标），不应被视为「不可用」。 */
const dataNoUpstream: GitStatusData = {
  ...data,
  upstream: null,
  ahead: null,
  behind: null,
}

afterEach(() => {
  vi.mocked(apiGet).mockReset()
  vi.mocked(apiPost).mockReset()
})

describe('getGitStatus', () => {
  it('成功体（http.ts 已解封的 data）→ available=true', async () => {
    vi.mocked(apiGet).mockResolvedValue(data)
    const r = await getGitStatus(1)
    expect(r.available).toBe(true)
    expect(r.data?.branch).toBe('main')
    expect(r.data?.groups).toHaveLength(2)
    expect(r.data?.groups.map((g) => g.label)).toEqual(['更改', '暂存的更改'])
  })

  it('非 git 仓库（success=false 无 data）→ available=false + 原因', async () => {
    vi.mocked(apiGet).mockResolvedValue({
      success: false,
      message: '该项目不是 Git 仓库：可在项目根执行 git init 后重试',
    })
    const r = await getGitStatus(1)
    expect(r.available).toBe(false)
    expect(r.reason).toContain('不是 Git 仓库')
    expect(r.data).toBeUndefined()
  })

  it('后端未返回 data → 抛错', async () => {
    vi.mocked(apiGet).mockResolvedValue(undefined)
    await expect(getGitStatus(1)).rejects.toThrow('后端未返回 data')
  })

  it('网络/5xx 异常 → 向上抛', async () => {
    vi.mocked(apiGet).mockRejectedValue(new Error('请求失败(500): boom'))
    await expect(getGitStatus(1)).rejects.toThrow('boom')
  })

  it('请求路径为 /api/projects/{id}/git/status', async () => {
    vi.mocked(apiGet).mockResolvedValue(data)
    await getGitStatus(42)
    expect(vi.mocked(apiGet)).toHaveBeenCalledWith('/api/projects/42/git/status')
  })

  it('兼容未解封 envelope（防御 http.ts 行为变化）→ available=true', async () => {
    vi.mocked(apiGet).mockResolvedValue({ success: true, data } as never)
    const r = await getGitStatus(1)
    expect(r.available).toBe(true)
    expect(r.data?.branch).toBe('main')
  })
})

describe('远端同步 fetch/push/pull（需求 05-git-remote）', () => {
  it.each([
    ['fetchGitRemote', fetchGitRemote, '/api/projects/7/git/fetch'],
    ['pushGitRemote', pushGitRemote, '/api/projects/7/git/push'],
    ['pullGitRemote', pullGitRemote, '/api/projects/7/git/pull'],
  ])('%s：POST 正确路径并解封刷新后状态', async (_name, fn, path) => {
    vi.mocked(apiPost).mockResolvedValue(data)
    const fresh = await fn(7)
    expect(fresh.branch).toBe('main')
    expect(fresh.upstream).toBe('origin/main')
    expect(fresh.ahead).toBe(2)
    expect(fresh.behind).toBe(3)
    expect(vi.mocked(apiPost)).toHaveBeenCalledWith(path, {})
  })

  it.each([
    ['fetchGitRemote', fetchGitRemote],
    ['pushGitRemote', pushGitRemote],
    ['pullGitRemote', pullGitRemote],
  ])('%s：success=false（设计内不可用）→ 抛后端中文分类文案', async (_name, fn) => {
    vi.mocked(apiPost).mockResolvedValue({
      success: false,
      message: '推送被拒绝：远端有本地没有的新提交。请先拉取（Pull）合并后再推送。',
    })
    await expect(fn(1)).rejects.toThrow('推送被拒绝')
  })

  it.each([
    ['fetchGitRemote', fetchGitRemote],
    ['pushGitRemote', pushGitRemote],
    ['pullGitRemote', pullGitRemote],
  ])('%s：无上游状态（upstream/ahead/behind 为 null）原样可用，不误判为不可用', async (_name, fn) => {
    vi.mocked(apiPost).mockResolvedValue(dataNoUpstream)
    const fresh = await fn(1)
    expect(fresh.upstream).toBeNull()
    expect(fresh.ahead).toBeNull()
    expect(fresh.behind).toBeNull()
  })

  it.each([
    ['fetchGitRemote', fetchGitRemote, '获取远端状态失败'],
    ['pushGitRemote', pushGitRemote, '推送失败'],
    ['pullGitRemote', pullGitRemote, '拉取失败'],
  ])('%s：后端未返回状态 → 抛带操作名的兜底文案', async (_name, fn, fallback) => {
    vi.mocked(apiPost).mockResolvedValue(undefined)
    await expect(fn(1)).rejects.toThrow(fallback)
  })

  it('网络/5xx 异常 → 向上抛', async () => {
    vi.mocked(apiPost).mockRejectedValue(new Error('请求失败(500): boom'))
    await expect(pushGitRemote(1)).rejects.toThrow('boom')
  })
})
