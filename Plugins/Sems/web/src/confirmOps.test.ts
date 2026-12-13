import { describe, expect, it } from 'vitest'
import { deleteBranchMessage, pushBranchMessage } from './confirmOps'

/**
 * 「二次确认」文案函数单测（S11 · 需求 05-git-remote / 04-git-branches）。
 *
 * 为什么单独开 confirmOps.test.ts：宿主 vitest 配置 `ForgeSelf.Web/vitest.config.ts` 的
 * `exclude` 规则把所有 `*.spec.ts` 排除掉（插件侧约定：只写 `*.test.ts`，`*.spec.ts` 留给
 * Playwright e2e）→ 放进 spec.ts 的用例**永远不会执行**。
 * 本文件是真正会被 vitest 收集的落点（用例数会体现在 `pnpm -C Plugins/Sems/web test` 读数里）。
 */
describe('pushBranchMessage（推送分支确认文案）', () => {
  it('未设置上游（首推）→ 明示将自动以 origin/{分支} 建立跟踪', () => {
    const msg = pushBranchMessage('feature/x', null, 3)

    expect(msg).toContain('确认推送分支「feature/x」')
    expect(msg).toContain('未设置上游')
    expect(msg).toContain('origin/feature/x')
    expect(msg).toContain('建立跟踪')
    // 弹窗按纯文本渲染，不能出现 markdown 星号
    expect(msg).not.toContain('**')
  })

  it('未设置上游 → 不谎报「将上传 N 个本地提交」（首推语义不同）', () => {
    const msg = pushBranchMessage('feature/x', null, 3)

    expect(msg).not.toContain('个本地提交')
  })

  it('已有上游且本地领先 → 写明推到哪、推几个提交', () => {
    const msg = pushBranchMessage('main', 'origin/main', 3)

    expect(msg).toContain('确认推送分支「main」到 origin/main')
    expect(msg).toContain('将上传 3 个本地提交到远端')
    expect(msg).not.toContain('**')
  })

  it('已有上游但本地不领先 → 明示「远端与本地一致，仅刷新跟踪关系」', () => {
    const msg = pushBranchMessage('main', 'origin/main', 0)

    expect(msg).toContain('确认推送分支「main」到 origin/main')
    expect(msg).toContain('远端与本地一致，仅刷新跟踪关系')
    expect(msg).not.toContain('个本地提交')
  })

  it('上游名原样出现在文案里（不得硬编码 origin/main）', () => {
    const msg = pushBranchMessage('main', 'upstream/main', 2)

    expect(msg).toContain('到 upstream/main')
    expect(msg).not.toContain('origin/main')
  })
})

describe('deleteBranchMessage（删除分支确认文案）', () => {
  it('写明走安全删除、未合并会被 git 拒绝', () => {
    const msg = deleteBranchMessage('feature/x')

    expect(msg).toContain('确认删除本地分支「feature/x」')
    expect(msg).toContain('branch -d')
    expect(msg).toContain('拒绝')
    expect(msg).not.toContain('**')
  })
})
