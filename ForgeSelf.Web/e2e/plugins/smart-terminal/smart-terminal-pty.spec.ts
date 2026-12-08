import { expect, test } from '@playwright/test'
import { mkdirSync, readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import path from 'node:path'
import { injectRealApiKey } from '../../helpers/real-auth'

/**
 * 智能终端「真终端 (PTY)」冒烟 e2e（真实浏览器全链路）：
 * 新建 PTY 会话 → xterm 双向交互（回显+命令输出）→ 视口 resize 端到端同步（浏览器 WS → vite 代理 → ConPTY）
 * → exit 帧 → 关标签。终端内容经 PtyTerminal 的只读观测口（window.__ST_PTY_DEBUG__）断言。
 * 新建会话浮层为 ElDialog（st-new-session-dialog / st-new-kind-pty）。
 */
const manifest = JSON.parse(
  readFileSync(fileURLToPath(new URL('../../../../Plugins/SmartTerminal/plugin.json', import.meta.url)), 'utf-8'),
) as { frontend?: { route?: string } }
const ROUTE = manifest.frontend?.route ?? '/smart-terminal'
const SHOTS = path.resolve(fileURLToPath(new URL('../../../screenshots/e2e/smart-terminal', import.meta.url)))

test.describe('smart-terminal PTY smoke', () => {
  // PTY 会话共享同一宿主（8 会话上限、ConPTY 子进程启动洪峰、WS 泵线程池）：
  // 两用例并行时测试1 的 resize 端到端同步会被测试2 连开 3 终端干扰而超时（2026-12-03 双 worker 确定性失败、
  // 单 worker 2/2 绿；真实预览按测试1 全时序回放 2ms 即同步，产品链路无缺陷）。参照 im-gateway 先例串行化。
  test.describe.configure({ mode: 'serial' })
  test.describe.configure({ timeout: 240_000 })

  async function ptySessionDto(page: import('@playwright/test').Page, id: string) {
    const token = await page.evaluate(() => localStorage.getItem('forge_api_token'))
    const res = await page.request.get(`/api/smart-terminal/pty/sessions/${id}`, {
      headers: token ? { Authorization: `Bearer ${token}` } : undefined,
    })
    expect(res.ok(), `GET pty session ${id} → ${res.status()}`).toBe(true)
    const body = (await res.json()) as { data?: Record<string, unknown> } & Record<string, unknown>
    return (body.data ?? body) as { cols: number; rows: number; status: string }
  }

  test('PTY 会话真实交互：双向 I/O + 窗口尺寸同步 + 进程退出', async ({ page }) => {
    const errors: string[] = []
    page.on('pageerror', (e) => errors.push(String(e)))
    mkdirSync(SHOTS, { recursive: true })

    await injectRealApiKey(page)
    await page.goto('/')
    await page.waitForResponse((r) => r.url().includes('/api/plugin/frontend-manifest') && r.ok(), { timeout: 30_000 }).catch(() => null)
    await page.goto(ROUTE)
    await page.waitForLoadState('networkidle')
    await expect(page.locator('.h1')).toContainText(/智能终端/, { timeout: 20_000 })

    // PTY 入口按 meta 探测出现（不支持的机器此断言即失败，属环境而非代码）
    await page.getByTestId('st-new-session').click()
    const ptyKindBtn = page.getByTestId('st-new-kind-pty')
    await expect(ptyKindBtn, 'pty meta supported=false？查 GET /api/smart-terminal/pty/meta').toBeVisible({ timeout: 20_000 })
    await ptyKindBtn.click()
    await expect(page.getByTestId('st-pty-hint')).toBeVisible()

    // 记录当前 PTY 会话集合差集找新会话 id（不硬编码壳 id，用默认检测壳）
    // 注意：pty sessions 端点直接返回 JSON 数组（Ok(list)），无 {data} 信封，两种形态都兼容
    const token = await page.evaluate(() => localStorage.getItem('forge_api_token'))
    const listJson = async (): Promise<{ id: string }[]> => {
      const res = await page.request.get('/api/smart-terminal/pty/sessions', {
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
      })
      const body = (await res.json()) as { data?: { id: string }[] } | { id: string }[]
      return Array.isArray(body) ? body : (body.data ?? [])
    }
    const beforeIds = new Set((await listJson()).map((s) => s.id))
    await page.getByTestId('st-new-session-submit').click()

    await expect(page.getByTestId('st-pty-panel')).toBeVisible({ timeout: 30_000 })
    const sid = (await listJson()).map((s) => s.id).find((x) => !beforeIds.has(x))
    expect(sid, '新建的 PTY 会话未出现在列表中').toBeTruthy()

    // WS 接入完成（观测口状态机 connected）
    await expect
      .poll(() => page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { state: () => string } }).__ST_PTY_DEBUG__?.state() ?? ''), { timeout: 30_000 })
      .toBe('connected')
    await page.screenshot({ path: path.join(SHOTS, 'pty-connected.png') })

    // —— 双向交互：输入直达 shell，回显 + 命令输出都应出现 ——
    const marker = `ST-E2E-${Math.random().toString(36).slice(2, 8).toUpperCase()}`
    await page.locator('.pty-host').click()
    await page.keyboard.type(`echo ${marker}`)
    await page.keyboard.press('Enter')
    await expect
      .poll(
        async () => {
          const text: string = await page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { bufferText: () => string } }).__ST_PTY_DEBUG__?.bufferText() ?? '')
          return (text.match(new RegExp(marker, 'g')) ?? []).length
        },
        { timeout: 30_000, intervals: [500, 1000, 2000] },
      )
      .toBeGreaterThanOrEqual(2)

    // —— 窗口尺寸同步：改视口 → xterm fit → WS 控制帧 → 服务端 Resize ——
    const size0 = await page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { size: () => { cols: number; rows: number } | null } }).__ST_PTY_DEBUG__?.size() ?? null)
    expect(size0, '观测口无终端尺寸').not.toBeNull()
    await page.setViewportSize({ width: 640, height: 420 })
    await expect
      .poll(() => page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { size: () => { cols: number; rows: number } | null } }).__ST_PTY_DEBUG__?.size()?.cols ?? 0), { timeout: 15_000 })
      .toBeLessThan(size0!.cols)
    // 轮询等到服务端尺寸跟上（固定短等待在 pwsh 重绘洪峰下会误报：控制帧落库有排队）
    await expect
      .poll(async () => {
        const d = await ptySessionDto(page, sid!)
        const s = await page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { size: () => { cols: number; rows: number } | null } }).__ST_PTY_DEBUG__?.size() ?? null)
        return s !== null && d.cols === s.cols && d.rows === s.rows
      }, { timeout: 20_000, intervals: [500, 1000, 2000] })
      .toBe(true)
    const sizeNow = await page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { size: () => { cols: number; rows: number } | null } }).__ST_PTY_DEBUG__?.size() ?? null)
    const dto = await ptySessionDto(page, sid!)
    expect(
      { server: `${dto.cols}x${dto.rows}`, client: `${sizeNow?.cols}x${sizeNow?.rows}` },
      'resize 未同步到服务端',
    ).toEqual({ server: `${sizeNow!.cols}x${sizeNow!.rows}`, client: `${sizeNow!.cols}x${sizeNow!.rows}` })
    await page.screenshot({ path: path.join(SHOTS, 'pty-resized.png') })

    // —— exit 帧：输入 exit → 面板状态翻转为 exited ——
    await page.locator('.pty-host').click()
    await page.keyboard.type('exit')
    await page.keyboard.press('Enter')
    await expect(page.getByTestId('st-pty-state-exited')).toBeVisible({ timeout: 30_000 })
    await page.screenshot({ path: path.join(SHOTS, 'pty-exited.png') })

    // 关标签不应报错；页面无未处理 JS 异常
    await page.locator('[data-testid^="st-tab-close-"]').first().click()
    await expect(page.getByTestId('st-pty-panel')).toHaveCount(0, { timeout: 15_000 })
    expect(errors, `页面 JS 异常：${errors.join(' | ')}`).toEqual([])
  })

  test('「+」快捷开默认终端：免弹窗直建 PTY，工作目录=用户主目录，下拉可选终端', async ({ page }) => {
    await injectRealApiKey(page)
    await page.goto('/')
    await page.waitForResponse((r) => r.url().includes('/api/plugin/frontend-manifest') && r.ok(), { timeout: 30_000 }).catch(() => null)
    await page.goto(ROUTE)
    await page.waitForLoadState('networkidle')

    // 空态出现「打开终端」快捷主按钮（PTY meta 探测就绪后渲染）
    const emptyAdd = page.getByTestId('st-empty-pty-add')
    await expect(emptyAdd, 'PTY 支持但空态未出「打开终端」？查 GET /pty/meta').toBeVisible({ timeout: 20_000 })

    // 记录既有 PTY 会话，点「打开终端」应免弹窗直建一个
    const token = await page.evaluate(() => localStorage.getItem('forge_api_token'))
    const metaRes = await page.request.get('/api/smart-terminal/pty/meta', {
      headers: token ? { Authorization: `Bearer ${token}` } : undefined,
    })
    expect(metaRes.ok()).toBe(true)
    const meta = (await metaRes.json()) as { supported: boolean; defaultShellId?: string | null }
    expect(meta.supported, 'PTY meta supported=false？').toBe(true)
    const listJson = async (): Promise<{ id: string; cwd?: string; shellId?: string }[]> => {
      const res = await page.request.get('/api/smart-terminal/pty/sessions', {
        headers: token ? { Authorization: `Bearer ${token}` } : undefined,
      })
      const body = (await res.json()) as { data?: { id: string; cwd?: string; shellId?: string }[] } | { id: string; cwd?: string; shellId?: string }[]
      return Array.isArray(body) ? body : (body.data ?? [])
    }
    const beforeIds = new Set((await listJson()).map((s) => s.id))
    await emptyAdd.click()

    await expect(page.getByTestId('st-pty-panel')).toBeVisible({ timeout: 30_000 })
    const created = (await listJson()).find((s) => !beforeIds.has(s.id))
    expect(created, '「打开终端」未创建 PTY 会话').toBeTruthy()
    // 工作目录回落用户主目录（后端 StStartDir.Resolve(null)）
    expect(created!.cwd, '默认终端工作目录应为用户主目录').toBeTruthy()
    // 单一真源回归守卫：缺省壳实建 == meta.defaultShellId（曾有「meta 报 pwsh 实开 cmd」双源缺陷）
    expect(created!.shellId, '「+」直开的壳应与 meta.defaultShellId 同源').toBe(meta.defaultShellId)

    // WS 接入 connected
    await expect
      .poll(() => page.evaluate(() => (window as unknown as { __ST_PTY_DEBUG__?: { state: () => string } }).__ST_PTY_DEBUG__?.state() ?? ''), { timeout: 30_000 })
      .toBe('connected')

    // tabbar 分体「+」：箭头下拉出终端菜单，含「默认」标记与「其他会话」入口
    await page.getByTestId('st-quick-caret').click()
    const menu = page.getByTestId('st-quick-menu')
    await expect(menu).toBeVisible()
    await expect(menu.locator('.qi-def').first(), '下拉未标注默认终端').toBeVisible()
    await expect(menu.getByTestId('st-quick-other')).toBeVisible()

    // 真点菜单项（Playwright 命中测试会拦截被 .tabbar overflow 裁剪的假可见——曾有此缺陷）
    const idsBeforeItem = new Set((await listJson()).map((s) => s.id))
    await menu.locator('.quick-item').first().click()
    await expect
      .poll(async () => (await listJson()).filter((s) => !idsBeforeItem.has(s.id)).length, { timeout: 30_000 })
      .toBe(1)
    const picked = (await listJson()).find((s) => !idsBeforeItem.has(s.id))!
    // 列表首项 = cmd 壳（检测器输出顺序），确认点到的是真实终端项
    expect(picked.shellId).toBe('cmd')

    // 主按钮「+」再直开第二个默认终端标签。注意：面板只渲染活动标签（单 pane），
    // 所以断言 = 后端多出第二个会话 + 新标签出现 + 活动面板仍为 1 个。
    const idsMid = new Set((await listJson()).map((s) => s.id))
    await page.getByTestId('st-tab-new').click()
    await expect
      .poll(async () => (await listJson()).filter((s) => !idsMid.has(s.id)).length, { timeout: 30_000 })
      .toBe(1)
    const second = (await listJson()).find((s) => !idsMid.has(s.id))!
    await expect(page.getByTestId(`st-tab-${second.id}`)).toBeVisible()
    await expect(page.getByTestId('st-pty-panel')).toHaveCount(1)
  })
})
