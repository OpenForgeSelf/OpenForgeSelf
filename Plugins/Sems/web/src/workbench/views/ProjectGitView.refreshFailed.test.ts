import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'

/**
 * 「写成功但状态刷新失败」的界面消费守卫 · 远端面板（S4 写与读解耦 · 前端侧）。
 *
 * 与分支面板（GitBranchesView.refreshFailed.test.ts）同源缺陷，不同表现：
 * 后端远端路径的 refreshFailed / refreshMessage **只在信封上**
 * （GitStatusData 无此字段）→ http.ts 拆封时已把它们搬到 data 上；
 * 回读失败时 data 是**兜底状态**（两组空分组、计数全空）→
 * 直接铺上去用户看到「0 项待提交」「无变更」，误以为远端没推上去。
 *
 * 本文件锁两条：
 *  1. 远端写操作回读失败 → 提示「已提交，但状态刷新失败：<原因>」+ 单独再刷一次状态；
 *  2. 正常路径 → 照旧走「成功」文案，**不多发**状态请求。
 *
 * 命名必须是 *.test.ts（宿主 vitest 的 exclude 把 *.spec.ts 静默跳过）。
 */

const gitApiMock = vi.hoisted(() => ({
  getGitStatus: vi.fn(),
  fetchGitRemote: vi.fn(),
  pushGitRemote: vi.fn(),
  pullGitRemote: vi.fn(),
  // 写与读解耦（S4）：面板消费 refreshFailed / refreshMessage（真实实现见 gitApi.ts）
  refreshFailedOf: (d: { refreshFailed?: boolean } | undefined) => d?.refreshFailed === true,
  refreshMessageOf: (d: { refreshMessage?: string } | undefined, fallback: string) =>
    (d?.refreshMessage ?? '').replace(/^已[^，]*，但状态刷新失败：/, '') || fallback,
}))
vi.mock('../../gitApi', () => gitApiMock)

const storeMock = vi.hoisted(() => ({
  currentProject: vi.fn(() => ({ id: 1, name: 'demo', path: 'demo-repo' })),
  go: vi.fn(),
}))
vi.mock('../workbenchStore', () => storeMock)

vi.mock('../../confirm', () => ({ confirmDialog: vi.fn(async () => true) }))

const toastMock = vi.hoisted(() => ({ showToast: vi.fn() }))
vi.mock('../../toast', () => ({ showToast: toastMock.showToast }))

/** 分支管理页签本次不涉及，替身避免拉起整条 GitBranchesView 依赖链 */
vi.mock('./GitBranchesView.vue', () => ({
  default: { name: 'GitBranchesView', template: '<div class="git-branches-stub" />' },
}))

import ProjectGitView from './ProjectGitView.vue'

/** 最小可用 Git 状态（两组空变更 + 上游，用于解锁「获取」按钮）。 */
function status() {
  return {
    isGitRepo: true,
    branch: 'main',
    head: 'abc1234',
    upstream: 'origin/main',
    ahead: 1,
    behind: 0,
    groups: [
      { key: 'unstaged', label: '更改', count: 0, tree: [] },
      { key: 'staged', label: '暂存的更改', count: 0, tree: [] },
    ],
    truncated: false,
  }
}

beforeEach(() => {
  vi.clearAllMocks()
  gitApiMock.getGitStatus.mockResolvedValue({ available: true, data: status() })
})

describe('写成功但状态刷新失败 · 远端面板（ProjectGitView）', () => {
  it('获取回读失败：提示「已提交，但状态刷新失败」+ 单独再刷一次状态', async () => {
    // 后端兜底状态：两组空分组、计数全空（refreshFailed=true）
    gitApiMock.fetchGitRemote.mockResolvedValue({
      ...status(),
      groups: [],
      refreshFailed: true,
      refreshMessage: '已fetch，但状态刷新失败：boom。请手动刷新 Git 状态后确认。',
    })
    const w = mount(ProjectGitView)
    await flushPromises()
    const before = gitApiMock.getGitStatus.mock.calls.length

    await w.get('[data-test="git-fetch-btn"]').trigger('click')
    await flushPromises()

    const warned = toastMock.showToast.mock.calls.find((c) => c[1] === 'warning')
    expect(warned, '回读失败必须走 warning 提示').toBeTruthy()
    expect(String(warned![0])).toContain('已提交')
    expect(String(warned![0])).toContain('状态刷新失败')
    // 不得出现「获取失败」这类把已落地的写说成失败的文案
    expect(toastMock.showToast.mock.calls.some((c) => String(c[0]).includes('获取失败'))).toBe(false)
    expect(
      gitApiMock.getGitStatus.mock.calls.length,
      '回读失败后必须单独再刷一次状态',
    ).toBe(before + 1)
  })

  it('正常路径（无 refreshFailed）：走「成功」文案，且不多发状态请求', async () => {
    gitApiMock.fetchGitRemote.mockResolvedValue(status())
    const w = mount(ProjectGitView)
    await flushPromises()
    const before = gitApiMock.getGitStatus.mock.calls.length

    await w.get('[data-test="git-fetch-btn"]').trigger('click')
    await flushPromises()

    expect(toastMock.showToast.mock.calls.some((c) => c[1] === 'warning'), '正常路径不得报刷新失败').toBe(false)
    expect(toastMock.showToast.mock.calls.some((c) => String(c[0]).includes('已获取'))).toBe(true)
    expect(gitApiMock.getGitStatus.mock.calls.length, '正常路径不得额外多发状态请求').toBe(before)
  })
})
