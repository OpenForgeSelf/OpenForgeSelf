/**
 * sems 插件 e2e 的共享夹具（S5 · sems e2e 修复）。
 * ------------------------------------------------------------------
 * 放在 helpers/ 是因为 sems.spec.ts 与 git-branches.spec.ts 两份用例共用：
 *   - 插件路由 / 版本（真源 = Plugins/Sems/plugin.json，不硬编码）
 *   - 直连后端的 api() 助手（带宿主真实令牌）
 *   - 临时项目目录 / 临时 git 仓库（**只创建不删除**，plugin-development 铁律 10）
 *   - 工作台导航助手（登记项目 → 进项目 → 切侧栏页签）
 *   - 取证收集器（控制台 / 网络 / 截图落盘）
 *
 * 注意：产品界面是「项目工作台」（SemsView.vue → WorkbenchView.vue），
 * 经典界面（LegacySemsView.vue，根类 .sems）**不在产品路径上**，
 * 用例不得再断言 .sems / .pcard / .sems__* 等经典选择器。
 */
import { expect, type Page, type Response } from '@playwright/test'
import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { getRealApiKey, injectRealApiKey } from './real-auth'
import { backendUrl } from './e2e-env'

/** 仓库根（helpers/ → e2e/ → ForgeSelf.Web/ → 仓库根）。 */
export const REPO_ROOT = path.resolve(fileURLToPath(new URL('../../../', import.meta.url)))

/** 插件清单：route 来自 plugin.json.frontend.route，version 用于徽标断言。 */
const PLUGIN_MANIFEST = JSON.parse(
  readFileSync(fileURLToPath(new URL('../../../Plugins/Sems/plugin.json', import.meta.url)), 'utf-8'),
) as { Id: string; Version: string; frontend: { route: string } }

export const PLUGIN_ROUTE = PLUGIN_MANIFEST.frontend.route
export const PLUGIN_VERSION = PLUGIN_MANIFEST.Version

/** 后端地址真源 = e2e-env（env → current.json → 默认回落），spec 禁止硬编码端口。 */
export const BACKEND_URL = backendUrl()
export const AUTH_HEADERS = { Authorization: `Bearer ${getRealApiKey()}` }

/** 远程入口 JS（清单 entry=web/dist/index.js）。 */
export const ENTRY_RE = /\/plugins\/sems\/web\/dist\/index\.js(\?|\s|$)/

export interface ProjectRow {
  id: number
  root: string
  name: string
  source: string
  path?: string
  isGitRepo?: boolean
  commands?: unknown[]
}

export interface ProjectsBody {
  success: boolean
  total: number
  projects: ProjectRow[]
}

/** 直连后端 API（用于与界面结果对账、以及收尾清理档案行）。 */
export async function api<T>(p: string, method = 'GET', body?: unknown): Promise<T> {
  const res = await fetch(`${BACKEND_URL}${p}`, {
    method,
    headers: body ? { 'Content-Type': 'application/json', ...AUTH_HEADERS } : AUTH_HEADERS,
    body: body ? JSON.stringify(body) : undefined,
  })
  expect(res.ok, `${method} ${p} 应 2xx，实际 ${res.status}`).toBeTruthy()
  return (await res.json()) as T
}

/** 建一个真实存在的项目目录（带一个占位文件），返回绝对路径；绝不删除。 */
export function makeProjectDir(label: string): string {
  const dir = path.join(REPO_ROOT, '.temp', 'e2e', 'sems-projects', `${Date.now()}-${label}`)
  mkdirSync(dir, { recursive: true })
  writeFileSync(path.join(dir, 'README.md'), `sems e2e project ${label}\n`, 'utf8')
  expect(existsSync(dir), `临时项目目录应已创建：${dir}`).toBe(true)
  return dir
}

/**
 * 建一个真实存在的 **git 仓库**（初始分支 main + 一次提交，工作区干净），返回绝对路径；绝不删除。
 * Git 分支主链路用例需要真仓库（后端 git 服务直接在该目录跑 git CLI）；
 * 工作区必须干净，否则 `git switch` 可能因未提交改动被拒。
 */
