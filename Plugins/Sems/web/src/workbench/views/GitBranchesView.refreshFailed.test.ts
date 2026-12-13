import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'

/**
 * 「写成功但状态刷新失败」的界面消费守卫 · 分支面板（S4 写与读解耦 · 前端侧）。
 *
 * 缺陷事实（Plugins/Sems/TODO.md ·【P1·前端】S4 新增响应字段 refreshFailed 尚无消费方）：
 * 后端已把「写命令已落地、但操作后的回读失败」改成 success=true + refreshFailed=true
 * （旧行为：回读失败 → success=false → 用户以为写没生效 → 重试拿 409「分支已存在」）。
 * 但前端不识别 refreshFailed：后端此时返回的 data 是**兜底空列表**，
 * 直接铺到界面上 → 用户看到「0 个分支」，误以为分支没建上（真去重试 → 409）。
 *
 * 本文件锁三条：
 *  1. 分支写操作回读失败 → toast 明确告知「已提交，但状态刷新失败：<原因>」；
 *  2. 该场景下**单独再触发一次**列表刷新（GET /git/branches），用真实列表覆盖兜底空列表；
 *  3. 正常路径（refreshFailed 缺省 / false）→ 照旧走「成功」文案，**不多发**刷新请求。
 *
 * 命名必须是 *.test.ts（宿主 vitest 的 exclude 把 *.spec.ts 静默跳过）。
 */

const gitApiMock = vi.hoisted(() => ({
  getGitBranches: vi.fn(),
  getGitBranchCommits: vi.fn(),
  createGitBranch: vi.fn(),
  switchGitBranch: vi.fn(),
  deleteGitBranch: vi.fn(),
  formatCommitTime: vi.fn((iso: string | null) => (iso ? '3 天前' : '')),
  GIT_COMMIT_PAGE_SIZE: 50,
  // 写与读解耦（S4）：面板消费 refreshFailed / refreshMessage（真实实现见 gitApi.ts）
  refreshFailedOf: (d: { refreshFailed?: boolean } | undefined) => d?.refreshFailed === true,
  refreshMessageOf: (d: { refreshMessage?: string } | undefined, fallback: string) =>
    (d?.refreshMessage ?? '').replace(/^已[^，]*，但状态刷新失败：/, '') || fallback,
}))
vi.mock('../../gitApi', () => gitApiMock)

const storeMock = vi.hoisted(() => ({
  currentProject: vi.fn(() => ({ id: 1, name: 'demo', path: 'demo-repo' })),
}))
vi.mock('../workbenchStore', () => storeMock)

vi.mock('../../confirm', () => ({ confirmDialog: vi.fn(async () => true) }))

const toastMock = vi.hoisted(() => ({ showToast: vi.fn() }))
vi.mock('../../toast', () => ({ showToast: toastMock.showToast }))

import GitBranchesView from './GitBranchesView.vue'

/** 分支列表夹具（正常路径：main 为当前分支）。 */
function branchList(current = 'main') {
  return {
    branches: [
      { name: 'main', current: current === 'main', head: 'aaa1111' },
      { name: 'feature/x', current: current === 'feature/x', head: 'bbb2222' },
    ],
    detached: false,
  }
}

beforeEach(() => {
  vi.clearAllMocks()
  gitApiMock.getGitBranchCommits.mockResolvedValue({ commits: [], hasMore: false })
  gitApiMock.getGitBranches.mockResolvedValue({ available: true, data: branchList() })
})

describe('写成功但状态刷新失败 · 分支面板（GitBranchesView）', () => {
  it('创建分支回读失败：提示「已提交，但状态刷新失败」+ 单独再刷一次列表', async () => {
    // 后端兜底值：写已落地，但 branches 是空列表（refreshFailed=true）
    gitApiMock.createGitBranch.mockResolvedValue({
      branches: [],
      detached: false,
      refreshFailed: true,
      refreshMessage: '已创建分支，但状态刷新失败：git 退出码 128。请手动刷新分支列表后确认。',
    })
    const w = mount(GitBranchesView)
    await flushPromises()
    const before = gitApiMock.getGitBranches.mock.calls.length

    await w.get('[data-test="branch-name-input"]').setValue('dev')
    await w.get('[data-test="branch-create-btn"]').trigger('click')
    await flushPromises()

    // 提示必须说清「已提交」（写成功）而不是「失败」
    const warned = toastMock.showToast.mock.calls.find((c) => c[1] === 'warning')
    expect(warned, '回读失败必须走 warning 提示').toBeTruthy()
    expect(String(warned![0])).toContain('已提交')
    expect(String(warned![0])).toContain('状态刷新失败')
    // 不得出现「创建分支失败」这类把已落地的写说成失败的文案
    expect(toastMock.showToast.mock.calls.some((c) => String(c[0]).includes('创建分支失败'))).toBe(false)

    // 单独再触发一次列表刷新（真实列表覆盖兜底空列表）
    expect(
      gitApiMock.getGitBranches.mock.calls.length,
      '回读失败后必须单独再刷一次列表',
    ).toBe(before + 1)
  })

  it('切换分支回读失败：同样提示 + 单独再刷一次列表', async () => {
    gitApiMock.switchGitBranch.mockResolvedValue({
      branches: [],
      detached: false,
      refreshFailed: true,
      refreshMessage: '已切换分支，但状态刷新失败：boom。请手动刷新分支列表后确认。',
    })
    const w = mount(GitBranchesView)
    await flushPromises()
    const before = gitApiMock.getGitBranches.mock.calls.length

    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await flushPromises()

    const warned = toastMock.showToast.mock.calls.find((c) => c[1] === 'warning')
    expect(warned, '回读失败必须走 warning 提示').toBeTruthy()
    expect(String(warned![0])).toContain('已提交')
    expect(gitApiMock.getGitBranches.mock.calls.length).toBe(before + 1)
  })

  it('正常路径（无 refreshFailed）：走「成功」文案，且不多发刷新请求', async () => {
    gitApiMock.switchGitBranch.mockResolvedValue(branchList('feature/x'))
    const w = mount(GitBranchesView)
    await flushPromises()
    const before = gitApiMock.getGitBranches.mock.calls.length

    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await flushPromises()

    expect(toastMock.showToast.mock.calls.some((c) => c[1] === 'warning'), '正常路径不得报刷新失败').toBe(false)
    expect(
      toastMock.showToast.mock.calls.some((c) => String(c[0]).includes('已切换到分支')),
      '正常路径仍走成功文案',
    ).toBe(true)
    expect(
      gitApiMock.getGitBranches.mock.calls.length,
      '正常路径不得额外多发刷新请求',
    ).toBe(before)
  })
})
