import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'

/**
 * Git 分支管理面板的竞态 / 状态闸 / 错误可恢复 / 行内校验守卫（S7 · P1）。
 *
 * 缺陷事实（Plugins/Sems/docs/review-2026-12-05.md：P1-1 ~ P1-4）：
 * - P1-1 竞态：refresh() 无请求世代守卫 → 刷新在途时点「切换」，迟到的 GET 覆盖 POST 的新列表
 *   → 界面显示错误的「当前」分支（违反需求 C-AC3.2）。
 * - P1-2 状态闸：busy 与 loading 未合并 → 刷新与写操作可并发。
 * - P1-3 错误可恢复：加载错误块与操作错误面板都没有「重试」；401 退化成「请求失败(401): 未知错误」。
 * - P1-4 行内校验：分支名只判非空 → 非法名必须先发请求才被后端 400 拒；输入框无 maxlength / aria-invalid。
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
}))
vi.mock('../../gitApi', () => gitApiMock)

const storeMock = vi.hoisted(() => ({
  currentProject: vi.fn(() => ({ id: 1, name: 'demo', path: 'demo-repo' })),
}))
vi.mock('../workbenchStore', () => storeMock)

vi.mock('../../confirm', () => ({ confirmDialog: vi.fn(async () => true) }))
vi.mock('../../toast', () => ({ showToast: vi.fn() }))

import GitBranchesView from './GitBranchesView.vue'

/** 每个用例独立计数（spy 是文件级共享的，断言一律用相对增量）。 */
beforeEach(() => {
  vi.clearAllMocks()
  gitApiMock.getGitBranchCommits.mockResolvedValue({ commits: [], hasMore: false })
})

/** 分支列表夹具：main 为当前分支，另有两个可切换分支（用于验「其它行按钮被无声禁用」）。 */
function branchList(current = 'main') {
  return {
    branches: [
      { name: 'main', current: current === 'main', head: 'aaa1111' },
      { name: 'feature/x', current: current === 'feature/x', head: 'bbb2222' },
      { name: 'feature/y', current: current === 'feature/y', head: 'ccc3333' },
    ],
    detached: false,
  }
}

/** 可手动兑现的 promise（模拟「在途请求」）。 */
function deferred<T>() {
  let resolve!: (v: T) => void
  let reject!: (e: unknown) => void
  const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej })
  return { promise, resolve, reject }
}

/** 挂载并等首屏列表到位（首屏 = watcher 触发的第一次 GET）。 */
async function mountBranches(): Promise<VueWrapper> {
  gitApiMock.getGitBranches.mockResolvedValue({ available: true, data: branchList() })
  gitApiMock.getGitBranchCommits.mockResolvedValue({ commits: [], hasMore: false })
  const w = mount(GitBranchesView)
  await flushPromises()
  return w
}

