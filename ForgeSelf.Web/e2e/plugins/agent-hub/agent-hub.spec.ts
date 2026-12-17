import { expect, type Page, type Response } from '@playwright/test'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { test } from '../../fixtures/e2e'

const MANIFEST = JSON.parse(
  readFileSync(
    fileURLToPath(new URL('../../../../Plugins/AgentHub/plugin.json', import.meta.url)),
    'utf8',
  ),
) as { frontend: { route: string } }
const OUT_DIR = path.resolve(fileURLToPath(new URL('../../../screenshots/e2e/agent-hub', import.meta.url)))
const ENTRY_RE = /\/plugins\/agent-hub\/web\/dist\/index\.js(?:\?|\s|$)/

interface Envelope<T> {
  success?: boolean
  message?: string
  data?: T
}

interface RuntimeDto {
  runtimeId?: string
  name?: string
  available?: boolean
  installationVia?: string
  installationKind?: string
}

interface ModelsDto {
  payloadJson?: string
}

interface ModelPayload {
  result?: {
    kind?: string
    models?: Array<{ id?: string; label?: string; disabled?: unknown }>
  }
}

interface TaskDto {
  id?: number
  status?: string
  sessionKey?: string
  sessionRef?: string
  resultText?: string
  errorCode?: string
  exitCode?: number
}

interface SessionDto {
  runtimeId?: string
  model?: string
}

async function api<T>(page: Page, url: string, init?: { method?: string; body?: unknown }): Promise<{
  status: number
  body: Envelope<T>
}> {
  return page.evaluate(async ({ url, init }) => {
    const token = localStorage.getItem('forge_api_token')
    const response = await fetch(url, {
      method: init?.method ?? 'GET',
      cache: 'no-store',
      headers: {
        Accept: 'application/json',
        ...(init?.body !== undefined ? { 'Content-Type': 'application/json' } : {}),
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
      },
      ...(init?.body !== undefined ? { body: JSON.stringify(init.body) } : {}),
    })
    const text = await response.text()
    let body: Envelope<T>
    try {
      body = JSON.parse(text) as Envelope<T>
    } catch {
      throw new Error(`${init?.method ?? 'GET'} ${url} 返回 HTTP ${response.status}：${text.slice(0, 500)}`)
    }
    if (!response.ok || body.success === false) {
      throw new Error(`${init?.method ?? 'GET'} ${url} 返回 HTTP ${response.status}：${body.message ?? text.slice(0, 500)}`)
    }
    return { status: response.status, body }
  }, { url, init }) as Promise<{ status: number; body: Envelope<T> }>
}

