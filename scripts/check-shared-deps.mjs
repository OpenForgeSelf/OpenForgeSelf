#!/usr/bin/env node
/**
 * 插件前端依赖单一来源门禁（check:shared-deps）。
 *
 * 背景（2026-12-02 依赖布局根治）：插件构建把 vue / element-plus 等全部 external，
 * 运行期由宿主 import map 提供同一份实例；构建与测试也统一由宿主工具链驱动
 * （build-plugin-web.ps1 用宿主 vite；宿主 vitest include 覆盖 Plugins 下各插件的 web src）。
 * 因此任何插件 package.json 都不得再声明框架 / 工具链依赖 —— 否则会重演
 * 「同一仓库多份 Vue / Element Plus、版本漂移、测试期双实例渲染崩」的问题。
 *
 * 规则：Plugins 下每个插件 web/package.json 的 dependencies / devDependencies / peerDependencies
 * 出现下方违禁名单内的包名即失败（exit 1）。插件确需新构建插件（如 tailwind 插件）时，
 * 加到宿主 ForgeSelf.Web 的 devDependencies，并在此处同步维护名单。
 */
import { readFileSync, readdirSync, existsSync } from 'node:fs'
import { join, dirname } from 'node:path'
import { fileURLToPath } from 'node:url'

const repoRoot = dirname(dirname(fileURLToPath(import.meta.url)))
const pluginsDir = join(repoRoot, 'Plugins')

const BANNED_EXACT = new Set([
  'vue', 'vue-router', 'pinia',
  'element-plus',
  'vite', 'vitest', 'vue-tsc', 'typescript',
  'tailwindcss',
  'jsdom',
  '@vue/test-utils',
])
const BANNED_PREFIXES = [
  '@element-plus/',
  '@vue/',
  '@vitejs/',
  '@vitest/',
  '@tailwindcss/',
  '@types/node',
]

const isBanned = (name) =>
  BANNED_EXACT.has(name) || BANNED_PREFIXES.some((p) => name === p || name.startsWith(p))

const violations = []
for (const dir of readdirSync(pluginsDir).sort()) {
  const pkgPath = join(pluginsDir, dir, 'web', 'package.json')
  if (!existsSync(pkgPath)) continue
  const pkg = JSON.parse(readFileSync(pkgPath, 'utf8'))
  for (const section of ['dependencies', 'devDependencies', 'peerDependencies']) {
    for (const name of Object.keys(pkg[section] ?? {})) {
      if (isBanned(name)) {
        violations.push(`Plugins/${dir}/web/package.json [${section}] ${name}`)
      }
    }
  }
}

if (violations.length > 0) {
  console.error('[check:shared-deps] FAIL — 插件不得声明框架/工具链依赖（唯一来源是宿主 ForgeSelf.Web）：')
  for (const v of violations) console.error('  ' + v)
  console.error('  构建走 scripts/build-plugin-web.ps1，测试走宿主 vitest（include 已覆盖 Plugins），类型检查走宿主 vue-tsc。')
  process.exit(1)
}

console.log('[check:shared-deps] PASS — 插件无框架/工具链依赖声明，全仓单一 Vue/EP 实例')
