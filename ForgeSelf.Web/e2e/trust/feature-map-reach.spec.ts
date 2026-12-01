import { mkdir, stat, writeFile } from 'node:fs/promises'
import { join } from 'node:path'
import { test, expect } from '../fixtures/e2e'
import type { Page } from '@playwright/test'

/** 文案与 docs/feature-map 的菜单名、路由、「如何使用」一致。记忆没有用法文案。 */
const reaches: { id: string; menu: string; route: string; text: string | null }[] = [
  { id: 'home', menu: '首页', route: '/home', text: '常用功能' },
  { id: 'ai-agent', menu: '智能体', route: '/ai-agent', text: '新会话' },
  { id: 'agent-hub', menu: 'Agent 中枢', route: '/agent-hub', text: '一键探测' },
  { id: 'mcp-center', menu: 'MCP 中心', route: '/mcp-center', text: '网关配置' },
  { id: 'todo', menu: '待办事项', route: '/todo', text: '待办任务' },
  { id: 'file-tools', menu: '文件工具', route: '/file-tools', text: '目录排行' },
  { id: 'db-admin', menu: '数据库管理', route: '/db-admin', text: '数据库管理' },
  { id: 'smart-terminal', menu: '智能终端', route: '/smart-terminal', text: '智能终端' },
  { id: 'tool-bridge', menu: '工具桥', route: '/tool-bridge', text: '工具桥' },
  { id: 'design-system', menu: '设计系统', route: '/design-system', text: '工作台' },
  { id: 'sems', menu: '软件工程管理', route: '/sems', text: '项目工作台' },
  { id: 'quick-links', menu: '快捷链接', route: '/quick-links', text: '快捷链接' },
  { id: 'cost-scope', menu: '成本观测', route: '/cost-scope', text: '成本观测' },
  { id: 'clock-badge', menu: '时钟徽标', route: '/clock-badge', text: '时钟徽标' },
  { id: 'im-gateway', menu: 'IM 网关', route: '/im-gateway', text: 'IM 网关' },
  { id: 'memory', menu: '记忆', route: '/memory', text: null },
]

const evidenceDir = join(process.cwd(), '../.temp/agent-trust-evidence')

async function openFromAllFeatures(page: Page, menu: string): Promise<void> {
  const opener = page.getByRole('button', { name: '所有功能' }).last()
  await expect(opener).toBeVisible()
  await opener.click()
  await expect(page).toHaveURL(/\/all-features/, { timeout: 15_000 })
  await page.getByRole('textbox', { name: '搜索插件或工具' }).fill(menu)
  const heading = page.getByRole('heading', { level: 3, name: menu, exact: true })
  await expect(heading).toBeVisible()
  await heading.click()
}

async function expectMapText(page: Page, text: string): Promise<void> {
  const locator = page
    .getByRole('button', { name: text, exact: true })
    .or(page.getByRole('heading', { name: text, exact: true }))
    .or(page.getByText(text, { exact: true }))
  await expect(locator.first()).toBeVisible({ timeout: 20_000 })
}

async function captureHomeEvidence(page: Page): Promise<void> {
  await mkdir(evidenceDir, { recursive: true })
  const client = await page.context().newCDPSession(page)
  await client.send('Performance.enable')
  const metrics = await client.send('Performance.getMetrics')
  await writeFile(join(evidenceDir, 'home-performance.json'), JSON.stringify(metrics, null, 2))
  const chunks: string[] = []
  client.on('HeapProfiler.addHeapSnapshotChunk', (payload: { chunk: string }) => {
    chunks.push(payload.chunk)
  })
  await client.send('HeapProfiler.enable')
  await client.send('HeapProfiler.takeHeapSnapshot', { reportProgress: false })
  await client.send('HeapProfiler.disable')
  const heapPath = join(evidenceDir, 'home-heap.heapsnapshot')
  await writeFile(heapPath, chunks.join(''))
  const info = await stat(heapPath)
  if (info.size <= 0) throw new Error('堆快照是空文件')
  console.log(`heap-bytes=${info.size}`)
}

for (const item of reaches) {
  test(`${item.menu} 按功能地图打开`, async ({ page }) => {
    test.setTimeout(item.id === 'home' ? 180_000 : 45_000)
    await page.goto('/')
    await openFromAllFeatures(page, item.menu)
    await expect(page).toHaveURL(new RegExp(`${item.route.replace(/\//g, '\\/')}(?:\\?.*)?$`))
    if (item.text) await expectMapText(page, item.text)
    await page.screenshot({ path: `screenshots/e2e/trust/${item.id}.png`, fullPage: true })
    if (item.id === 'home') await captureHomeEvidence(page)
  })
}
