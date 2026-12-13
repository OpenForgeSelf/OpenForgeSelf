import { describe, expect, it, vi, afterEach } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import type { GitStatusData } from '../../gitApi'

/**
 * 页签可访问性 + 反馈范式守卫（S13 · 前端布局与可访问性）。
 *
 * 缺陷事实（Plugins/Sems/docs/review-2026-12-05.md：P2-3 页签缺 aria-controls/roving tabindex、
 * P2-12 反馈范式分裂 —— 远端结果用页内 opNote、同页分支管理用 showToast）：
 *  - 页签缺 `aria-controls` / roving `tabindex`（实测两个页签都在 Tab 序）；
 *  - 同一页两套反馈范式。
 *
 * 本文件锁四条：
 *  1. roving tabindex：只有选中页签 `tabindex="0"`，其余 `"-1"`（Tab 序只经过一个页签）；
 *  2. `aria-controls`：每个页签的 `aria-controls` 指向**真实存在**的面板 id（面板常驻 DOM，不悬空）；
 *  3. 面板回标：面板 `role="tabpanel"` 且 `aria-labelledby` 指回对应页签 id；
 *  4. 方向键：←/→ 在页签间循环切换并把焦点移到新选中页签（WAI-ARIA tabs 模式）。
 * 另锁反馈范式统一：远端成功走 toast（不再有页内成功提示块），失败页内常驻留痕 + toast 错误提示。
 *
 * 判据落在渲染后的 DOM（属性 / 焦点 / toast 调用），不是内部变量 —— 与其它插件组件测同法。
 */

/** 后端入口替身（vi.hoisted：mock 工厂先于 import 执行，不能引用顶层 const） */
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

/** toast 替身：断言反馈范式统一（远端结果走 toast，与分支管理一致） */
const toastMock = vi.hoisted(() => ({ showToast: vi.fn() }))
vi.mock('../../toast', () => ({ showToast: toastMock.showToast }))

/** 分支管理页签本次不涉及，替身避免拉起整条 GitBranchesView 依赖链 */
vi.mock('./GitBranchesView.vue', () => ({
  default: { name: 'GitBranchesView', template: '<div class="git-branches-stub" />' },
}))

import ProjectGitView from './ProjectGitView.vue'

/** 最小可用 Git 状态（两组空变更 + 上游，用于解锁「获取」按钮）。 */
function status(): GitStatusData {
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

let wrapper: VueWrapper | null = null

/** attachTo: document.body —— 焦点断言要求元素在文档内（jsdom）。 */
async function mountGitView(): Promise<VueWrapper> {
  gitApiMock.getGitStatus.mockResolvedValue({ available: true, data: status() })
  wrapper = mount(ProjectGitView, { attachTo: document.body })
  await flushPromises()
  return wrapper
}

afterEach(() => {
  wrapper?.unmount()
  wrapper = null
  toastMock.showToast.mockClear()
})

describe('页签可访问性（ProjectGitView）', () => {
  it('roving tabindex：只有选中页签在 Tab 序（0），未选中为 -1', async () => {
    const w = await mountGitView()

    const changes = w.get('[data-test="git-tab-changes"]')
    const branches = w.get('[data-test="git-tab-branches"]')

    expect(changes.attributes('tabindex')).toBe('0')
    expect(branches.attributes('tabindex')).toBe('-1')
    expect(changes.attributes('aria-selected')).toBe('true')
    expect(branches.attributes('aria-selected')).toBe('false')

    // 切到分支管理后 roving 位置互换
    await branches.trigger('click')
    await flushPromises()

    expect(branches.attributes('tabindex')).toBe('0')
    expect(changes.attributes('tabindex')).toBe('-1')
    expect(branches.attributes('aria-selected')).toBe('true')
  })

  it('aria-controls 指向真实存在的面板 id，且面板回标 aria-labelledby', async () => {
    const w = await mountGitView()

    const pairs: Array<[string, string, string]> = [
      ['git-tab-changes', 'git-panel-changes', 'git-tab-changes'],
      ['git-tab-branches', 'git-panel-branches', 'git-tab-branches'],
    ]
    for (const [tabTest, panelId, tabId] of pairs) {
      const tabEl = w.get(`[data-test="${tabTest}"]`)
      expect(tabEl.attributes('aria-controls')).toBe(panelId)

      // 面板常驻 DOM（未选中页签的面板也存在，只是隐藏）→ aria-controls 不悬空
      const panel = w.get(`#${panelId}`)
      expect(panel.exists()).toBe(true)
      expect(panel.attributes('role')).toBe('tabpanel')
      expect(panel.attributes('aria-labelledby')).toBe(tabId)
      // 页签自身带 id，供面板回标
      expect(w.get(`#${tabId}`).exists()).toBe(true)
    }
  })

  it('方向键在页签间循环切换并移动焦点（WAI-ARIA tabs 模式）', async () => {
    const w = await mountGitView()

    const changes = w.get('[data-test="git-tab-changes"]')
    const branches = w.get('[data-test="git-tab-branches"]')

    ;(changes.element as HTMLElement).focus()
    expect(document.activeElement).toBe(changes.element)

    // → 切到分支管理并把焦点带走
    await changes.trigger('keydown.right')
    await flushPromises()

    expect(branches.attributes('aria-selected')).toBe('true')
    expect(branches.attributes('tabindex')).toBe('0')
    expect(changes.attributes('tabindex')).toBe('-1')
    expect(document.activeElement).toBe(branches.element)

    // → 再按右键循环回第一个页签
    await branches.trigger('keydown.right')
    await flushPromises()

    expect(changes.attributes('aria-selected')).toBe('true')
    expect(changes.attributes('tabindex')).toBe('0')
    expect(document.activeElement).toBe(changes.element)

    // ← 从第一个页签向左循环到最后一个页签
    await changes.trigger('keydown.left')
    await flushPromises()

    expect(branches.attributes('aria-selected')).toBe('true')
    expect(document.activeElement).toBe(branches.element)
  })
})

describe('反馈范式统一（ProjectGitView）', () => {
  it('远端获取成功走 toast，不再渲染页内成功提示块', async () => {
    const w = await mountGitView()
    gitApiMock.fetchGitRemote.mockResolvedValueOnce(status())

    await w.get('[data-test="git-fetch-btn"]').trigger('click')
    await flushPromises()

    expect(toastMock.showToast).toHaveBeenCalledWith('已获取，↑↓ 计数已按远端刷新', 'success')
    // 成功不留页内块（失败才留痕）
    expect(w.find('[data-test="git-op-error"]').exists()).toBe(false)
    expect(w.find('[data-test="git-op-note"]').exists()).toBe(false)
  })

  it('远端获取失败：页内常驻留痕 + toast 错误提示（与分支管理同一范式）', async () => {
    const w = await mountGitView()
    gitApiMock.fetchGitRemote.mockRejectedValueOnce(new Error('远端不可达'))

    await w.get('[data-test="git-fetch-btn"]').trigger('click')
    await flushPromises()

    const err = w.get('[data-test="git-op-error"]')
    expect(err.text()).toContain('远端不可达')
    expect(toastMock.showToast).toHaveBeenCalledWith('获取失败：远端不可达', 'error')
  })
})