test.describe('AgentHub 主链路冒烟', () => {
  test.describe.configure({ timeout: 180_000 })

  test('已安装 Agent 选模型并委派，任务与会话读回模型和可读结果', async ({ page }) => {
    const marker = `agent-hub-e2e-${Date.now().toString(36)}`
    const consoleErrors: string[] = []
    const entryResponses: string[] = []
    const surfaceResponses: string[] = []
    const failedRequests: string[] = []
    const requestedApis: string[] = []
    page.on('pageerror', (error) => consoleErrors.push(error.message))
    page.on('request', (request) => {
      if (/\/api\/(?:plugin|agent-hub\/)/.test(request.url())) {
        requestedApis.push(`${request.method()} ${request.url()}`)
      }
    })
    page.on('console', (message) => {
      if (message.type() === 'error') consoleErrors.push(message.text())
    })
    page.on('requestfailed', (request) => {
      failedRequests.push(`${request.method()} ${request.url()} ${request.failure()?.errorText ?? 'failed'}`)
    })
    page.on('response', (response: Response) => {
      if (ENTRY_RE.test(response.url())) {
        entryResponses.push(`${response.status()} ${response.headers()['content-type'] ?? '-'}`)
      }
      if (/\/api\/plugin(?:\?|$)/.test(response.url())) {
        surfaceResponses.push(`${response.request().method()} ${response.status()} ${response.url()} plugin-list`)
      }
      if (/\/api\/agent-hub\/(runtimes|sessions)(?:\?|$)/.test(response.url())) {
        void response.text().then((text) => {
          let summary: string
          try {
            const body = JSON.parse(text) as { success?: boolean; message?: string; data?: unknown[] }
            summary = `success=${body.success} message=${body.message ?? '-'} dataCount=${Array.isArray(body.data) ? body.data.length : 'non-array'}`
          } catch {
            summary = `nonJson=${text.slice(0, 160)}`
          }
          surfaceResponses.push(`${response.request().method()} ${response.status()} ${response.url()} ${summary}`)
        }).catch(() => {
          surfaceResponses.push(`${response.request().method()} ${response.status()} ${response.url()} bodyReadFailed`)
        })
      }
    })

    const runtimeListResponse = page.waitForResponse((response) =>
      response.url().includes('/api/agent-hub/runtimes')
      && response.request().method() === 'GET')
    await page.goto(MANIFEST.frontend.route)
    await expect(page.getByText('正在读取本机 Agent…')).toBeVisible({ timeout: 30_000 })
    await expect(page.getByRole('heading', { name: '本机 Agent', exact: true })).toBeVisible({ timeout: 30_000 })
    await expect(page.locator('el-button'), 'Element Plus 按钮不得降级为未知自定义元素').toHaveCount(0)
    try {
      await expect(page.locator('[data-runtime-id]').first()).toBeVisible({ timeout: 90_000 })
    } catch (error) {
      throw new Error(
        `运行时卡片未出现；接口响应：${surfaceResponses.join(' | ') || '无'}；已发请求：${requestedApis.join(' | ') || '无'}；失败请求：${failedRequests.join(' | ') || '无'}；控制台：${consoleErrors.join(' | ') || '无'}`,
        { cause: error },
      )
    }
    expect(entryResponses.some((line) => line.startsWith('200 ') && line.includes('javascript'))).toBe(true)

    const runtimesBody = await (await runtimeListResponse).json() as Envelope<RuntimeDto[]>
    const runtimes = runtimesBody.data ?? []
    const installed = runtimes.filter((runtime) => runtime.available === true
      && runtime.installationVia?.toLowerCase() === 'executable')
      .sort((a, b) => Number(b.runtimeId === 'codebuddy') - Number(a.runtimeId === 'codebuddy'))
    expect(installed.length, '隔离宿主应至少探测到一个已安装 Agent').toBeGreaterThan(0)

    let selected: { runtime: RuntimeDto; model: string; label: string } | undefined
    for (const runtime of installed) {
      if (!runtime.runtimeId) continue
      try {
        const models = (await api<ModelsDto>(
          page,
          `/api/agent-hub/runtimes/${encodeURIComponent(runtime.runtimeId)}/models`,
        )).body.data
        const payload = JSON.parse(models?.payloadJson ?? '{}') as ModelPayload
        const entry = payload.result?.models?.find((item) => item.id && !item.disabled)
        if (payload.result?.kind === 'ok' && entry?.id) {
          selected = { runtime, model: entry.id, label: entry.label || entry.id }
          break
        }
      } catch {
        // 不支持列模型的已安装运行时不是本条冒烟的候选。
      }
    }
    expect(selected, '至少一个已安装 Agent 应提供可选模型').toBeTruthy()
    const { runtime, model, label } = selected!
    const runtimeId = runtime.runtimeId!
    const runtimeCard = page.locator(`[data-runtime-id="${runtimeId}"]`)

    await runtimeCard.getByRole('button', { name: '模型', exact: true }).click()
    const modelDialog = page.getByRole('dialog', { name: /模型「.+」/ })
    await expect(modelDialog.getByText('正在读取模型，请稍候…')).toBeVisible()
    const modelButton = modelDialog.locator(`[data-model-id="${model}"]`)
    await expect(modelButton).toBeVisible({ timeout: 60_000 })
    await expect(modelButton).toHaveCount(1)
    const selectedLabel = (await modelButton.locator('span').first().innerText()).trim() || label
    await modelButton.click()
    await expect(modelButton).toHaveClass(/ok-model-row--on/)
    await expect(runtimeCard.getByText(`已选 ${selectedLabel}`, { exact: true })).toBeVisible()
    await modelDialog.getByRole('button', { name: '完成', exact: true }).click()

    await page.getByRole('button', { name: '发起委派', exact: true }).first().click()
    const target = page.getByLabel('目标 Agent', { exact: true })
    await expect(target.locator(`option[value="${runtimeId}"]`)).toHaveCount(1)
    await target.selectOption(runtimeId)
    const prompt = `只回复 ${marker}，不要调用工具，不要修改文件。`
    await page.getByLabel('提示词', { exact: true }).fill(prompt)

    const postTask = page.waitForResponse((response) => response.url().includes('/api/agent-hub/tasks')
      && response.request().method() === 'POST', { timeout: 30_000 })
    await page.getByRole('button', { name: '发起委派', exact: true }).last().click()
    const postResponse = await postTask
    expect(postResponse.status()).toBe(200)
    const created = await postResponse.json() as Envelope<TaskDto>
    const task = created.data
    expect(task?.id, 'POST /tasks 应返回任务 id').toBeGreaterThan(0)
    const requestBody = postResponse.request().postDataJSON() as { model?: string }
    expect(requestBody.model, '卡片所选模型必须进入委派请求').toBe(model)

    await expect(page.locator(`[data-task-id="${task!.id}"]`)).toBeVisible({ timeout: 30_000 })
    await expect.poll(async () => {
      const fresh = (await api<TaskDto>(page, `/api/agent-hub/tasks/${task!.id}`)).body.data
      return fresh?.status
    }, { timeout: 120_000, message: '任务应到达终态' }).toMatch(/^(Succeeded|Failed|Cancelled|Timeout|Interrupted)$/)

    const finished = (await api<TaskDto>(page, `/api/agent-hub/tasks/${task!.id}`)).body.data!
    const safeTaskDiagnostic = JSON.stringify({
      id: finished.id,
      status: finished.status,
      resultText: finished.resultText,
      errorCode: finished.errorCode,
      exitCode: finished.exitCode,
      sessionKey: finished.sessionKey,
      sessionRef: finished.sessionRef,
    })
    expect(finished.status, `核心委派必须成功：${safeTaskDiagnostic}`).toBe('Succeeded')
    expect(finished.exitCode, `成功任务退出码必须为 0：${safeTaskDiagnostic}`).toBe(0)
    const sessionKey = finished.sessionKey ?? finished.sessionRef
    expect(sessionKey, `任务应返回可读结果所属会话；终态=${safeTaskDiagnostic}`).toBeTruthy()

    const session = (await api<SessionDto>(
      page,
      `/api/agent-hub/sessions/${encodeURIComponent(sessionKey!)}`,
    )).body.data!
    expect(session.runtimeId).toBe(runtimeId)
    expect(session.model, '会话必须持久化本次选择的模型').toBe(model)

    await page.getByRole('button', { name: '任务台', exact: true }).click()
    const taskRow = page.locator(`[data-task-id="${task!.id}"]`)
    await taskRow.scrollIntoViewIfNeeded()
    await expect(taskRow).toContainText(prompt.slice(0, 20))
    await expect(taskRow).toContainText(marker, { timeout: 30_000 })
    await expect(page.getByText('Agent 回复', { exact: true })).toBeVisible()
    await expect(page.getByText('查看结果原文', { exact: true })).toBeVisible()

    await page.getByRole('button', { name: '会话', exact: true }).click()
    const sessionRow = page.locator(`[data-session-key="${sessionKey}"]`)
    await sessionRow.scrollIntoViewIfNeeded()
    await sessionRow.click()
    await expect(page.getByText(`已打开运行时 ${runtimeId}，模型 ${model}`, { exact: true })).toBeVisible()
    await expect(page.getByText('查看记录原文', { exact: true }).first()).toBeAttached()

    mkdirSync(OUT_DIR, { recursive: true })
    await page.screenshot({ path: path.join(OUT_DIR, 'agent-hub-smoke.png'), fullPage: true })
    const evidence = [
      `runtime=${runtimeId}`,
      `model=${model}`,
      `taskId=${task!.id}`,
      `status=${finished.status}`,
      `sessionKey=${sessionKey}`,
      `sessionModel=${session.model}`,
      `consoleErrors=${consoleErrors.length}`,
    ].join('\n')
    writeFileSync(path.join(OUT_DIR, 'agent-hub-smoke.log'), `${evidence}\n`, 'utf8')
    expect(consoleErrors, `页面不应有未捕获错误：${consoleErrors.join(' | ')}`).toEqual([])
  })

  test('深链 ?id= 直达任务并支持会话输入追加（049）', async ({ page }) => {
    const marker = `deeplink-e2e-${Date.now().toString(36)}`
    const consoleErrors: string[] = []
    page.on('pageerror', (error) => consoleErrors.push(error.message))
    page.on('console', (message) => {
      if (message.type() !== 'error') return
      // 资源加载类错误（Failed to load resource）补记来源 URL，便于定位 4xx 来自哪个接口
      const loc = message.location()
      const url = loc?.url && loc.url !== 'about:blank' ? ` @ ${loc.url}` : ''
      // 探测候选 runtime 的 /models 是用例的主动探测：不支持列模型的 runtime 返回 400，
      // 用例 try/catch 容忍并换下一个候选（本用例探测链路的预期噪音，非页面缺陷）。
      if (/\/api\/agent-hub\/runtimes\/[^/]+\/models/.test(loc?.url ?? '')) return
      consoleErrors.push(`${message.text()}${url}`)
    })

    // 探测已安装 runtime 并取一个可用模型（与既有冒烟同口径）
    const runtimeListResponse = page.waitForResponse((response) =>
      response.url().includes('/api/agent-hub/runtimes')
      && response.request().method() === 'GET')
    await page.goto(MANIFEST.frontend.route)
    await expect(page.getByRole('heading', { name: '本机 Agent', exact: true })).toBeVisible({ timeout: 30_000 })
    await expect(page.locator('[data-runtime-id]').first()).toBeVisible({ timeout: 90_000 })
    const runtimesBody = await (await runtimeListResponse).json() as Envelope<RuntimeDto[]>
    const installed = (runtimesBody.data ?? []).filter((runtime) => runtime.available === true
      && runtime.installationVia?.toLowerCase() === 'executable')
      .sort((a, b) => Number(b.runtimeId === 'codebuddy') - Number(a.runtimeId === 'codebuddy'))
    expect(installed.length, '隔离宿主应至少探测到一个已安装 Agent').toBeGreaterThan(0)

    let chosenRuntimeId = ''
    let model = ''
    for (const runtime of installed) {
      if (!runtime.runtimeId) continue
      try {
        const models = (await api<ModelsDto>(
          page,
          `/api/agent-hub/runtimes/${encodeURIComponent(runtime.runtimeId)}/models`,
        )).body.data
        const payload = JSON.parse(models?.payloadJson ?? '{}') as ModelPayload
        const entry = payload.result?.models?.find((item) => item.id && !item.disabled)
        if (payload.result?.kind === 'ok' && entry?.id) {
          chosenRuntimeId = runtime.runtimeId
          model = entry.id
          break
        }
      } catch {
        // 不支持列模型的已安装运行时不是本用例的候选。
      }
    }
    expect(chosenRuntimeId, '至少一个已安装 Agent 应提供可选模型').toBeTruthy()

    // 登记 Oar 交互口 agent 指向真实 runtime（等价于 UI 对 OAR 运行时的登记路径）
    const vendor = `e2e-deeplink-${Date.now().toString(36)}`
    const agentBody = (await api<{ id?: number }>(page, '/api/agent-hub/agents', {
      method: 'POST',
      body: {
        name: vendor,
        vendor,
        enabled: true,
        accessPoints: [{ transport: 'Oar', runtimeId: chosenRuntimeId, isDefault: true }],
      },
    })).body.data
    const agentId = agentBody?.id
    expect(agentId, '登记 Oar agent 应返回 id').toBeGreaterThan(0)

    try {
      // API 直发委派（UI 委派链路已由上一条冒烟覆盖，这里只造一个成功任务供深链消费）
      const prompt = `只回复 ${marker}，不要调用工具，不要修改文件。`
      const created = (await api<TaskDto>(page, '/api/agent-hub/tasks', {
        method: 'POST',
        body: { prompt, agentId, model },
      })).body.data
      expect(created?.id, 'POST /tasks 应返回任务 id').toBeGreaterThan(0)

      await expect.poll(async () => {
        const fresh = (await api<TaskDto>(page, `/api/agent-hub/tasks/${created!.id}`)).body.data
        return fresh?.status
      }, { timeout: 180_000, message: '深链用例任务应到达终态' }).toMatch(/^(Succeeded|Failed|Cancelled|Timeout|Interrupted)$/)

      const finished = (await api<TaskDto>(page, `/api/agent-hub/tasks/${created!.id}`)).body.data!
      expect(finished.status, `深链用例委派必须成功：${JSON.stringify(finished)}`).toBe('Succeeded')
      const sessionKey = finished.sessionKey ?? finished.sessionRef
      expect(sessionKey, '任务应有会话标识（任务会话输入框依赖）').toBeTruthy()

      // 深链直达：?id= 应自动选中该任务
      await page.goto(`${MANIFEST.frontend.route}?id=${created!.id}`)
      const taskRow = page.locator(`[data-task-id="${created!.id}"]`)
      await expect(taskRow).toBeVisible({ timeout: 30_000 })
      await expect(taskRow, '深链应自动选中该任务').toHaveClass(/ok-task--on/)

      // 任务会话输入框：sessions 列表载入后出现。
      // 选择器说明：ElInput（inheritAttrs:false）把 data-test 透传到内部原生 input 上，
      // 所以目标就是 input[data-test="task-input"] 本身（再取 .input 会扑空）。
      const input = page.locator('input[data-test="task-input"]')
      await expect(input).toBeVisible({ timeout: 30_000 })

      // 双路断言（两路都证明任务会话输入通道接通）：
      //  - Closed 路径（Succeeded 一次性委派的必然形态）：OAR 任务成功后会话转 Closed →
      //    输入框按设计禁用，面板透出「发送已停用：会话已关闭，不能发送」。
      //  - Open 路径（边缘时序防御）：会话仍开着 → 可填可发，消息条透出发送结果。
      let steerEvidence = ''
      if (await input.isDisabled()) {
        await expect(
          page.locator('.ok-hint', { hasText: '发送已停用' }).first(),
          'Closed 会话应透出发送停用原因',
        ).toBeVisible({ timeout: 10_000 })
        steerEvidence = 'closed-disabled-hint-visible'
      } else {
        const ack = `${marker}-ack`
        await input.fill(`追加指令：请只回复 ${ack}`)
        await page.locator('[data-test="task-input-send"]').click()

        // 消息条反馈：已发送 / 被拒 / 失败 均证明 UI 通道接通（语义由后端状态机把关）
        await expect(page.locator('.ok-alert')).toBeVisible({ timeout: 120_000 })
        steerEvidence = (await page.locator('.ok-alert').innerText()).trim()
        expect(steerEvidence, '消息条应透出发送结果').toMatch(/已发送|被拒|失败/)
      }

      mkdirSync(OUT_DIR, { recursive: true })
      await page.screenshot({ path: path.join(OUT_DIR, 'agent-hub-deep-link-input.png'), fullPage: true })
      const evidence = [
        `taskId=${created!.id}`,
        `runtime=${chosenRuntimeId}`,
        `model=${model}`,
        `status=${finished.status}`,
        `sessionKey=${sessionKey}`,
        `inputPath=${steerEvidence}`,
        `consoleErrors=${consoleErrors.length}`,
      ].join('\n')
      writeFileSync(path.join(OUT_DIR, 'agent-hub-deep-link-input.log'), `${evidence}\n`, 'utf8')
      expect(consoleErrors, `页面不应有未捕获错误：${consoleErrors.join(' | ')}`).toEqual([])
    } finally {
      // 清理登记的 agent，避免污染其他用例的自动选路
      if (agentId) {
        await api(page, `/api/agent-hub/agents/${agentId}`, { method: 'DELETE' }).catch(() => undefined)
      }
    }
  })
})
