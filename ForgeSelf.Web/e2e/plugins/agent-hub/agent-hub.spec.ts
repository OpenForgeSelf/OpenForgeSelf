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
    const modelDialog = page.getByRole('dialog', { name: '选择模型' })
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
})
