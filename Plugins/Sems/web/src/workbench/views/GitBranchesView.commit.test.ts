import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'

/**
 * 提交行可读性守卫（S13 · 前端布局与可访问性）。
 *
 * 缺陷事实（Plugins/Sems/docs/review-2026-12-05.md：V-08 / P1-7「长作者名静默裁切」）：
 * `.br-commit__author` 无 max-width / 省略号 / title，父级 `.br-list{overflow:hidden}`
 * → 超长作者名被直接切掉，用户看不到是谁。
 *
 * 修法分两半：「限宽 + 省略号」是 scoped CSS（单测环境不注入样式，无法断言），
 * 本文件只锁**可断言的那一半** —— 作者名带 `title`（悬浮显示全名），
 * 这是「用户仍能看见是谁」的唯一运行时凭据；日期列同理保留绝对日期 title。
 */

const gitApiMock = vi.hoisted(() => ({
  getGitBranches: vi.fn(),
  getGitBranchCommits: vi.fn(),
  createGitBranch: vi.fn(),
  switchGitBranch: vi.fn(),
  deleteGitBranch: vi.fn(),
  formatCommitTime: vi.fn((iso: string | null) => (iso ? '3 天前' : '')),
  GIT_COMMIT_PAGE_SIZE: 50,
}))
vi.mock('../../gitApi', () => gitApiMock)

const storeMock = vi.hoisted(() => ({
  currentProject: vi.fn(() => ({ id: 1, name: 'demo', path: 'demo-repo' })),
}))
vi.mock('../workbenchStore', () => storeMock)

vi.mock('../../confirm', () => ({ confirmDialog: vi.fn(async () => true) }))
vi.mock('../../toast', () => ({ showToast: vi.fn() }))

import GitBranchesView from './GitBranchesView.vue'

/** 超长作者名：真实 git author 字段（姓名 + 邮箱）常超 30 字符。 */
const LONG_AUTHOR = 'zhangwei-with-a-very-long-name@example.com'
const COMMIT_DATE = '2026-12-02T10:00:00Z'

async function mountBranches(): Promise<VueWrapper> {
  gitApiMock.getGitBranches.mockResolvedValue({
    available: true,
    data: {
      branches: [{ name: 'main', current: true, head: 'abc1234' }],
      detached: false,
    },
  })
  gitApiMock.getGitBranchCommits.mockResolvedValue({
    commits: [
      { sha: 'aaa1111', author: LONG_AUTHOR, date: COMMIT_DATE, subject: 'feat: 提交标题' },
    ],
    hasMore: false,
  })
  const w = mount(GitBranchesView)
  await flushPromises()
  return w
}

describe('提交行可读性（GitBranchesView）', () => {
  it('作者名带 title（悬浮显示全名），长名不再被静默切掉', async () => {
    const w = await mountBranches()

    // 展开分支 → 拉提交列表
    await w.get('[data-test="branch-toggle:main"]').trigger('click')
    await flushPromises()

    const author = w.get('.br-commit__author')
    expect(author.text()).toBe(LONG_AUTHOR)
    expect(author.attributes('title')).toBe(LONG_AUTHOR)
  })

  it('日期列保留绝对日期 title（>30 天切绝对日期时仍可查确切时间）', async () => {
    const w = await mountBranches()

    await w.get('[data-test="branch-toggle:main"]').trigger('click')
    await flushPromises()

    const time = w.get('.br-commit__time')
    expect(time.attributes('title')).toBe(COMMIT_DATE)
  })
})
