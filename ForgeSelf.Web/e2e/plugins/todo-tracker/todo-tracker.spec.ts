/**
 * TodoTracker 插件 e2e（globalSetup 环境）。
 *
 * 注意：确认/提示走 Element Plus MessageBox / Message；需要点确认的用例应点击
 * `.el-message-box` 内按钮（勿再依赖已删除的 NotifyHost `data-test=confirm-*`）。
 */
import { test, expect, type Page } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { getRealApiKey, injectRealApiKey } from '../../helpers/real-auth'
import { backendUrl } from '../../helpers/e2e-env'

const MANIFEST = JSON.parse(
  readFileSync(fileURLToPath(new URL('../../../../Plugins/TodoTracker/plugin.json', import.meta.url)), 'utf-8'),
) as { Id: string; Version: string; frontend: { route: string; entry?: string } }
const BACKEND = backendUrl()
const API = `${BACKEND}/api/todos`
const AUTH = { Authorization: `Bearer ${getRealApiKey()}`, 'Content-Type': 'application/json' }
const SHOTS = path.resolve(fileURLToPath(new URL('../../../screenshots/e2e/todo-tracker', import.meta.url)))

async function api<T>(urlPath: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${BACKEND}${urlPath}`, { ...init, headers: { ...AUTH, ...(init?.headers ?? {}) } })
  const body = await response.text()
  if (!response.ok) throw new Error(`${init?.method ?? 'GET'} ${urlPath} → ${response.status} ${body.slice(0, 200)}`)
  return (JSON.parse(body) as { data: T }).data
}

async function removeTask(id: number): Promise<void> {
  await fetch(`${API}/${id}`, { method: 'DELETE', headers: AUTH })
}

async function openTodoPage(page: Page): Promise<void> {
  await injectRealApiKey(page)
  await page.goto(MANIFEST.frontend.route)
  await expect(page.getByRole('heading', { name: '待办任务' })).toBeVisible()
}

test.describe('TodoTracker 插件主链路冒烟', () => {
  test.describe.configure({ timeout: 120_000 })

  test('真实宿主加载、流水线筛选、看板流转与抽屉渐进披露', async ({ page }) => {
    const entry = MANIFEST.frontend.entry ?? ''
    expect(entry).toContain('web/dist/index.js')
    const fatal: string[] = []
    const entryResponses: string[] = []
    page.on('console', message => {
      if (message.type() === 'error' && /Failed to resolve component|does not provide an export named|Failed to (fetch|resolve) dynamically imported module|Failed to load module script/i.test(message.text())) {
        fatal.push(message.text())
      }
    })
    page.on('response', response => {
      if (response.url().includes(`/plugins/${MANIFEST.Id}/`)) {
        entryResponses.push(`${response.status()} ${response.headers()['content-type']} ${response.url()}`)
      }
    })

    const title = `冒烟-看板闭环-${Date.now()}`
    const task = await api<{ id: number }>('/api/todos', { method: 'POST', body: JSON.stringify({ title }) })
    try {
      await openTodoPage(page)
      await expect(page.locator('.tt-root')).toBeVisible()
      await expect(page.locator('.tt-version')).toHaveText(new RegExp(`^v${MANIFEST.Version.replace(/\./g, '\\.')}$`))
      await expect.poll(() => entryResponses.find(value => value.includes(entry)) ?? '').toMatch(/^200 .*javascript/)

      await expect(page.locator('.tt-create-input')).toHaveCount(0)
      await page.locator('[data-test="open-create"]').click()
      const composer = page.locator('[data-test="task-composer"]')
      await expect(composer.locator('[data-test="create-title"]')).toBeVisible()
      await expect(composer.locator('[data-test="create-project"]')).toBeVisible()
      await expect(composer.locator('[data-test="create-hint"]')).toContainText('填写标题后才能创建')
      await composer.locator('[data-test="drawer-close"]').click()
      await expect(page.locator('[data-test="task-drawer"]')).toHaveCount(0)

      await page.locator('.tt-pipeline-step', { hasText: '草稿' }).click()
      await expect(page.locator('.tt-item', { hasText: title })).toBeVisible()
      // PILOT-085 身份锚定：列表行 #<id> 徽标与 REST 回读的 TodoDto.id 相等（agent 引用的就是该数字）
      const listRow = page.locator('.tt-item', { hasText: title })
      await expect(listRow.locator('.tt-tid')).toHaveText(`#${task.id}`)
      // 软提示：中性「下发前待补齐」，非危险色「还缺」冒充失败
      await expect(page.locator('.tt-item', { hasText: title }).locator('[data-test="list-soft-hint"]')).toContainText('下发前待补齐')
      await expect(page.locator('.tt-item', { hasText: title }).locator('[data-test="list-soft-hint"]')).not.toContainText(/^还缺/)

      await page.locator('.tt-view-switch').getByRole('button', { name: '列表' }).click()
      const stageSelect = page.locator('.tt-item', { hasText: title }).locator('.tt-stage-select')
      await stageSelect.click()
      await page.getByRole('option', { name: '就绪' }).click()
      await expect.poll(async () => (await api<{ stage: string }>(`/api/todos/${task.id}`)).stage).toBe('Ready')
      await page.locator('.tt-pipeline-step', { hasText: '草稿' }).click()

      await page.locator('.tt-view-switch').getByRole('button', { name: '看板' }).click()
      await expect(page.locator('.tt-pipeline-step').filter({ hasText: '就绪' }).locator('b')).toHaveText('1')
      const card = page.locator('.tt-board-card', { hasText: title })
      await expect(card).toBeVisible()
      // PILOT-085：看板卡同样锚定 #<id>
      await expect(card.locator('.tt-tid')).toHaveText(`#${task.id}`)
      await card.click()

      const drawer = page.locator('[data-test="task-drawer"]')
      await expect(drawer).toBeVisible()
      await expect(drawer.locator('#td-title')).toHaveValue(title)
      // PILOT-085：详情抽屉头部 #<id>（与 Guid taskKey 并排）
      await expect(drawer.locator('[data-test="td-tid"]')).toHaveText(`#${task.id}`)
      // 缺项时工作内容直接展开；下发收在「更多」里，行上能看到摘要
      await expect(drawer.locator('#td-obj')).toBeVisible()
      const projectSelect = drawer.locator('[data-test="project-select"]')
      const noProjects = drawer.getByText('宿主还没有项目档案')
      await expect(projectSelect.or(noProjects)).toBeVisible()
      await expect(drawer.locator('[data-test="section-dispatch"] .td-section-preview')).toHaveText('尚未下发')
      await expect(drawer.locator('[data-test="delegate-engine"]')).toHaveCount(0)
      await expect(drawer.locator('[data-test="section-history"] .td-section-head')).toBeVisible()

      // 展开下发与委派 → 点下发缺项 → 工作内容点名缺项
      await drawer.locator('[data-test="section-dispatch"] .td-section-head').click()
      await expect(drawer.locator('[data-test="delegate-engine"]')).toBeVisible()
      await drawer.locator('[data-test="dispatch-btn"]').click()
      await expect(drawer.locator('#td-obj')).toBeVisible()
      await expect(drawer.locator('[data-test="workunit-missing"]')).toContainText('下发前还缺')

      await drawer.locator('[data-test="section-history"] .td-section-head').click()
      await expect(drawer.locator('[data-test="execution-timeline"]')).toBeVisible()

      mkdirSync(SHOTS, { recursive: true })
      await page.screenshot({ path: path.join(SHOTS, 'todo-tracker-main-flow.png'), fullPage: false })
      expect(fatal, `插件入口加载异常：${fatal.join('；')}`).toEqual([])
    } finally {
      await removeTask(task.id)
    }
  })

  test('下发外部 agent 后「打开会话」深链直达 AgentHub（049）', async ({ page }) => {
    const title = `深链-打开会话-${Date.now()}`
    const vendor = `e2e-fake-${Date.now().toString(36)}`
    // 假 agent：Cli 交互口指向不存在的可执行文件 → 委派任务必失败；
    // 但任务创建即回填 agentTaskKey，「打开会话」深链验证不依赖执行成功。finally 清理避免污染自动选路。
    const fakeAgent = await api<{ id: number }>('/api/agent-hub/agents', {
      method: 'POST',
      body: JSON.stringify({
        name: vendor,
        vendor,
        enabled: true,
        accessPoints: [{ transport: 'Cli', executable: 'nonexistent-e2e-fake-agent.exe', isDefault: true }],
      }),
    })
    const task = await api<{ id: number }>('/api/todos', {
      method: 'POST',
      body: JSON.stringify({
        title,
        objective: '验证待办「打开会话」深链跳转',
        content: 'e2e 造数：四栏齐备以通过下发前置校验。',
        acceptance: '点「打开会话」后跳到 /agent-hub?id= 并自动选中任务。',
        verification: '断言 by-key 请求返回数字 id、URL 含 /agent-hub?id=、任务行选中。',
      }),
    })
    try {
      // 下发到假 agent（agenthub 引擎）：任务创建成功即返回 taskKey，执行失败不影响本用例
      const dispatched = await api<{ ok: boolean; taskKey: string; agentId: number; status: string }>(
        `/api/todos/${task.id}/dispatch-to-agent`,
        { method: 'POST', body: JSON.stringify({ engine: 'agenthub', agentId: fakeAgent.id }) },
      )
      expect(dispatched.taskKey, '委派应返回 taskKey').toBeTruthy()

      // 台账回填可能落在委派响应之后，轮询等 agentTaskKey 写上
      await expect.poll(async () =>
        (await api<{ agentTaskKey: string }>(`/api/todos/${task.id}`)).agentTaskKey,
        { timeout: 15_000, message: '下发后台账应回填 agentTaskKey' }).not.toBe('')

      await openTodoPage(page)
      await page.locator('.tt-view-switch').getByRole('button', { name: '看板' }).click()
      const card = page.locator('.tt-board-card', { hasText: title })
      await expect(card).toBeVisible({ timeout: 15_000 })
      await card.click()

      const drawer = page.locator('[data-test="task-drawer"]')
      await expect(drawer).toBeVisible()
      await drawer.locator('[data-test="section-dispatch"] .td-section-head').click()
      const openSession = drawer.locator('[data-test="open-session"]')
      await expect(openSession).toBeVisible({ timeout: 15_000 })

      // 点击后：by-key 换取数字 id → 跳 /agent-hub?id= → 任务自动选中
      const byKeyResponse = page.waitForResponse((response) =>
        response.url().includes('/api/agent-hub/tasks/by-key/')
        && response.request().method() === 'GET')
      await openSession.click()
      const byKeyBody = await (await byKeyResponse).json() as { data?: { id?: number } }
      expect(byKeyBody.data?.id, 'by-key 应换取到 AgentHub 数字任务 id').toBeGreaterThan(0)
      await page.waitForURL(/\/agent-hub\?id=\d+/, { timeout: 15_000 })

      const taskRow = page.locator(`[data-task-id="${byKeyBody.data!.id}"]`)
      await expect(taskRow).toBeVisible({ timeout: 30_000 })
      await expect(taskRow, '深链应自动选中该任务').toHaveClass(/ok-task--on/)

      mkdirSync(SHOTS, { recursive: true })
      await page.screenshot({ path: path.join(SHOTS, 'todo-tracker-open-session-deeplink.png'), fullPage: true })
    } finally {
      await fetch(`${API}/${task.id}`, { method: 'DELETE', headers: AUTH }).catch(() => undefined)
      await fetch(`${BACKEND}/api/agent-hub/agents/${fakeAgent.id}`, { method: 'DELETE', headers: AUTH }).catch(() => undefined)
    }
  })
})
