import { test, expect } from '@playwright/test'
import { mkdirSync, writeFileSync, existsSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { injectRealApiKey } from '../../helpers/real-auth'
import {
  PLUGIN_ROUTE,
  PLUGIN_VERSION,
  BACKEND_URL,
  ENTRY_RE,
  api,
  makeProjectDir,
  openSems,
  openProject,
  gotoSection,
  enterDirectoryInPicker,
  clickMessageBoxButton,
  attachCollectors,
  dumpEvidence,
  type ProjectsBody,
} from '../../helpers/sems'
import { withDbWriteLock } from '../../helpers/db-write-lock'
import { mcpPost } from '../../helpers/mcp-rpc'

/**
 * 统一 e2e（插件层）：sems 插件（真实后端，零 mock）。
 * 复用 globalSetup 拉起的整套环境（宿主与前端 dev 端口由 PILOT-050 动态派生，临时数据目录全新）。
 *
 * 覆盖四组诉求（对应 docs/ai/pilot/sems-selfcontained-mcp-tools/02-spec.md AC13/AC14/AC15/AC16）：
 *  A. 远程加载冒烟 + 界面自洽证据（版本徽标、登记入口、不再把用户支去别的页面）
 *  B. 插件内部全生命周期：登记项目 → 刷新持久 → 加命令 → 启动 → 停止 → 移除（取消零请求 / 确认生效）
 *  C. 经 McpCenter 对外提供工具：list_tools 枚举到 24 个 sems_* 工具，且真调结果与界面数据一致
 *  D. 规格主链路：新建规格 → 关联变更 → 登记验收用例 → 按标识反查
 *
 * S5 修复要点（2026-12-13）：
 *  1. 选择器：产品界面是「项目工作台」（SemsView.vue → WorkbenchView.vue），根类 `.sems-root`
 *     （经典界面 LegacySemsView.vue 的 `.sems` 不在产品路径上）。断言全部改到工作台结构上。
 *  2. 并发：去掉文件级 `mode:'serial'`（它把「顺序」和「一条红即跳过整文件」绑死）。
 *     改为「用例级独立 + 写操作跨进程串行」——写操作经 helpers/db-write-lock.ts 的跨进程锁
 *     串行（共享 SQLite 库并行写会撞写锁），用例之间互不依赖、互不吞掉。
 *  3. MCP 应答：Streamable HTTP 在带 `Accept: text/event-stream` 时回 SSE，按 content-type 分支解析
 *     （helpers/mcp-rpc.ts），不再无条件 res.json()。
 *
 * 数据安全：临时项目目录**只创建不删除**（plugin-development 铁律 10）。
 */

/** 取证产物目录（截图 + 网络/控制台日志 + MCP 协议日志）。 */
const OUT_DIR = path.resolve(fileURLToPath(new URL('../../../screenshots/e2e/sems', import.meta.url)))

/**
 * 对外 sems_* 工具全量清单（真源 = Plugins/Sems/SemsPlugin.cs 的 RegisterToolExtensions，
 * 24 个：22 个档案/命令/会话/规格 + sems_git_status + sems_git_log）。
 * 旧用例写的是 13 个（2026-10-30 时的工具面），插件此后新增了规格族与 Git 族工具 →
 * 断言停在旧工具面上（陈旧断言，非产品缺陷），此处按现行注册清单逐个对齐。
 */
const SEMS_TOOLS = [
  'sems_list_projects',
  'sems_register_project',
  'sems_update_project',
  'sems_remove_project',
  'sems_list_commands',
  'sems_add_command',
  'sems_update_command',
  'sems_delete_command',
  'sems_list_runs',
  'sems_check_runs',
  'sems_run_command',
  'sems_stop_command',
  'sems_stop_run',
  'sems_create_spec',
  'sems_add_spec_version',
  'sems_get_spec',
  'sems_list_specs',
  'sems_link_spec',
  'sems_list_spec_links',
  'sems_find_spec_by_ref',
  'sems_link_spec_case',
  'sems_get_spec_coverage',
  'sems_git_status',
  'sems_git_log',
]

test.describe('统一 e2e（插件层）：sems 界面远程加载（真实后端，零 mock）', () => {
  test('远程插件界面渲染 + 入口 JS 200 + 工作台标题 + 版本徽标 + 自洽入口 + 无致命报错', async ({ page }) => {
    test.setTimeout(90000)
    mkdirSync(OUT_DIR, { recursive: true })
    const evidence = attachCollectors(page)

    // SPA 启动即拉 /api/plugin/frontend-manifest（鉴权端点）注册 /sems 路由，
    // 无 token 时 401 → 路由不注册 → main 空白（e2e 实抓教训，必须 goto 前注入）
    await injectRealApiKey(page)

    await page.goto(PLUGIN_ROUTE)

    // 真实根类 = .sems-root（SemsView.vue）；.sems 属经典视图，默认不渲染
    const pluginRoot = page.locator('.sems-root')
    const errorPanel = page.locator('.plugin-view-state--error')
    const loadingPanel = page.locator('.plugin-view-state--loading')

    try {
      await expect(pluginRoot.or(errorPanel).or(loadingPanel)).toBeVisible({ timeout: 30000 })
    } catch (e) {
      // 失败取证：路由没挂上时 main 是空的，需要在超时前把现场抓下来再重抛
      const diag = await page.evaluate(async () => {
        const token = localStorage.getItem('forge_api_token')
        const manifest = await (async (): Promise<string> => {
          try {
            const res = await fetch('/api/plugin/frontend-manifest', {
              headers: token ? { Authorization: `Bearer ${token}` } : {},
            })
            const body = (await res.json()) as { data?: { id?: string }[] }
            return `${res.status} ids=${JSON.stringify((body.data ?? (body as unknown as { id?: string }[])).map?.((x) => x.id) ?? '(shape?)')}`
          } catch (err) {
            return `fetch 异常：${err instanceof Error ? err.message : String(err)}`
          }
        })()
        return {
          url: location.href,
          hasToken: !!token,
          manifest,
        }
      })
      dumpEvidence(OUT_DIR, 'sems-failure', evidence, [
        `URL: ${diag.url}`,
        `localStorage token: ${diag.hasToken}`,
        `frontend-manifest: ${diag.manifest}`,
      ])
      throw e
    }
    await expect(pluginRoot.or(errorPanel)).toBeVisible({ timeout: 30000 })

    const rendered = (await pluginRoot.count()) > 0
    const errorText = rendered ? '(未渲染错误占位)' : await errorPanel.innerText()

    await page.screenshot({ path: path.join(OUT_DIR, 'sems.png'), fullPage: true })

    const rootStyle = await page.evaluate(() => {
      const el = document.querySelector('.sems-root')
      if (!el) return '(no plugin root)'
      const s = getComputedStyle(el as Element)
      return `background=${s.backgroundColor} color=${s.color}`
    })

    const extra = [
      `渲染状态: ${rendered ? '插件根节点已渲染' : '渲染失败占位'}`,
      `错误占位内容: ${errorText.replace(/\n/g, ' | ')}`,
      `插件根节点计算样式: ${rootStyle}`,
    ]
    dumpEvidence(OUT_DIR, 'sems', evidence, extra)

    // ---- 断言 1：插件界面根节点真的渲染出来 ----
    expect(rendered, `插件界面未渲染，错误占位内容：${errorText}`).toBe(true)

    // ---- 断言 2：远程入口 JS 200 且 MIME 为 JS ----
    await expect
      .poll(() => evidence.network.find((l) => ENTRY_RE.test(l)) ?? '', {
        message: '未捕获到 /plugins/sems/web/dist/index.js 请求',
        timeout: 15000,
      })
      .toMatch(/^200 /)
    const entryHit = evidence.network.find((l) => ENTRY_RE.test(l)) as string
    expect(entryHit).toContain('javascript')

    // ---- 断言 3：工作台标题 + 版本徽标（铁律 13：走查时能确认当前跑的是哪版）----
    await expect(page.locator('.wb-brandline h1')).toHaveText('项目工作台', { timeout: 15000 })
    await expect(page.locator('.wb-version')).toHaveText(`v${PLUGIN_VERSION}`)
    // 这里只校验「徽标 == 清单版本」与版本号格式；「改了内容必须升版」属发布纪律，
    // 不在断言里写死具体版本字面量，否则每次正常升版都会把用例拖红。
    expect(PLUGIN_VERSION, 'plugin.json Version 必须是 x.y.z').toMatch(/^\d+\.\d+\.\d+$/)

    // ---- 断言 4：界面自洽入口存在，且不再把用户支去别的页面 ----
    // 「登记项目」是工作台自己的入口（项目列表页头 / 空态两处都有，取第一个）
    await expect(page.getByRole('button', { name: '登记项目' }).first()).toBeVisible()
    const rootText = await page.locator('.sems-root').innerText()
    expect(rootText).not.toMatch(/请前往.*AI Agent.*页/)

    // ---- 断言 5：无模块解析 / 组件解析 / 导出缺失类报错 ----
    const fatalPatterns = [
      /Failed to resolve component/i,
      /does not provide an export named/i,
      /Failed to (fetch|resolve) dynamically imported module/i,
      /Failed to load module script/i,
      /is not defined/i,
    ]
    const fatal = evidence.consoleErrors.filter((line) => fatalPatterns.some((re) => re.test(line)))
    expect(fatal, `控制台出现致命报错：\n${fatal.join('\n')}`).toEqual([])

    const box = await page.locator('.sems-root').boundingBox()
    expect(box, '插件根节点未渲染出可见尺寸').not.toBeNull()
    expect(box && box.width > 0 && box.height > 0, '插件根节点尺寸为 0，疑似未真正渲染').toBe(true)

    await page.screenshot({ path: path.join(OUT_DIR, 'sems-after.png'), fullPage: true })
  })
})

test.describe('统一 e2e（插件层）：sems 项目全生命周期（登记→持久→命令→启停→移除）', () => {
  test('界面不依赖其他插件即可完成项目生命周期', async ({ page }) => {
    test.setTimeout(600000)
    mkdirSync(OUT_DIR, { recursive: true })
    const evidence = attachCollectors(page)
    const dir = makeProjectDir('lifecycle')
    const projectName = path.basename(dir)

    // 记录 DELETE 请求，用于「取消 → 一个请求都不发」这条语义
    const deletes: string[] = []
    page.on('request', (req) => {
      if (req.method() === 'DELETE' && /\/api\/projects\/\d+/.test(req.url())) deletes.push(req.url())
    })

    // 写操作（登记 / 加命令 / 移除）跨进程串行：共享 SQLite 库并行写会撞写锁
    await withDbWriteLock(async () => {
      await openSems(page)

      // ---- 1. 登记项目（工作台「登记项目」→ 目录浏览器 → 目录选择器）----
      await page.getByRole('button', { name: '登记项目' }).first().click()
      await expect(page.locator('.browser'), '应进入目录浏览器').toBeVisible({ timeout: 15000 })
      await page.getByRole('button', { name: '目录选择器' }).click()
      const picker = page.locator('.dpick__box')
      await expect(picker).toBeVisible()
      await enterDirectoryInPicker(page, dir)
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-picker.png'), fullPage: true })

      await picker.getByRole('button', { name: '选择此目录' }).click()
      await expect(picker).toHaveCount(0)
      await expect(
        page.locator('.project-name, .project-card-title', { hasText: projectName }).first(),
        '登记后应回到项目列表并看到该项目',
      ).toBeVisible({ timeout: 20000 })

      // 登记来源必须是 manual（与 AIAgent 的 ai-agent 区分）
      const afterAdd = await api<ProjectsBody>('/api/projects')
      const mine = afterAdd.projects.find((p) => p.root === dir)
      expect(mine, '后端应能查到刚登记的项目').toBeTruthy()
      expect(mine!.source).toBe('manual')

      // ---- 2. 刷新页面仍在（登记即落盘，无需再点保存）----
      await page.reload()
      await expect(
        page.locator('.project-name, .project-card-title', { hasText: projectName }).first(),
        '刷新后项目应仍在列表里',
      ).toBeVisible({ timeout: 20000 })

      // ---- 3. 进入项目 → 运行页 → 新增一条命令 ----
      await openProject(page, projectName)
      await gotoSection(page, '运行')
      await expect(page.locator('.task-layout'), '应进入运行页').toBeVisible({ timeout: 15000 })
      await page.getByRole('button', { name: '添加', exact: true }).click()
      const dlg = page.locator('.cmd-dlg-box')
      await expect(dlg).toBeVisible()
      await dlg.locator('input[aria-label="命令名称"]').fill('e2e 常驻')
      await dlg.locator('input[aria-label="命令脚本"]').fill('ping -n 40 127.0.0.1')
      await dlg.getByRole('button', { name: '保存' }).click()
      await expect(dlg).toHaveCount(0)
      const taskRow = page.locator('.task-item', { hasText: 'e2e 常驻' })
      await expect(taskRow, '新命令应出现在运行页命令列表').toBeVisible({ timeout: 15000 })

      // 回归守卫：命令档案必须真落库（GET /api/projects 的 commands 概要非空）
      const withCommands = await api<ProjectsBody>('/api/projects')
      const mine2 = withCommands.projects.find((p) => p.root === dir)
      expect(mine2?.commands?.length, '命令应写进项目档案').toBeGreaterThan(0)

      // ---- 4. 启动 ----
      const runRespPromise = page.waitForResponse((r) => /\/api\/commands\/\d+\/run/.test(r.url()), {
        timeout: 30000,
      })
      await page.getByRole('button', { name: '启动', exact: true }).click()
      const runResp = await runRespPromise
      const runBody = await runResp.text().catch(() => '(不可读)')
      expect(runResp.ok(), `启动接口应 2xx，实际 ${runResp.status()}，响应：${runBody}`).toBeTruthy()
      try {
        await expect(taskRow.locator('.row-sub'), '命令行状态应变为「运行中」').toContainText('运行中', {
          timeout: 30000,
        })
        await expect(taskRow.locator('.row-sub'), '运行中应显示 PID').toContainText('PID', { timeout: 30000 })
      } catch (e) {
        // 失败取证：启动已 2xx 但界面没显示运行中 → 分辨「服务端无会话」还是「前端不显示」
        const runsServer = await api<{ total?: number; runs?: unknown[] }>('/api/runs').catch((err) => String(err))
        dumpEvidence(OUT_DIR, 'sems-run-failure', evidence, [
          `POST /run 响应：${runBody}`,
          `GET /api/runs（直连后端）：${JSON.stringify(runsServer)}`,
        ])
        throw e
      }
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-running.png'), fullPage: true })

      // ---- 5. 停止（本面板启动的会话直接停；停止面板捕获的外部进程才走二次确认）----
      await page.getByRole('button', { name: '停止', exact: true }).click()
      await expect(taskRow.locator('.row-sub'), '停止后状态应收敛为「已完成」').toContainText('已完成', {
        timeout: 30000,
      })

      // ---- 6. 移除项目：取消路径必须零请求 ----
      await page.locator('.project-select').click() // 回项目列表
      await expect(
        page.locator('.project-name, .project-card-title', { hasText: projectName }).first(),
        '应回到项目列表',
      ).toBeVisible({ timeout: 15000 })

      const deletesBefore = deletes.length
      await page
        .locator('.project-row, .project-card', { hasText: projectName })
        .locator('[aria-label="移除"]')
        .click()
      const removeBox = page.locator('.el-message-box')
      await expect(removeBox).toBeVisible()
      // 文案必须写明不动磁盘（避免用户误以为删工程文件）
      await expect(removeBox.locator('.el-message-box__message')).toContainText('不会删除磁盘')
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-remove-confirm.png'), fullPage: true })
      await clickMessageBoxButton(page, '取消')
      await expect(removeBox).toHaveCount(0)
      expect(deletes.length, '用户取消后不得发出任何 DELETE 请求').toBe(deletesBefore)
      await expect(
        page.locator('.project-name, .project-card-title', { hasText: projectName }).first(),
        '取消后项目仍在列表',
      ).toBeVisible()

      // ---- 7. 移除项目：确认路径生效并回到列表 ----
      await page
        .locator('.project-row, .project-card', { hasText: projectName })
        .locator('[aria-label="移除"]')
        .click()
      await clickMessageBoxButton(page, '确认移除')
      await expect(
        page.locator('.project-name, .project-card-title', { hasText: projectName }),
        '确认后项目应从列表消失',
      ).toHaveCount(0, { timeout: 20000 })

      const afterRemove = await api<ProjectsBody>('/api/projects')
      expect(afterRemove.projects.find((p) => p.root === dir), '档案应已从库里删除').toBeFalsy()
      // 磁盘目录必须原样存在（只删档案）
      expect(existsSync(dir), '移除项目绝不能删除磁盘目录').toBe(true)

      await page.screenshot({ path: path.join(OUT_DIR, 'sems-removed.png'), fullPage: true })
    })
  })
})

test.describe('统一 e2e（插件层）：sems 工具经 McpCenter 对外可达（真实 MCP 端口，零 mock）', () => {
  /** 网关端口由 McpCenter 运行时配置决定（mcp-center e2e 会临时改端口），故按 config 现值解析并等 /health 就绪。 */
  async function resolveMcpBase(): Promise<string> {
    const cfg = await api<{ data?: { listenUrl?: string } }>('/api/mcp-center/config')
    const base = cfg?.data?.listenUrl ?? `http://127.0.0.1:${process.env.FORGESELF_MCP_GATEWAY_PORT ?? '18891'}`
    const deadline = Date.now() + 60_000
    while (Date.now() < deadline) {
      try {
        const h = await fetch(`${base}/health`)
        if (h.ok) return base
      } catch {
        /* 热重启中 */
      }
      await new Promise((r) => setTimeout(r, 500))
    }
    throw new Error(`MCP 网关 /health 未在 60s 内就绪：${base}`)
  }

  function resultOf(resp: unknown): Record<string, unknown> {
    return (resp as { result: Record<string, unknown> }).result
  }

  /**
   * 万能工具调用 → 原始文本 + 解析结果。
   * 注意两种封套：宿主 list_tools 直出 `{total,keyword,tools[]}`；sems 工具出 `{success,data|error}`。
   * 失败时把**原始文本**放进断言消息，避免把「错误封套」误读成「空列表」。
   */
  async function callTool(base: string, tool: string, parameters: unknown, id: number): Promise<Record<string, unknown>> {
    const resp = await mcpPost(base, 'tools/call', { name: 'universal_tool', arguments: { tool, parameters } }, id)
    const result = resultOf(resp) as { content?: { text: string }[]; isError?: boolean }
    const raw = result.content?.[0]?.text ?? ''
    expect(result.isError ?? false, `${tool} 被网关判为错误，原始返回：${raw}`).toBe(false)
    let parsed: Record<string, unknown>
    try {
      parsed = JSON.parse(raw) as Record<string, unknown>
    } catch {
      throw new Error(`${tool} 返回不是 JSON，原始返回：${raw}`)
    }
    return parsed
  }

  /** sems 工具封套断言（成功路径），失败时带原始 error 文案。 */
  function unwrap(payload: Record<string, unknown>, tool: string): Record<string, unknown> {
    expect(payload.success, `${tool} 返回 success=false，原始返回：${JSON.stringify(payload)}`).toBe(true)
    return (payload.data ?? {}) as Record<string, unknown>
  }

  /** 从 list_tools 返回里取工具数组（两种封套都兼容）。 */
  function toolsOf(payload: Record<string, unknown>): { name: string; description?: string; parametersSchema?: unknown }[] {
    const direct = payload.tools
    if (Array.isArray(direct)) return direct as { name: string }[]
    const nested = (payload.data as Record<string, unknown> | undefined)?.tools
    if (Array.isArray(nested)) return nested as { name: string }[]
    throw new Error(`list_tools 返回里没有 tools 数组，原始返回：${JSON.stringify(payload)}`)
  }

  test('list_tools 能枚举全部 24 个 sems 工具，且真调结果与界面同一份数据', async () => {
    test.setTimeout(600000)
    mkdirSync(OUT_DIR, { recursive: true })

    // 整条用例持写锁：本用例要断言「外部看到的项目总数 == 界面看到的总数」，
    // 中途被别的用例写库会让两次读数不一致（同一份真相的断言才有意义）。
    await withDbWriteLock(async () => {
      const base = await resolveMcpBase()
      const evidence: string[] = [`gateway: ${base}`]

      // 1) 对外仍然只有 universal_tool 一个入口（sems 接入不改变对外形态）
      const list = await mcpPost(base, 'tools/list', {}, 1)
      const tools = resultOf(list).tools as { name: string }[]
      expect(tools.map((t) => t.name)).toEqual(['universal_tool'])
      evidence.push(`tools/list: ${JSON.stringify(tools.map((t) => t.name))}`)

      // 2) 先证「外部确实能路由到 sems 工具」，再证「可被枚举发现」（顺序有意：前者是能力本身）
      const dir = makeProjectDir('mcp-chain')
      const registered = unwrap(
        await callTool(base, 'sems_register_project', { root: dir, name: 'MCP 登记的项目' }, 2),
        'sems_register_project',
      )
      const project = registered.project as { id: number; root: string; name: string; source: string }
      expect(project.root).toBe(dir)
      expect(project.name).toBe('MCP 登记的项目')
      expect(project.source).toBe('manual')
      evidence.push(`sems_register_project -> ${JSON.stringify(project)}`)

      // 3) 经 list_tools 发现 sems 工具（铁律 18：外部调用方要能发现能力）
      const discovery = await callTool(base, 'list_tools', { keyword: 'sems', includeSchema: true }, 3)
      const found = toolsOf(discovery)
      const names = found.map((t) => t.name).sort()
      for (const expected of SEMS_TOOLS) expect(names, `list_tools 应含 ${expected}`).toContain(expected)
      // 枚举到的 sems_* 工具集与注册清单**完全一致**（既不缺，也不多出没登记的工具）
      expect(
        names.filter((n) => n.startsWith('sems_')),
        '经 list_tools 枚举到的 sems_* 工具集应与 SemsPlugin 注册清单一致',
      ).toEqual([...SEMS_TOOLS].sort())
      // schema 随枚举一起可见（外部据此知道怎么传参）
      const withSchema = found.find((t) => t.name === 'sems_register_project')
      expect(withSchema?.description, 'sems 工具说明应随 list_tools 返回').toBeTruthy()
      const schema = withSchema?.parametersSchema as { required?: string[] } | undefined
      expect(schema?.required, 'includeSchema=true 应带回参数 schema（含 required）').toContain('root')
      evidence.push(`list_tools keyword=sems: ${JSON.stringify(names)}`)

      // 4) 外部查询与界面/后端一致（同一份真相）
      const listed = unwrap(await callTool(base, 'sems_list_projects', {}, 4), 'sems_list_projects')
      const webView = await api<ProjectsBody>('/api/projects')
      expect(listed.total, '外部经 MCP 看到的项目数应与界面一致').toBe(webView.total)
      expect(
        (listed.projects as { id: number }[]).some((p) => p.id === project.id),
        '外部列表应含刚登记的项目',
      ).toBe(true)
      evidence.push(`sems_list_projects total=${String(listed.total)} / GET api/projects total=${webView.total}`)

      // 5) 命令闭环（外部只按 id 操作已登记对象）
      const added = unwrap(
        await callTool(base, 'sems_add_command', { projectId: project.id, name: 'mcp 命令', script: 'echo hi' }, 5),
        'sems_add_command',
      )
      const commandId = added.commandId as number
      const cmds = unwrap(await callTool(base, 'sems_list_commands', { projectId: project.id }, 6), 'sems_list_commands')
      expect((cmds.commands as { id: number }[]).map((c) => c.id)).toContain(commandId)

      expect((await callTool(base, 'sems_update_command', { commandId, name: 'mcp 命令改' }, 7)).success).toBe(true)
      expect((await callTool(base, 'sems_update_project', { id: project.id, type: 'tool', tags: 'e2e' }, 8)).success).toBe(true)
      expect((await callTool(base, 'sems_delete_command', { commandId }, 9)).success).toBe(true)

      // 6) 缺必填参数必须被拒（schema 的 required 真实生效）
      const missing = await mcpPost(
        base,
        'tools/call',
        { name: 'universal_tool', arguments: { tool: 'sems_register_project', parameters: {} } },
        10,
      )
      const missingResult = resultOf(missing) as { isError: boolean; content: { text: string }[] }
      expect(missingResult.isError).toBe(true)
      expect(missingResult.content[0].text).toMatch(/必填参数|参数验证失败|INVALID/i)
      evidence.push(`required 拒绝: ${missingResult.content[0].text}`)

      // 7) 运行类工具走查一遍语义（不真起进程：命令已删，启动应被拒且给出可读原因）
      const runGone = await mcpPost(
        base,
        'tools/call',
        { name: 'universal_tool', arguments: { tool: 'sems_run_command', parameters: { commandId } } },
        11,
      )
      const runGoneText = (resultOf(runGone) as { content: { text: string }[]; isError?: boolean }).content[0].text
      // 信封是 JSON 串（可能带 \uXXXX 转义），解析后断言而非裸子串匹配
      const runGoneEnv = JSON.parse(runGoneText) as { success: boolean; error: string }
      expect(runGoneEnv.success).toBe(false)
      expect(runGoneEnv.error).toContain('命令不存在')
      const runsList = unwrap(await callTool(base, 'sems_list_runs', {}, 12), 'sems_list_runs')
      expect(typeof runsList.total).toBe('number')
      evidence.push(`sems_run_command(已删命令): ${runGoneText} / list_runs total=${String(runsList.total)}`)

      // 8) 移除项目（级联清干净，不给后续会话留垃圾档案；磁盘目录保留）
      const removed = await callTool(base, 'sems_remove_project', { id: project.id }, 13)
      expect(removed.success, `sems_remove_project 失败，原始返回：${JSON.stringify(removed)}`).toBe(true)
      expect(existsSync(dir), '移除只删档案，磁盘目录必须还在').toBe(true)
      const finalView = await api<ProjectsBody>('/api/projects')
      expect(finalView.projects.find((p) => p.root === dir), '外部移除后界面也不应再看到该项目').toBeFalsy()
      evidence.push(`sems_remove_project ok, final total=${finalView.total}`)

      mkdirSync(OUT_DIR, { recursive: true })
      writeFileSync(path.join(OUT_DIR, 'mcp-tool-chain.log'), evidence.join('\n'), 'utf8')
      console.log(`\n[evidence] sems 工具经 MCP 对外链路通过，证据 ${evidence.length} 行\n${evidence.join('\n')}\n`)
    })
  })

  test('管理面鉴权：无令牌访问 sems 端点必须 401（含新增三端点）', async () => {
    const targets: Array<[string, string]> = [
      ['GET', '/api/projects'],
      ['POST', '/api/projects'],
      ['DELETE', '/api/projects/1'],
      ['GET', '/api/projects/browse'],
      ['GET', '/api/projects/1/commands'],
      ['GET', '/api/runs'],
      ['POST', '/api/runs/check'],
      ['GET', '/api/projects/1/specs'],
      ['POST', '/api/projects/1/specs'],
      ['GET', '/api/projects/1/specs/by-ref?kind=commit&ref=none'],
    ]
    for (const [method, p] of targets) {
      const res = await fetch(`${BACKEND_URL}${p}`, {
        method,
        headers: { 'Content-Type': 'application/json' },
        body: method === 'POST' ? '{}' : undefined,
      })
      expect(res.status, `${method} ${p} 未带令牌应被拒（401/403），实际 ${res.status}`).toBe(401)
    }
    // count 是首页统计卡的公开端点（既有 AllowAnonymous 设计），显式记录其现状
    const count = await fetch(`${BACKEND_URL}/api/projects/count`)
    expect(count.status).toBe(200)
  })
})

test.describe('统一 e2e（插件层）：sems 规格主链路', () => {
  test('项目规格页里创建规格、关联变更、登记用例并反查', async ({ page }) => {
    test.setTimeout(600000)
    mkdirSync(OUT_DIR, { recursive: true })
    const dir = makeProjectDir('specs')
    const projectName = path.basename(dir)

    await withDbWriteLock(async () => {
      // 登记走 API（本用例聚焦规格链路；登记的界面路径由「项目全生命周期」用例覆盖）
      const reg = await api<{ success: boolean; project: { id: number } }>(
        '/api/projects',
        'POST',
        { root: dir, name: projectName },
      )
      expect(reg.success, '登记项目应成功').toBe(true)
      const projectId = reg.project.id

      await openSems(page)
      await openProject(page, projectName)
      await gotoSection(page, '规格')
      await expect(page.locator('.specs__title'), '应进入项目规格页').toBeVisible({ timeout: 20000 })
      await expect(page.getByText('还没有规格。')).toBeVisible({ timeout: 15000 })

      await page.getByRole('button', { name: '新建规格' }).click()
      const dlg = page.locator('.specdlg__box')
      await expect(dlg).toBeVisible()
      await dlg.locator('.specdlg__field', { hasText: '标题' }).locator('input').fill('e2e 规格')
      await dlg.locator('.specdlg__field', { hasText: '正文' }).locator('textarea').fill('规格正文')
      await dlg.locator('textarea[placeholder*="AC1"]').fill('AC1 能看到标题')
      await dlg.getByRole('button', { name: '保存' }).click()
      await expect(dlg).toHaveCount(0)
      await expect(page.locator('.specs__row', { hasText: 'e2e 规格' })).toBeVisible({ timeout: 15000 })

      const listed = await api<{ specs: { specId: string; title: string; version: number }[] }>(
        `/api/projects/${projectId}/specs`,
      )
      const created = listed.specs.find((s) => s.title === 'e2e 规格')
      expect(created, '后端应返回刚创建的规格').toBeTruthy()
      expect(created!.version).toBe(1)

      await expect(page.locator('.specs__content')).toContainText('规格正文')
      await page.getByRole('button', { name: '关联变更' }).click()
      await expect(dlg).toBeVisible()
      await dlg.locator('.specdlg__field', { hasText: '标识' }).locator('input').fill('e2e-ref-1')
      await dlg.getByRole('button', { name: '保存' }).click()
      await expect(dlg).toHaveCount(0)
      await expect(page.getByText('commit · e2e-ref-1')).toBeVisible({ timeout: 15000 })

      await page.getByRole('button', { name: '登记用例' }).click()
      await expect(dlg).toBeVisible()
      await dlg.locator('.specdlg__field', { hasText: '用例标识' }).locator('input').fill('sems.spec.ts::specs')
      await dlg.getByRole('button', { name: '保存' }).click()
      await expect(dlg).toHaveCount(0)
      await expect(page.locator('.specs__cstate').first()).toHaveText('已登记 1 条', { timeout: 15000 })
      await expect(page.locator('.specs__note')).toContainText('不表示用例已通过')

      await page.getByLabel('反查标识').fill('e2e-ref-1')
      await page.getByRole('button', { name: '反查' }).click()
      await expect(page.locator('.specs__hit', { hasText: created!.specId })).toBeVisible({ timeout: 15000 })

      const coverage = await api<{ coverage: { items: { id: string; linked: boolean }[] } }>(
        `/api/projects/${projectId}/specs/${created!.specId}/coverage`,
      )
      expect(coverage.coverage.items.find((item) => item.id === 'AC1')?.linked).toBe(true)
      await page.screenshot({ path: path.join(OUT_DIR, 'sems-specs.png'), fullPage: true })
    })
  })
})
