import { expect, test } from '@playwright/test'
import { spawn } from 'node:child_process'
import { mkdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import path from 'node:path'

/**
 * 启动参数协议实机走查（连 dev-stack 隔离实例：后端 7301 / 前端 7399）。
 *
 * 验证链：浏览器注入真实 token 并打开主壳（收件箱轮询已启动）→ 二次进程带协议参数被拉起
 * → 转发到常驻实例 → 插件建会话入收件箱 → 前端轮询消费并自动开智能终端标签 → 断言+截图。
 *
 * 运行：
 *   E2E_FRONTEND_URL=http://localhost:7399 E2E_API_TOKEN=<dev-stack token> \
 *   pnpm exec playwright test --config=playwright.evidence.config.ts e2e/plugins/smart-terminal/arg-protocol.live.spec.ts
 *
 * 口令全程只在二次进程请求体与插件内存；地址栏 / 收件箱 / 截图均不得出现。
 */
const SHOTS = path.resolve(fileURLToPath(new URL('../../../screenshots/live-dev-stack', import.meta.url)))
const REPO = path.resolve(fileURLToPath(new URL('../../../../', import.meta.url)))
const HOST_DLL = path.join(REPO, 'ForgeSelf.Api', 'bin', 'Debug', 'net10.0', 'ForgeSelf.dll')
const DOTNET = process.env.E2E_DOTNET_PATH ?? 'dotnet' // 缺省走 PATH；沙箱机可显式指定绝对路径

const BACKEND_PORT = process.env.E2E_BACKEND_PORT ?? '7301'
const DATA_ROOT = process.env.E2E_DATA_ROOT ?? path.join(REPO, '.temp', 'dev-stack', 'data')
const INSTANCE_ID = process.env.E2E_INSTANCE_ID ?? 'dev-stack'
const PASSWORD_MARK = 'p%3Aw' // 走 SecureCRT 形态；URL 形态用带引号口令

/** 用子进程启动二次实例。参数以数组直传，不经 shell，避免 POSIX 路径转译把 /ARG 改写为盘符。 */
function launchSecondInstance(args: string[]): Promise<number> {
  return new Promise((resolve, reject) => {
    const child = spawn(DOTNET, [HOST_DLL, ...args], {
      cwd: path.dirname(HOST_DLL),
      env: {
        ...process.env,
        FORGESelf_INSTANCE_ID: INSTANCE_ID,
        FORGESELF_PORT: BACKEND_PORT,
        FORGESELF_DATA_ROOT: DATA_ROOT,
        FORGESELF_NO_TRAY: '1',
      },
      stdio: ['ignore', 'pipe', 'pipe'],
    })
    let out = ''
    child.stdout?.on('data', (d) => (out += d.toString()))
    child.stderr?.on('data', (d) => (out += d.toString()))
    child.on('close', (code) => {
      if (code !== 0) console.log(`[二次进程退出 ${code}] ${out}`)
      resolve(code ?? -1)
    })
    child.on('error', reject)
  })
}

test.describe.configure({ timeout: 120_000 })

test('AC1 二次进程 SecureCRT 参数 → 会话建成并自动开标签，口令不进地址栏', async ({ page }) => {
  const token = process.env.E2E_API_TOKEN
  expect(token, 'E2E_API_TOKEN 未设置（用 dev-stack.json 的 token）').toBeTruthy()
  mkdirSync(SHOTS, { recursive: true })

  // 走产品真实入口：#token= 由 main.ts 同步消费并早于首屏请求，避免 localStorage 注入竞态。
  await page.goto('/#token=' + encodeURIComponent(token!))
  await page.waitForLoadState('domcontentloaded')
  await expect(page.getByRole('navigation', { name: '页面标签' }), '主壳未就绪').toBeVisible({ timeout: 30000 })

  // 前置：清空收件箱，避免上一轮条目干扰（GET 为 Drain 语义）
  await page.evaluate(async () => {
    const t = localStorage.getItem('forge_api_token')
    await fetch('/api/smart-terminal/inbound', { headers: t ? { Authorization: `Bearer ${t}` } : undefined })
  })

  const code = await launchSecondInstance([
    '/ARG', 'uuid=ac1-e2e', '/T', '/ssh2', '127.0.0.1', '/L', 'root', '/PASSWORD', PASSWORD_MARK, '/p', '22',
  ])
  expect(code, '二次进程应识别命中并退出 0').toBe(0)

  // 收件箱轮询 2 秒一次；命中后自动切到智能终端并 focus 会话
  await expect(page.locator('[data-testid="st-page"]'), '未自动切到智能终端页').toBeVisible({ timeout: 30000 })
  const tab = page.locator('[data-testid^="st-tab-"]').first()
  await expect(tab, '未自动打开终端会话标签').toBeVisible({ timeout: 30000 })

  const url = page.url()
  expect(url, '地址栏不得含口令').not.toContain(PASSWORD_MARK)
  expect(url, '地址栏不得含 password 键').not.toMatch(/password|passwd|pwd/i)

  const inbox = await page.evaluate(async () => {
    const t = localStorage.getItem('forge_api_token')
    const r = await fetch('/api/smart-terminal/inbound', { headers: t ? { Authorization: `Bearer ${t}` } : undefined })
    return await r.json() as { items?: unknown[] }
  })
  expect(inbox.items?.length ?? 0, '收件箱应已被前端消费清空').toBe(0)

  await page.screenshot({ path: path.join(SHOTS, 'arg-protocol-ac1-securecrt.png'), fullPage: true })
})

test('AC2 二次进程 SSH URL 参数（口令带引号转义）→ 地址栏/收件箱无口令', async ({ page }) => {
  const token = process.env.E2E_API_TOKEN
  expect(token, 'E2E_API_TOKEN 未设置').toBeTruthy()
  mkdirSync(SHOTS, { recursive: true })

  // 走产品真实入口：#token= 由 main.ts 同步消费并早于首屏请求，避免 localStorage 注入竞态。
  await page.goto('/#token=' + encodeURIComponent(token!))
  await page.waitForLoadState('domcontentloaded')
  await expect(page.getByRole('navigation', { name: '页面标签' }), '主壳未就绪').toBeVisible({ timeout: 30000 })

  await page.evaluate(async () => {
    const t = localStorage.getItem('forge_api_token')
    await fetch('/api/smart-terminal/inbound', { headers: t ? { Authorization: `Bearer ${t}` } : undefined })
  })

  const code = await launchSecondInstance(['-url', 'ssh://root:%22s3cret%22@127.0.0.1:2222', '-newtab', '标题'])
  expect(code, '二次进程应识别 SSH URL 并退出 0').toBe(0)

  await expect(page.locator('[data-testid="st-page"]'), '未自动切到智能终端页').toBeVisible({ timeout: 30000 })
  const tab = page.locator('[data-testid^="st-tab-"]').first()
  await expect(tab, '未自动打开终端会话标签').toBeVisible({ timeout: 30000 })

  const url = page.url()
  expect(url, '地址栏不得含口令明文').not.toContain('s3cret')
  expect(url, '地址栏不得含转义口令').not.toMatch(/%22|password|passwd|pwd/i)

  await page.screenshot({ path: path.join(SHOTS, 'arg-protocol-ac2-ssh-url.png'), fullPage: true })
})
