import { test, expect, type Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import {
  api,
  makeGitRepoDir,
  openSems,
  openProject,
  gotoSection,
  clickMessageBoxButton,
  attachCollectors,
  dumpEvidence,
} from '../../helpers/sems'
import { withDbWriteLock } from '../../helpers/db-write-lock'

/**
 * 统一 e2e（插件层）：sems Git 分支管理主链路（真实后端 + 真实 git 仓库，零 mock）。
 * ------------------------------------------------------------------
 * 补的是「Git 主链路零覆盖」这块缺口（S5 · P0）：工作台的 Git 页签埋点齐全
 * （data-test 已埋在 GitBranchesView.vue / ProjectGitView.vue），但一条端到端用例都没有。
 *
 * 主链路（需求 04-git-branches）：
 *   列分支 → 建分支 → 切分支 → 删分支（其中删除走二次确认：**取消必须零请求**）
 *
 * 夹具：真实 git 仓库（git init -b main + 一次提交，工作区干净）+ 真实登记档案；
 * 分支操作由宿主后端直接调 git CLI 执行（不是前端假数据）。
 *
 * 并发纪律（与 sems.spec.ts 一致）：用例级独立 + 写操作跨进程串行
 * （helpers/db-write-lock.ts），共享 SQLite 库并行写会撞写锁。
 */

/** 取证产物目录（截图 + 网络/控制台日志）。 */
const OUT_DIR = path.resolve(fileURLToPath(new URL('../../../screenshots/e2e/sems-git', import.meta.url)))

/** 分支接口返回（GET /api/projects/{id}/git/branches）。 */
interface BranchesBody {
  success: boolean
  data?: { branches: { name: string; current: boolean; head?: string }[]; detached: boolean }
}

/**
 * 「创建后立即切换」的勾选状态。
 * 读内部 input 的 checked（Element Plus 的勾选框本体是隐藏 input），
 * 不用根节点 class 判（不同 Element Plus 版本的 class 名有差异）。
 */
async function checkoutChecked(page: Page): Promise<boolean> {
  return page.evaluate(() => {
    const root = document.querySelector('[data-test="branch-checkout-checkbox"]')
    const input = root?.querySelector('input')
    if (input) return (input as HTMLInputElement).checked
    return root?.classList.contains('is-checked') ?? false
  })
}

test.describe('统一 e2e（插件层）：sems Git 分支管理主链路', () => {
  test('列分支 → 建分支 → 切分支 → 删分支（取消零请求 / 确认生效）', async ({ page }) => {
    test.setTimeout(240000)
    mkdirSync(OUT_DIR, { recursive: true })
    const evidence = attachCollectors(page)

    // 真 git 仓库（只创建不删除）
    const dir = makeGitRepoDir('git-branches')
    const projectName = path.basename(dir)
    const branchName = `feature/e2e-${Date.now()}`

    // 记录分支写请求：删除二次确认「取消 → 一个请求都不发」这条语义要用
    const branchWrites: string[] = []
    page.on('request', (req) => {
      if (/\/api\/projects\/\d+\/git\/branches/.test(req.url())) {
        branchWrites.push(`${req.method()} ${req.url()}`)
      }
    })

    await withDbWriteLock(async () => {
      // 登记项目（走 API：本用例聚焦分支链路，登记的界面路径由 sems.spec.ts 覆盖）
      const reg = await api<{ success: boolean; project: { id: number } }>(
        '/api/projects',
        'POST',
        { root: dir, name: projectName },
      )
      expect(reg.success, '登记 git 项目应成功').toBe(true)
      const projectId = reg.project.id

      await openSems(page)
      await openProject(page, projectName)
      await gotoSection(page, 'Git')
      await expect(page.locator('[data-test="git-tab-branches"]'), '应进入 Git 页签区').toBeVisible({
        timeout: 20000,
      })

      // ---- 1. 列分支（切到「分支管理」页签）----
      await page.locator('[data-test="git-tab-branches"]').click()
      const list = page.locator('[data-test="branch-list"]')
      await expect(list, '分支列表应渲染出来').toBeVisible({ timeout: 20000 })
      await expect(page.locator('[data-test="branch-row:main"]'), '初始分支 main 应在列表里').toBeVisible({
        timeout: 15000,
      })
      // 当前分支必须被标识出来
      await expect(
        page.locator('[data-test="branch-row:main"] [data-test="branch-current-badge"]'),
        'main 应被标识为当前分支',
      ).toBeVisible()
      await expect(page.locator('.br-list-count'), '分支计数应为 1').toHaveText('1')

      // 后端同一份真相
      const listed = await api<BranchesBody>(`/api/projects/${projectId}/git/branches`)
      expect(listed.success, '分支列表接口应成功').toBe(true)
      expect(listed.data?.branches.map((b) => b.name), '后端应只看到 main').toEqual(['main'])
      expect(listed.data?.branches[0].current, '后端应把 main 标为当前分支').toBe(true)

      // ---- 2. 建分支（取消「创建后立即切换」→ 新分支不夺走当前分支）----
      const checkoutBox = page.locator('[data-test="branch-checkout-checkbox"]')
      expect(await checkoutChecked(page), '「创建后立即切换」默认应勾选').toBe(true)
      await checkoutBox.click()
      await expect.poll(() => checkoutChecked(page), { message: '应能取消「创建后立即切换」' }).toBe(false)

      // 未填分支名时：提示可见 + 创建按钮禁用（填了才解禁）
      await expect(page.locator('[data-test="branch-create-hint"]'), '未填分支名时应给出提示').toBeVisible()
      await expect(page.locator('[data-test="branch-create-btn"]'), '未填分支名时创建按钮不可用').toBeDisabled()
      await page.locator('[data-test="branch-name-input"]').fill(branchName)
      await page.locator('[data-test="branch-create-btn"]').click()
      await expect(
        page.locator(`[data-test="branch-row:${branchName}"]`),
        '新分支应出现在列表里',
      ).toBeVisible({ timeout: 20000 })
      await expect(page.locator('.br-list-count'), '分支计数应为 2').toHaveText('2')
      // 未勾「创建后立即切换」→ 当前分支仍是 main
      await expect(
        page.locator('[data-test="branch-row:main"] [data-test="branch-current-badge"]'),
        '当前分支应仍是 main',
      ).toBeVisible()

      const afterCreate = await api<BranchesBody>(`/api/projects/${projectId}/git/branches`)
      expect(afterCreate.data?.branches.map((b) => b.name).sort(), '后端应看到两个分支').toEqual(
        ['main', branchName].sort(),
      )

      // ---- 3. 切分支（新分支 → main）----
      await page.locator(`[data-test="branch-row:${branchName}"] [data-test="branch-switch-btn"]`).click()
      await expect(
        page.locator(`[data-test="branch-row:${branchName}"] [data-test="branch-current-badge"]`),
        '切换后新分支应是当前分支',
      ).toBeVisible({ timeout: 20000 })
      await expect(
        page.locator('[data-test="branch-row:main"] [data-test="branch-current-badge"]'),
        '切换后 main 不应再是当前分支',
      ).toHaveCount(0)

      await page.locator('[data-test="branch-row:main"] [data-test="branch-switch-btn"]').click()
      await expect(
        page.locator('[data-test="branch-row:main"] [data-test="branch-current-badge"]'),
        '切回后 main 应重新是当前分支',
      ).toBeVisible({ timeout: 20000 })

      // ---- 4. 删分支：二次确认「取消」必须零请求 ----
      const writesBeforeCancel = branchWrites.length
      await page.locator(`[data-test="branch-row:${branchName}"] [data-test="branch-delete-btn"]`).click()
      const box = page.locator('.el-message-box')
      await expect(box, '删除分支应弹二次确认').toBeVisible({ timeout: 10000 })
      await expect(box.locator('.el-message-box__message'), '确认文案须写明安全删除语义').toContainText('安全删除')
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-git-delete-confirm.png'), fullPage: true })
      await clickMessageBoxButton(page, '取消')
      await expect(box).toHaveCount(0)
      expect(
        branchWrites.length,
        `用户取消后不得发出任何分支写请求（实际多出：${branchWrites.slice(writesBeforeCancel).join(' | ')}）`,
      ).toBe(writesBeforeCancel)
      await expect(
        page.locator(`[data-test="branch-row:${branchName}"]`),
        '取消后分支应仍在列表里',
      ).toBeVisible()

      // ---- 5. 删分支：确认路径生效 ----
      await page.locator(`[data-test="branch-row:${branchName}"] [data-test="branch-delete-btn"]`).click()
      await expect(box).toBeVisible({ timeout: 10000 })
      await clickMessageBoxButton(page, '确认删除')
      await expect(
        page.locator(`[data-test="branch-row:${branchName}"]`),
        '确认后分支应从列表消失',
      ).toHaveCount(0, { timeout: 20000 })
      await expect(page.locator('.br-list-count'), '分支计数应回到 1').toHaveText('1')

      const afterDelete = await api<BranchesBody>(`/api/projects/${projectId}/git/branches`)
      expect(afterDelete.data?.branches.map((b) => b.name), '后端应只剩 main').toEqual(['main'])
      expect(afterDelete.data?.branches[0].current, '删除后当前分支应仍是 main').toBe(true)

      dumpEvidence(OUT_DIR, 'sems-git-branches', evidence, [
        `仓库目录：${dir}`,
        `分支：main → ${branchName} → main → 删除 ${branchName}`,
        `分支写请求：${branchWrites.join(' | ') || '(无)'}`,
      ])
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-git-branches.png'), fullPage: true })
    })
  })
})