describe('竞态守卫（GitBranchesView）', () => {
  it('刷新在途时点「切换」：迟到的刷新响应不得覆盖切换结果（当前徽标仍指向目标分支）', async () => {
    const stale = deferred<unknown>()
    gitApiMock.getGitBranches
      .mockResolvedValueOnce({ available: true, data: branchList() })          // 首屏
      .mockImplementationOnce(() => stale.promise)                             // 刷新（在途，不兑现）
    gitApiMock.switchGitBranch.mockResolvedValue(branchList('feature/x'))

    const w = mount(GitBranchesView)
    await flushPromises()

    // 点「刷新」→ GET 在途（永不兑现，模拟 500ms 延迟）
    await w.get('[data-test="branch-refresh-btn"]').trigger('click')
    await w.vm.$nextTick()
    expect(gitApiMock.getGitBranches, '刷新应已发出第二个 GET').toHaveBeenCalledTimes(2)

    // 刷新还在途，立刻点「切换」
    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await flushPromises()
    expect(gitApiMock.switchGitBranch, '切换请求应已发出').toHaveBeenCalledTimes(1)
    expect(
      w.find('[data-test="branch-row:feature/x"] [data-test="branch-current-badge"]').exists(),
      '切换结果应先落地（目标分支为当前）',
    ).toBe(true)

    // 迟到的刷新响应现在才回来（携带**旧**列表：main 仍是当前）
    stale.resolve({ available: true, data: branchList('main') })
    await flushPromises()

    expect(
      w.find('[data-test="branch-row:feature/x"] [data-test="branch-current-badge"]').exists(),
      '迟到的刷新响应不得把「当前」徽标打回 main',
    ).toBe(true)
    expect(
      w.find('[data-test="branch-row:main"] [data-test="branch-current-badge"]').exists(),
      'main 不应被显示成当前分支',
    ).toBe(false)
  })

  it('提交面板重置后，在途的提交响应不得打穿重置（需求 C-AC3.2）', async () => {
    const late = deferred<unknown>()
    gitApiMock.getGitBranchCommits.mockImplementationOnce(() => late.promise)
    const w = await mountBranches()

    // 展开分支 → 提交请求在途
    await w.get('[data-test="branch-toggle:main"]').trigger('click')
    await w.vm.$nextTick()
    expect(gitApiMock.getGitBranchCommits).toHaveBeenCalledTimes(1)

    // 刷新 → 提交面板被重置（resetCommits）
    await w.get('[data-test="branch-refresh-btn"]').trigger('click')
    await flushPromises()

    // 迟到的提交响应回来 → 不得把已重置的提交面板写回
    late.resolve({ commits: [{ sha: 'zzz9999', author: 'a', date: null, subject: '旧提交' }], hasMore: false })
    await flushPromises()
    expect(w.find('[data-test="commit-row:zzz9999"]').exists(), '迟到的提交响应不得写回已重置的面板').toBe(false)
  })
})

describe('状态闸与禁用原因（GitBranchesView）', () => {
  it('写操作进行中：刷新按钮被禁用，且禁用原因文案与 busy 类型相符（不是无声禁用）', async () => {
    const pending = deferred<unknown>()
    gitApiMock.switchGitBranch.mockImplementation(() => pending.promise)
    const w = await mountBranches()

    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await w.vm.$nextTick()

    const refresh = w.get('[data-test="branch-refresh-btn"]')
    expect(refresh.attributes('disabled'), '写操作进行中刷新按钮应被禁用').toBeDefined()
    expect(refresh.attributes('title'), '禁用原因必须可见（title）').toContain('正在切换分支「feature/x」')

    const hint = w.get('[data-test="branch-busy-hint"]')
    expect(hint.exists(), '总闸原因应有可见文案').toBe(true)
    expect(hint.text()).toContain('正在切换分支「feature/x」')
    expect(hint.text()).toContain('其它操作暂不可用')

    // 其它行的按钮被禁用时也要有原因（title），不能无声禁用
    const other = w.get('[data-test="branch-row:feature/y"] [data-test="branch-switch-btn"]')
    expect(other.attributes('disabled'), '其它行的切换按钮应被禁用').toBeDefined()
    expect(other.attributes('title')).toContain('正在切换分支「feature/x」')
  })

  it('写操作进行中：刷新不再并发发出（写后读解耦）', async () => {
    const pending = deferred<unknown>()
    gitApiMock.switchGitBranch.mockImplementation(() => pending.promise)
    const w = await mountBranches()
    const before = gitApiMock.getGitBranches.mock.calls.length

    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await w.vm.$nextTick()
    // 直接调组件暴露的 refresh（顶栏刷新按钮此时已被禁用）
    ;(w.vm as unknown as { refresh: () => Promise<void> }).refresh()
    await flushPromises()

    expect(gitApiMock.getGitBranches.mock.calls.length, '写操作进行中不得再发刷新请求').toBe(before)
  })
})

