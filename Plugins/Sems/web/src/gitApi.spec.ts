/**
 * gitApi 语义测试：成功体解封 data；设计内不可用（HTTP 200 + success=false，无 data 字段）
 * 返回 available=false + reason（G-AC1.2）；异常路径抛错。
 */
import { afterEach, describe, expect, it, vi } from 'vitest'
import { getGitStatus, type GitStatusData } from './gitApi'
import { apiGet } from './http'

vi.mock('./http', () => ({ apiGet: vi.fn() }))

const data: GitStatusData = {
  isGitRepo: true,
  branch: 'main',
  head: 'abc1234',
  groups: [
    { key: 'unstaged', label: '更改', count: 1, tree: [{ type: 'file', name: 'a.ts', status: 'M' }] },
    { key: 'staged', label: '暂存的更改', count: 0, tree: [] },
  ],
  truncated: false,
}

afterEach(() => {
  vi.mocked(apiGet).mockReset()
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
