#!/usr/bin/env node
/**
 * 插件产物 EP token 污染守卫（S3-C · 类级防复发）。
 *
 * 缺陷类：插件前端产物自带 Element Plus 默认 `:root` token 块 → 与宿主主题 CSS 的
 * `--el-*` 覆盖**同特异性**（`:root` = 0,1,0）→ 谁在文档里靠后谁赢 → 宿主主题 token
 * 被整体顶回 EP 默认（浅色下宿主暖白顶栏 + 插件冷灰蓝区，同一页两套主题）。
 *
 * 机制（已实测，非推断）：
 *   1. `element-plus/es/components/*\/style/css.mjs` 每个都先 `import "../../base/style/css.mjs"`
 *      → `element-plus/theme-chalk/base.css`（内含 1 个 EP 默认 `:root` token 块，118 个 `--el-*`）
 *      ⇒ 任何引入哪怕一个 EP 组件样式的插件，产物必带 EP `:root`。
 *   2. 宿主 `src/utils/pluginViewLoader.ts` 用 `document.head.appendChild(link)` 把插件 CSS
 *      **追加在主题 CSS 之后** → 同特异性后者胜 → 浅色 token 被顶回 EP 默认。
 *   3. 上游守卫 PC-045 强制插件显式 `import { ElXxx } from 'element-plus'` 并在 `src/index.ts`
 *      按需引入组件 style/css → 在制度上固化了这个污染。
 *
 * 本脚本是**产物层**守卫：扫描所有插件的构建产物 CSS，凡出现「裸 `:root` 规则且块内定义了
 * `--el-*` 变量」即报红。它不关心污染是怎么进来的（加载层修法属另一张卡），只保证
 * 「下一个插件把 EP `:root` 打进产物」这件事不会再无声溜过。
 *
 * 判据（关键，踩过坑）：
 *   - **取完整的 `:root{...}` 块**再判定。EP 默认块实长 4816 字符（EP base.css 里 7856 B
 *     文件中的那一整块），任何 `[^}]{0,1200}` 之类的**截断匹配都会漏判**。
 *   - 「是不是 token 块」的依据是**块内是否定义 `--el-*` 变量**，不是块长。
 *     ⇒ 插件自己写的普通 `:root`（例如 design-system 的 `--ds-*` 设计 token 块）不误伤。
 *
 * 已知边界（保守取舍，遇到时人工复核）：
 *   - 选择器列表按 `,` 朴素切分 ⇒ `:is(:root)` / `:not(:root)` 这类函数式写法**不被**识别
 *     （EP 与现有插件产物均未使用；真出现时按「高特异性 :root」人工补判）。
 *   - 只识别**顶层**与 `@media/@supports/@layer/@container/@scope` 内的 `:root`；
 *     `@keyframes` 等声明型 at-rule 不递归。
 *   - 「顶回宿主 token 数」是与宿主主题文件 `ForgeSelf.Web/src/styles/themes/workshop-forge.css`
 *     的**名字交集**，只作量化参考，不参与判定（宿主主题文件缺失时该列显示 0）。
 *
 * 用法：
 *   node scripts/check-plugin-style-tokens.mjs                # 扫描全部插件产物，有污染即 exit 1
 *   node scripts/check-plugin-style-tokens.mjs --plugin Sems  # 只查某个插件
 *   node scripts/check-plugin-style-tokens.mjs --plugins-root <dir>  # 换一个插件根扫描（自测用）
 *   node scripts/check-plugin-style-tokens.mjs --json         # 机器可读输出
 *
 * 产物目录约定：<repo>/Plugins/<X>/web/dist/**\/*.css（动态枚举，不写死插件列表）。
 */

