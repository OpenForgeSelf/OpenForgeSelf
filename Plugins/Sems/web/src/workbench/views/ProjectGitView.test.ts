import { describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import type { GitStatusData } from '../../gitApi'

/**
 * 深目录折叠徽标的组件级守卫（S11 · 2026-12-10 折叠修复）。
 *
 * 上游提交 ef6e0207 只改了 `gitApi.ts(+4)` 与 `ProjectGitView.vue(+22)`，
 * 徽标渲染 / toggle 拦截 / is-folded 样式**无任何守卫** → 本文件补齐三条：
 *  1. 徽标：折叠目录行渲染「深层 N 项已折叠」提示，且普通行不渲染徽标；
 *  2. toggle 拦截：点折叠目录**不展开**（深层子目录后端不返回，无内容可展）；
 *  3. is-folded 样式：折叠行带 is-folded 类，且不进无障碍焦点序（无 role/tabindex）。
 *
 * 判据落在渲染后的 DOM（徽标文本 / 行 class / role），不是内部变量 —— 与其它插件组件测同法。
 */

/** 后端入口替身（vi.hoisted：mock 工厂先于 import 执行，不能引用顶层 const） */
const gitApiMock = vi.hoisted(() => ({
  getGitStatus: vi.fn(),
  fetchGitRemote: vi.fn(),
  pushGitRemote: vi.fn(),
  pullGitRemote: vi.fn(),
}))
vi.mock('../../gitApi', () => gitApiMock)

const storeMock = vi.hoisted(() => ({
  currentProject: vi.fn(() => ({ id: 1, name: 'demo', path: 'demo-repo' })),
  go: vi.fn(),
}))
vi.mock('../workbenchStore', () => storeMock)

vi.mock('../../confirm', () => ({ confirmDialog: vi.fn(async () => true) }))

/** 分支管理页签本次不涉及，替身避免拉起整条 GitBranchesView 依赖链 */
vi.mock('./GitBranchesView.vue', () => ({
  default: { name: 'GitBranchesView', template: '<div class="git-branches-stub" />' },
}))

import ProjectGitView from './ProjectGitView.vue'

/**
 * 折叠形状：顶层目录 a（首层默认展开）下挂
 *  - 普通子目录 m（可展开，其下有文件 deep.ts）→ 用来证明「点折叠目录不展开」这条断言不是空断言；
 *  - **已折叠**的深层目录 l（后端不返回其子目录）；
 *  - 普通文件叶 z.ts；
 * 另有顶层文件 top.ts。
 */
function foldedStatus(): GitStatusData {
  return {
    isGitRepo: true,
    branch: 'main',
    head: 'abc1234',
    upstream: 'origin/main',
    ahead: 1,
    behind: 0,
    groups: [
      {
        key: 'unstaged',
        label: '更改',
        count: 2,
        tree: [
          {
            type: 'dir',
            name: 'a',
            count: 4,
            children: [
              {
                type: 'dir',
                name: 'm',
                count: 1,
                children: [{ type: 'file', name: 'deep.ts', status: 'M' }],
              },
              { type: 'dir', name: 'l', count: 3, folded: true, foldedCount: 3 },
              { type: 'file', name: 'z.ts', status: 'M' },
            ],
          },
          { type: 'file', name: 'top.ts', status: '?' },
        ],
      },
      { key: 'staged', label: '暂存的更改', count: 0, tree: [] },
    ],
    truncated: false,
  }
}

async function mountGitView(): Promise<VueWrapper> {
  gitApiMock.getGitStatus.mockResolvedValue({ available: true, data: foldedStatus() })
  const w = mount(ProjectGitView)
  await flushPromises()
  return w
}

/** 按显示名取行（行的可见名在 .git-row__name 里）。 */
function rowByName(w: VueWrapper, name: string) {
  const row = w.findAll('.git-row').find((r) => r.find('.git-row__name').text() === name)
  if (!row) throw new Error(`未找到行：${name}`)
  return row
}

describe('深目录折叠徽标（ProjectGitView）', () => {
  it('折叠目录行渲染「深层 N 项已折叠」徽标，普通行不渲染', async () => {
    const w = await mountGitView()

    const badges = w.findAll('[data-test="git-folded-badge"]')
    expect(badges).toHaveLength(1)
    expect(badges[0].text()).toContain('深层 3 项已折叠')
    expect(badges[0].attributes('title')).toContain('目录层级过深')
    expect(badges[0].attributes('title')).toContain('3')

    // 徽标挂在折叠目录行上，不挂在普通行上
    const foldedRow = rowByName(w, 'l')
    expect(foldedRow.find('[data-test="git-folded-badge"]').exists()).toBe(true)
    expect(rowByName(w, 'a').find('[data-test="git-folded-badge"]').exists()).toBe(false)
    expect(rowByName(w, 'z.ts').find('[data-test="git-folded-badge"]').exists()).toBe(false)
  })

  it('点折叠目录不展开（toggle 被拦截）：不出现 is-open，行数不变', async () => {
    const w = await mountGitView()
    const before = w.findAll('.git-row').length

    await rowByName(w, 'l').trigger('click')
    await flushPromises()

    const after = rowByName(w, 'l')
    expect(after.classes()).not.toContain('is-open')
    expect(w.findAll('.git-row')).toHaveLength(before)
    // 折叠行无内容可展 → 不进无障碍焦点序（不是按钮）
    expect(after.attributes('role')).toBeUndefined()
    expect(after.attributes('tabindex')).toBeUndefined()
  })

  it('is-folded 样式只落在折叠目录行上；普通目录行仍是可聚焦的按钮', async () => {
    const w = await mountGitView()

    const folded = rowByName(w, 'l')
    expect(folded.classes()).toContain('is-folded')
    expect(folded.classes()).toContain('git-row--dir')

    const normal = rowByName(w, 'a')
    expect(normal.classes()).not.toContain('is-folded')
    expect(normal.classes()).toContain('is-open') // 首层默认展开（G-AC3.3）
    expect(normal.attributes('role')).toBe('button')
    expect(normal.attributes('tabindex')).toBe('0')
  })

  it('普通目录仍可折叠（守卫不得写过头：只拦折叠目录）', async () => {
    const w = await mountGitView()
    expect(w.findAll('.git-row').map((r) => r.find('.git-row__name').text()))
      .toEqual(['a', 'm', 'l', 'z.ts', 'top.ts'])

    await rowByName(w, 'a').trigger('click')
    await flushPromises()

    const collapsed = rowByName(w, 'a')
    expect(collapsed.classes()).not.toContain('is-open')
    expect(w.findAll('.git-row').map((r) => r.find('.git-row__name').text()))
      .toEqual(['a', 'top.ts'])
  })

  it('同型非折叠目录点击后确实会展开（证明上一条断言不是空断言）', async () => {
    const w = await mountGitView()

    await rowByName(w, 'm').trigger('click')
    await flushPromises()

    const m = rowByName(w, 'm')
    expect(m.classes()).toContain('is-open')
    expect(w.findAll('.git-row').map((r) => r.find('.git-row__name').text()))
      .toEqual(['a', 'm', 'deep.ts', 'l', 'z.ts', 'top.ts'])
  })
})