export function makeGitRepoDir(label: string): string {
  const dir = makeProjectDir(label)
  const git = (...args: string[]) =>
    execFileSync('git', args, { cwd: dir, encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'] })
  git('init', '-b', 'main')
  git('add', '-A')
  git(
    '-c',
    'user.name=sems e2e',
    '-c',
    'user.email=sems-e2e@example.com',
    '-c',
    'commit.gpgsign=false',
    'commit',
    '-m',
    'e2e 初始提交',
  )
  expect(existsSync(path.join(dir, '.git')), `临时 git 仓库应已创建：${dir}`).toBe(true)
  return dir
}

/** 打开 sems 插件界面并等待工作台外壳渲染（注入真实令牌 → goto → 等 .sems-root）。 */
export async function openSems(page: Page): Promise<void> {
  await injectRealApiKey(page)
  await page.goto(PLUGIN_ROUTE)
  await expect(page.locator('.sems-root')).toBeVisible({ timeout: 30_000 })
}

/** 项目列表里点开指定项目（列表模式 .project-name / 卡片模式 .project-card-title 都覆盖）。 */
export async function openProject(page: Page, name: string): Promise<void> {
  const cell = page.locator('.project-name, .project-card-title', { hasText: name }).first()
  await expect(cell, `项目列表里应能看到项目「${name}」`).toBeVisible({ timeout: 20_000 })
  await cell.click()
  await expect(page.locator('.project-shell'), '应进入项目外壳（侧栏 + 主区）').toBeVisible({ timeout: 20_000 })
}

/** 点项目外壳侧栏导航（概览 / 运行 / 规格 / Git / 插件 / 设置）。 */
export async function gotoSection(page: Page, label: string): Promise<void> {
  await page.locator(`.nav-item[aria-label="${label}"]`).click()
}

/**
 * 目录选择器里输入绝对路径并进入该目录。
 * picker 首屏正在列举驱动器时内部 loading=true 会**吞掉一次回车**（go() 提前 return），
 * 故这里允许重试回车；这是 e2e 实抓的坑（首屏未读完就回车 → 目录没进去）。
 */
export async function enterDirectoryInPicker(page: Page, dir: string): Promise<void> {
  const picker = page.locator('.dpick__box')
  const input = picker.locator('.dpick__bar input')
  const current = picker.locator('.dpick__current')
  await input.fill(dir)
  for (let attempt = 0; attempt < 3; attempt++) {
    await input.press('Enter')
    try {
      await expect(current).toContainText(dir, { timeout: 5000 })
      return
    } catch {
      /* 首屏 loading 未结束 → 再回车一次 */
    }
  }
  await expect(current, `目录选择器未接受路径：${dir}`).toContainText(dir, { timeout: 10000 })
}

/**
 * ElMessageBox 点按钮（按文案）。
 * 二次确认统一走 `Plugins/Sems/web/src/confirm.ts`（禁 window.confirm）。
 */
export async function clickMessageBoxButton(page: Page, label: string): Promise<void> {
  const box = page.locator('.el-message-box')
  await expect(box).toBeVisible({ timeout: 10_000 })
  await box.locator('.el-message-box__btns button', { hasText: label }).click()
}

/* ------------------------------------------------------------------ *
 * 取证收集器（控制台 / 网络 / 截图落盘）
 * ------------------------------------------------------------------ */

export interface Evidence {
  network: string[]
  consoleAll: string[]
  consoleErrors: string[]
}

/** 挂控制台 + 网络收集器；非 2xx 的 /api 响应进 consoleErrors（失败排查用）。 */
export function attachCollectors(page: Page): Evidence {
  const evidence: Evidence = { network: [], consoleAll: [], consoleErrors: [] }
  page.on('console', (msg) => {
    const line = `[${msg.type()}] ${msg.text()}`
    evidence.consoleAll.push(line)
    if (msg.type() === 'error') evidence.consoleErrors.push(msg.text())
  })
  page.on('pageerror', (err) => {
    const line = `[pageerror] ${err.message}`
    evidence.consoleErrors.push(line)
    evidence.consoleAll.push(line)
  })
  page.on('response', (resp: Response) => {
    const url = resp.url()
    if (ENTRY_RE.test(url)) {
      evidence.network.push(
        `${resp.status()} ${resp.request().method()} ${url} ct=${resp.headers()['content-type'] ?? '-'}`,
      )
    }
    if (/\/api\//.test(url) && resp.status() >= 300) {
      evidence.consoleAll.push(`[http] ${resp.status()} ${resp.request().method()} ${url}`)
      evidence.consoleErrors.push(`[http] ${resp.status()} ${resp.request().method()} ${url}`)
    }
  })
  return evidence
}

/** 取证落盘（截图 / 网络 / 控制台日志）。 */
export function dumpEvidence(outDir: string, name: string, evidence: Evidence, extra: string[]): void {
  mkdirSync(outDir, { recursive: true })
  const file = path.join(outDir, `${name}.log`)
  const body = [
    `=== route: ${PLUGIN_ROUTE} ===`,
    '',
    '--- 关键网络请求 ---',
    ...(evidence.network.length ? evidence.network : ['(无)']),
    '',
    '--- 控制台 error / 未捕获异常 ---',
    ...(evidence.consoleErrors.length ? evidence.consoleErrors : ['(无)']),
    '',
    '--- 附加信息 ---',
    ...extra,
    '',
    '--- 控制台全量输出 ---',
    ...(evidence.consoleAll.length ? evidence.consoleAll : ['(无)']),
  ].join('\n')
  writeFileSync(file, body, 'utf8')
  console.log(`\n[evidence] ${file}\n${body}\n`)
}