import { readFileSync, readdirSync, existsSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

const repoRoot = dirname(dirname(fileURLToPath(import.meta.url)))
const hostThemeCss = join(repoRoot, 'ForgeSelf.Web', 'src', 'styles', 'themes', 'workshop-forge.css')

/** 含嵌套规则的 at-rule：其 body 里还有规则，需要递归下去。 */
const NESTED_RULE_AT_RULES = new Set([
  'media', 'supports', 'layer', 'container', 'scope', 'document', 'when', 'else',
])

// ── CLI ────────────────────────────────────────────────────────────────────────
const argv = process.argv.slice(2)
const onlyPlugin = argv.includes('--plugin') ? argv[argv.indexOf('--plugin') + 1] : null
const asJson = argv.includes('--json')
const pluginsRootArg = argv.includes('--plugins-root') ? argv[argv.indexOf('--plugins-root') + 1] : null
const pluginsDir = pluginsRootArg
  ? resolve(repoRoot, pluginsRootArg)
  : join(repoRoot, 'Plugins')

// ── CSS 扫描工具 ───────────────────────────────────────────────────────────────

/**
 * 从 `start`（指向 `{`）起做括号配对扫描，返回配对 `}` 的下标。
 * 正确跳过字符串与注释，避免 `content:"{"` 之类把块提前截断。
 */
function matchBrace(css, start) {
  let depth = 0
  let i = start
  while (i < css.length) {
    const ch = css[i]
    if (ch === '/' && css[i + 1] === '*') {
      const end = css.indexOf('*/', i + 2)
      i = end === -1 ? css.length : end + 2
      continue
    }
    if (ch === '"' || ch === "'") {
      const quote = ch
      i++
      while (i < css.length) {
        if (css[i] === '\\') { i += 2; continue }
        if (css[i] === quote) { i++; break }
        i++
      }
      continue
    }
    if (ch === '{') depth++
    else if (ch === '}') {
      depth--
      if (depth === 0) return i
    }
    i++
  }
  return -1
}

/** 去掉注释（保留字符位置无关紧要，只需不影响后续正则判定）。 */
function stripComments(css) {
  return css.replace(/\/\*[\s\S]*?\*\//g, ' ')
}

/**
 * 把注释**等长**替换成空格。
 * 必须等长：块长度是报告项（用于定位 EP 默认块 4816 字符），偏移量不能漂。
 * 必须替换：文件开头的注释会被切进选择器 prelude（`/* c *\/ :root` → prelude 不是 `:root`），
 * 导致「明明是裸 :root 却漏判」。字符串字面量里的 `/*` 不算注释。
 */
function maskComments(css) {
  const chars = css.split('')
  let i = 0
  while (i < css.length) {
    const ch = css[i]
    if (ch === '/' && css[i + 1] === '*') {
      let j = i + 2
      while (j < css.length && !(css[j] === '*' && css[j + 1] === '/')) j++
      const end = Math.min(j + 2, css.length)
      for (let k = i; k < end; k++) chars[k] = ' '
      i = end
      continue
    }
    if (ch === '"' || ch === "'") {
      const quote = ch
      i++
      while (i < css.length) {
        if (css[i] === '\\') { i += 2; continue }
        if (css[i] === quote) { i++; break }
        i++
      }
      continue
    }
    i++
  }
  return chars.join('')
}

/**
 * 把一段 CSS 切成顶层规则：{ prelude, body }。
 * prelude 以 `@` 开头 = at-rule；否则 = 样式规则（选择器列表）。
 */
function topLevelRules(css) {
  const rules = []
  let i = 0
  let preludeStart = 0
  while (i < css.length) {
    const ch = css[i]
    if (ch === '/' && css[i + 1] === '*') {
      const end = css.indexOf('*/', i + 2)
      i = end === -1 ? css.length : end + 2
      continue
    }
    if (ch === '"' || ch === "'") {
      const quote = ch
      i++
      while (i < css.length) {
        if (css[i] === '\\') { i += 2; continue }
        if (css[i] === quote) { i++; break }
        i++
      }
      continue
    }
    if (ch === '{') {
      const close = matchBrace(css, i)
      if (close === -1) break
      rules.push({
        prelude: css.slice(preludeStart, i).trim(),
        body: css.slice(i + 1, close),
      })
      i = close + 1
      preludeStart = i
      continue
    }
    if (ch === ';') {
      preludeStart = i + 1
    }
    i++
  }
  return rules
}

/**
 * 收集一条规则里「直接定义在块内的 `--el-*` 自定义属性」。
 * 判据：声明必须是**定义**（`--el-x:`），而不是引用（`var(--el-x)`）。
 * 用 `(?:^|[;{])` 锚定声明起始，`var(...)` / 逗号回退列表里的引用不会被误判。
 */
function elTokenDefinitions(body) {
  const clean = stripComments(body)
  const names = []
  for (const m of clean.matchAll(/(?:^|[;{])\s*(--el-[a-zA-Z0-9-]+)\s*:/g)) {
    names.push(m[1])
  }
  return names
}

/**
 * 判断一条样式规则是否「打在 :root 上」。
 * - bareRoot：选择器就是 `:root` → 特异性 (0,1,0)，与宿主主题 `:root` 同级 → 后出现者胜。
 * - highRoot：`:root.xxx` / `:root:not(...)` 等 → 特异性 ≥(0,2,0) → 顺序无关也压过宿主。
 */
function rootTargets(selectorList) {
  const bare = []
  const high = []
  for (const raw of selectorList.split(',')) {
    const sel = raw.trim()
    if (sel === ':root') bare.push(sel)
    else if (/^:root\b/.test(sel)) high.push(sel)
  }
  return { bare, high }
}

/**
 * 递归收集样式表里所有「打在 :root 上且定义了 --el-*」的规则。
 * @returns Array<{ selector, specificity, elNames, bodyLength }>
 */
function findRootTokenBlocks(css) {
  const hits = []
  const walk = (source) => {
    for (const rule of topLevelRules(source)) {
      const prelude = rule.prelude
      if (prelude.startsWith('@')) {
        const name = prelude.slice(1).split(/[\s({]/)[0].toLowerCase()
        if (NESTED_RULE_AT_RULES.has(name)) walk(rule.body)
        continue
      }
      if (!prelude) continue
      const { bare, high } = rootTargets(prelude)
      if (bare.length === 0 && high.length === 0) continue
      const elNames = elTokenDefinitions(rule.body)
      if (elNames.length === 0) continue
      hits.push({
        selector: (bare.length ? bare : high).join(', '),
        specificity: bare.length ? '(0,1,0) 同级' : '(>=0,2,0) 更高',
        kind: bare.length ? 'bare-root' : 'high-root',
        elNames,
        bodyLength: rule.body.length,
      })
    }
  }
  walk(css)
  return hits
}

// ── 宿主主题 token 交叉核对（量化「顶回几个宿主 token」）────────────────────────

function hostThemeElTokens() {
  if (!existsSync(hostThemeCss)) return null
  const css = stripComments(readFileSync(hostThemeCss, 'utf8'))
  const names = new Set()
  for (const m of css.matchAll(/(--el-[a-zA-Z0-9-]+)\s*:/g)) names.add(m[1])
  return names
}

// ── 扫描 ──────────────────────────────────────────────────────────────────────

function listCssFiles(dir, out = []) {
  let entries = []
  try {
    entries = readdirSync(dir, { withFileTypes: true })
  } catch {
    return out
  }
  for (const entry of entries) {
    if (entry.name === 'node_modules' || entry.name.startsWith('.')) continue
    const full = join(dir, entry.name)
    if (entry.isDirectory()) listCssFiles(full, out)
    else if (entry.isFile() && entry.name.toLowerCase().endsWith('.css')) out.push(full)
  }
  return out
}

const hostTokens = hostThemeElTokens()
const findings = []
const scanned = []

const pluginDirs = existsSync(pluginsDir)
  ? readdirSync(pluginsDir, { withFileTypes: true })
      .filter((e) => e.isDirectory() && !e.name.startsWith('.'))
      .map((e) => e.name)
      .sort()
  : []

for (const plugin of pluginDirs) {
  if (onlyPlugin && plugin !== onlyPlugin) continue
  const distDir = join(pluginsDir, plugin, 'web', 'dist')
  if (!existsSync(distDir)) continue
  const cssFiles = listCssFiles(distDir)
  if (cssFiles.length === 0) continue

  for (const file of cssFiles) {
    const stat = statSync(file)
    const css = readFileSync(file, 'utf8')
    const rel = relative(repoRoot, file).split(sep).join('/')
    const lineCount = css.split('\n').length
    const hits = findRootTokenBlocks(maskComments(css))
    scanned.push({ plugin, file: rel, bytes: stat.size, lines: lineCount, hits: hits.length })

    for (const hit of hits) {
      const collisions = hostTokens
        ? hit.elNames.filter((n) => hostTokens.has(n))
        : []
      findings.push({
        plugin,
        file: rel,
        bytes: stat.size,
        lines: lineCount,
        selector: hit.selector,
        specificity: hit.specificity,
        kind: hit.kind,
        blockLength: hit.bodyLength,
        elCount: hit.elNames.length,
        collisions,
        sample: hit.elNames.slice(0, 6),
        isEpDefaultBlock: hit.elNames.length >= 100,
      })
    }
  }
}

// ── 输出 ──────────────────────────────────────────────────────────────────────

if (asJson) {
  console.log(JSON.stringify({ scanned, findings }, null, 2))
  process.exit(findings.length > 0 ? 1 : 0)
}

console.log(`[check-plugin-style-tokens] 插件根：${pluginsDir}`)
console.log(`[check-plugin-style-tokens] 扫描 ${scanned.length} 个插件产物 CSS，命中 ${findings.length} 处「:root 上定义 --el-*」`)
console.log('')

for (const row of scanned) {
  const tag = row.hits > 0 ? 'RED ' : 'ok  '
  console.log(`  ${tag} ${row.plugin.padEnd(14)} ${String(row.bytes).padStart(8)} B  ${String(row.lines).padStart(3)} 行  ${row.file}`)
}

if (findings.length > 0) {
  console.log('')
  console.log('[check-plugin-style-tokens] 命中明细：')
  for (const f of findings) {
    const kindLabel = f.isEpDefaultBlock
      ? 'EP 默认 token 块（整块顶回宿主主题）'
      : '局部 :root token 块'
    console.log(`  ── ${f.plugin}  ${f.file}`)
    console.log(`     选择器      : ${f.selector}  ${f.specificity}`)
    console.log(`     命中类型    : ${kindLabel}`)
    console.log(`     块长度      : ${f.blockLength} 字符（完整块，非截断）`)
    console.log(`     --el-* 定义 : ${f.elCount} 个`)
    console.log(`     顶回宿主token: ${f.collisions.length} 个${f.collisions.length ? ` → ${f.collisions.slice(0, 8).join(', ')}${f.collisions.length > 8 ? ' …' : ''}` : ''}`)
    console.log(`     定义样例    : ${f.sample.join(', ')}`)
  }
  console.log('')
  console.log('[check-plugin-style-tokens] FAIL：插件产物在 :root 上定义 --el-* 变量。')
  console.log('[check-plugin-style-tokens]   宿主主题 CSS 的 --el-* 覆盖与插件产物同特异性（:root = 0,1,0），')
  console.log('[check-plugin-style-tokens]   插件样式后加载 → 宿主 token 被整体顶回 EP 默认 → 同页两套主题。')
  console.log('[check-plugin-style-tokens]   处置：插件不得把 EP 默认 :root token 块打进产物（见 scripts/check-plugin-style-tokens.mjs 头部机制说明）。')
  process.exit(1)
}

console.log('')
console.log('[check-plugin-style-tokens] OK：所有插件产物均未在 :root 上定义 --el-* 变量')
process.exit(0)
