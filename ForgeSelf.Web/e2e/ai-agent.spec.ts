import { test, expect, type Page } from '@playwright/test'
import { injectRealApiKey } from './helpers/real-auth'

/**
 * AI Agent E2E 测试 —— 对接真实后端 API（无 mock、真实认证）。
 *
 * 设计原则：
 * - **零 mock**：不拦截任何 /api/* 请求，全部走真实后端（http://localhost:7102）
 * - **真实认证**：注入 ForgeSetting.config 解密出的真实 API 密钥
 * - **无 waitForTimeout**：全部用 auto-waiting + waitForResponse
 *
 * 覆盖范围（2026-12-08 主视图已切新版助手 AgentAssistantPage）：
 * - /ai-agent 页面加载（新版助手主区 .aa-main / 输入框可见）
 * - 输入消息后发送按钮可用
 * - 发送消息：真实 POST /api/ai-agent/sessions/{id}/messages 请求发出
 */

// ============================================================
// 辅助函数
// ============================================================

/** 新版助手输入框 placeholder（AgentComposer.vue） */
const COMPOSER_PLACEHOLDER = '说明你要做的事。Enter 发送，Shift+Enter 换行。'

/** 打开 AI Agent 页面（主视图 = AgentAssistantPage） */
async function gotoAgent(page: Page): Promise<void> {
  await page.goto('/ai-agent')
}

// ============================================================
// 测试用例
// ============================================================

test.describe('AI Agent 聊天（/ai-agent）', () => {
  test.beforeEach(async ({ page }) => {
    await injectRealApiKey(page)
  })

  test('页面加载：新版助手主区与输入框可见', async ({ page }) => {
    await gotoAgent(page)

    // 新版助手主区（AgentAssistant.vue 的 .aa-main）与 composer 输入框
    await expect(page.locator('.aa-main')).toBeVisible({ timeout: 10000 })
    await expect(page.getByPlaceholder(COMPOSER_PLACEHOLDER)).toBeVisible()
  })

  test('输入消息后发送按钮可用', async ({ page }) => {
    await gotoAgent(page)
    const input = page.getByPlaceholder(COMPOSER_PLACEHOLDER)
    await expect(input).toBeVisible({ timeout: 10000 })

    // 发送按钮以 aria-label="发送" 暴露（AgentComposer.vue）
    const sendBtn = page.getByRole('button', { name: '发送' })
    await input.fill('你好，请回复 OK')
    await expect(sendBtn).toBeEnabled()
  })

  test('发送消息：真实 POST /sessions/{id}/messages 请求发出', async ({ page }) => {
    await gotoAgent(page)
    const input = page.getByPlaceholder(COMPOSER_PLACEHOLDER)
    await expect(input).toBeVisible({ timeout: 10000 })

    // 等待真实助手消息请求（api.sendMessage → POST /api/agent/sessions/{id}/messages）
    const sendResponsePromise = page.waitForResponse(
      (resp) => resp.request().method() === 'POST' && /\/api\/agent\/sessions\/[^/]+\/messages$/.test(resp.url()),
      { timeout: 30000 }
    )
    await input.fill('你好，请回复 OK')
    await page.getByRole('button', { name: '发送' }).click()
    const sendResponse = await sendResponsePromise
    // 后端异步受理：202 Accepted（运行经 SSE 推送，非同步 200）
    expect(sendResponse.status()).toBe(202)
  })

  // 审批内联走查（2026-12-09）：mock 规则「走查审批：创建 approval-walkthrough.txt」返回
  // write_file 工具调用（默认挂载 + HighRiskToolPolicy 硬名单）→ 后端挂起发 approval.required
  // → 新版助手线程内直接渲染审批卡（不再跳别的页面）→ 批准后运行收尾。
  // 注：run_terminal_command 不在默认工具作用域（AgentDefaultToolScope），mock 调它只会得到
  // 「未知工具」错误结果，审批不触发——审批走查必须用默认挂载的高危工具（write_file）。
  test('审批内联：mock 工具调用触发审批卡，批准后执行收尾', async ({ page }) => {
    test.setTimeout(120000)
    await gotoAgent(page)
    const input = page.getByPlaceholder(COMPOSER_PLACEHOLDER)
    await expect(input).toBeVisible({ timeout: 10000 })

    const sendResponsePromise = page.waitForResponse(
      (resp) => resp.request().method() === 'POST' && /\/api\/agent\/sessions\/[^/]+\/messages$/.test(resp.url()),
      { timeout: 30000 }
    )
    await input.fill('走查审批：创建 approval-walkthrough.txt')
    await page.getByRole('button', { name: '发送' }).click()
    const sendResponse = await sendResponsePromise
    expect(sendResponse.status()).toBe(202)

    // 审批卡内联出现在线程（AgentThread.vue 的 .aa-card，标题「需要确认后再执行」）
    const card = page.locator('.aa-card', { hasText: '需要确认后再执行' })
    await expect(card).toBeVisible({ timeout: 30000 })
    // 卡片带风险等级与工具摘要（write_file）
    await expect(card).toContainText('write_file')

    // 批准 → decide 端点（两条后端路径都可能：pending 拉取的卡走 /api/ai-agent/approvals/{id}/decide，
    // SSE approval.required 触发的卡走 /api/agent/sessions/{id}/approvals/{approvalId}/decide）
    const decidePromise = page.waitForResponse(
      (resp) =>
        resp.request().method() === 'POST' &&
        /\/api\/(ai-agent\/approvals\/[^/]+|agent\/sessions\/[^/]+\/approvals\/[^/]+)\/decide$/.test(resp.url()),
      { timeout: 15000 }
    )
    await card.getByRole('button', { name: '批准后执行' }).click()
    expect((await decidePromise).status()).toBe(200)

    // 卡片翻已批准；mock 单步规则在工具结果回来后回固定正文（运行收尾）
    await expect(card.getByText('已批准')).toBeVisible({ timeout: 30000 })
    await expect(page.locator('.aa-main').getByText('已创建 approval-walkthrough.txt')).toBeVisible({ timeout: 30000 })
  })
})