describe('分支名行内校验（GitBranchesView）', () => {
  it('非法分支名：行内提示 + aria-invalid + maxlength，且**不发请求**', async () => {
    const w = await mountBranches()
    const input = w.get('[data-test="branch-name-input"]')
    expect(input.attributes('maxlength'), '输入框应有长度上限').toBe('255')

    await input.setValue('bad name')
    await w.vm.$nextTick()

    const err = w.get('[data-test="branch-name-error"]')
    expect(err.exists(), '非法名应有行内提示').toBe(true)
    expect(err.text()).toContain('不能包含空格')
    expect(w.get('[data-test="branch-name-input"]').attributes('aria-invalid')).toBe('true')
    expect(w.get('[data-test="branch-create-btn"]').attributes('disabled'), '非法名时创建按钮应禁用').toBeDefined()

    // 强行点创建 → 仍然一个请求都不发
    await w.get('[data-test="branch-create-btn"]').trigger('click')
    await flushPromises()
    expect(gitApiMock.createGitBranch, '非法分支名不得发请求').not.toHaveBeenCalled()
  })

  it('合法分支名：行内提示消失、aria-invalid 撤掉', async () => {
    const w = await mountBranches()
    await w.get('[data-test="branch-name-input"]').setValue('feature/ok')
    await w.vm.$nextTick()

    expect(w.find('[data-test="branch-name-error"]').exists()).toBe(false)
    expect(w.get('[data-test="branch-name-input"]').attributes('aria-invalid')).toBeUndefined()
    expect(w.get('[data-test="branch-create-btn"]').attributes('disabled')).toBeUndefined()
  })

  it('git 明显非法字符（.. / 以 - 开头）当场拦下', async () => {
    const w = await mountBranches()
    await w.get('[data-test="branch-name-input"]').setValue('a..b')
    await w.vm.$nextTick()
    expect(w.get('[data-test="branch-name-error"]').text()).toContain('..')

    await w.get('[data-test="branch-name-input"]').setValue('-leading-dash')
    await w.vm.$nextTick()
    expect(w.get('[data-test="branch-name-error"]').text()).toContain('- 开头')
  })
})

describe('错误可恢复（GitBranchesView）', () => {
  it('加载失败：错误块出现且带「重试」，点击后重新发起请求', async () => {
    gitApiMock.getGitBranches.mockResolvedValue({ available: true, data: branchList() })
    gitApiMock.getGitBranches.mockRejectedValueOnce(new Error('请求失败(500): boom'))
    const w = mount(GitBranchesView)
    await flushPromises()

    expect(w.find('[data-test="branch-load-error"]').exists(), '加载失败应显示错误块').toBe(true)
    expect(w.find('[data-test="branch-load-error"]').text()).toContain('boom')
    const retry = w.find('[data-test="branch-load-retry"]')
    expect(retry.exists(), '错误块必须带「重试」入口').toBe(true)

    // 重试 → 重新发起 GET 并渲染出列表
    gitApiMock.getGitBranches.mockResolvedValueOnce({ available: true, data: branchList() })
    const before = gitApiMock.getGitBranches.mock.calls.length
    await retry.trigger('click')
    await flushPromises()
    expect(gitApiMock.getGitBranches.mock.calls.length, '点重试应重新发起请求').toBe(before + 1)
    expect(w.find('[data-test="branch-list"]').exists(), '重试成功后应渲染出分支列表').toBe(true)
  })

  it('写操作 401：错误面板给专门指引（不是「未知错误」），且带重试入口', async () => {
    const unauthorized = new Error(
      '请求失败(401): 未通过身份验证（宿主 API 令牌缺失或已过期）——请重新登录，或到宿主「设置 → 安全」检查 API 令牌后重试',
    )
    gitApiMock.switchGitBranch.mockRejectedValue(unauthorized)
    const w = await mountBranches()

    await w.get('[data-test="branch-row:feature/x"] [data-test="branch-switch-btn"]').trigger('click')
    await flushPromises()

    const err = w.get('[data-test="branch-op-error"]')
    expect(err.exists(), '写操作失败应留痕').toBe(true)
    expect(err.text()).toContain('切换分支「feature/x」失败')
    expect(err.text(), '不得退化成「未知错误」').not.toContain('未知错误')
    expect(err.text()).toContain('未通过身份验证')
    expect(w.find('[data-test="branch-op-error-401"]').exists(), '401 应有专门指引').toBe(true)
    expect(w.find('[data-test="branch-op-retry"]').exists(), '操作错误面板必须带「重试」').toBe(true)

    // 点重试 → 重新发起同一个写操作
    gitApiMock.switchGitBranch.mockResolvedValue(branchList('feature/x'))
    const before = gitApiMock.switchGitBranch.mock.calls.length
    await w.get('[data-test="branch-op-retry"]').trigger('click')
    await flushPromises()
    expect(gitApiMock.switchGitBranch.mock.calls.length, '点重试应重新发起写操作').toBe(before + 1)
  })
})
