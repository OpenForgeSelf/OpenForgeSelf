#!/usr/bin/env node
/**
 * 图片模式浮层底色门禁。
 *
 * 不变量：还画在页面树里的对话框 / 抽屉 / 遮罩，不能把底色交给
 * 图片模式会改成 transparent 的变量（--el-bg-color、--el-bg-color-page、
 * --el-fill-color-blank）。那些变量是为了让普通卡片透出背景图；浮层沿用后，
 * 背后的字会叠进表单。
 *
 * 放行：
 * - Teleport 到 body，或 el-dialog（不继承 .app-layout 上被改写的变量；
 *   el-dialog 另由 bg-image-mode.css 接管）
 * - 同一文件里已有 .has-bg-image / app-bg-image-mode 规则，给这个选择器补了
 *   不会被抽空的底（如 --glass-strong-bg）
 *
 * 只打印、不拦提交：浮层用 --el-bg-color-overlay。图片模式把它收成约 12% 的淡罩，
 * 字仍会透，但和主题给 el-dialog 的处理同档，不在本门禁的红线里。
 *
 * 盲区：行内样式、脚本运行时改的 background、没写在「面板/遮罩」选择器上的底色。
 *
 * 用法：node scripts/check-image-mode-float.mjs
 */
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const WIPED = new Set(['--el-bg-color', '--el-bg-color-page', '--el-fill-color-blank'])
const WEAKENED = '--el-bg-color-overlay'
const SKIP_DIR = new Set(['node_modules', 'dist', 'bin', 'obj', 'artifacts'])

const PANEL_SUBJECT = /(?:modal|dialog|drawer|sheet|palette|dlg|confirm)(?:__|-)?(?:box|panel)?$/i
const BOX_SUBJECT = /__box$/i
const CONTROL_SUBJECT = /(?:button|btn|input|select|textarea|label|icon|chip|tag|title|actions|header|footer|body)$/i
const SCRIM_SUBJECT = /(?:mask|overlay|backdrop)$/i

function walk(dir, out = []) {
  if (!fs.existsSync(dir)) return out
  for (const ent of fs.readdirSync(dir, { withFileTypes: true })) {
    if (SKIP_DIR.has(ent.name)) continue
    const abs = path.join(dir, ent.name)
    if (ent.isDirectory()) walk(abs, out)
    else if (/\.(vue|css|scss)$/.test(ent.name)) out.push(abs)
  }
  return out
}

function stripComments(css) {
  return css.replace(/\/\*[\s\S]*?\*\//g, '')
}

function parseRules(css) {
  const src = stripComments(css)
  const rules = []
  let i = 0
  while (i < src.length) {
    const brace = src.indexOf('{', i)
    if (brace < 0) break
    const selector = src.slice(i, brace).trim()
    let depth = 1
    let j = brace + 1
    while (j < src.length && depth > 0) {
      if (src[j] === '{') depth += 1
      else if (src[j] === '}') depth -= 1
      j += 1
    }
    const body = src.slice(brace + 1, j - 1)
    if (selector.startsWith('@')) rules.push(...parseRules(body))
    else if (selector) rules.push({ selector, body })
    i = j
  }
  return rules
}

function subjects(selector) {
  return selector.split(',').map((part) => {
    const chunks = part.trim().split(/\s+|>|\+|~/).filter(Boolean)
    const last = chunks[chunks.length - 1] ?? ''
    return last.split('::')[0].split(':')[0]
  })
}

function classTokens(subject) {
  return [...subject.matchAll(/\.([A-Za-z_][\w-]*)/g)].map((m) => m[1])
}

function subjectName(subject) {
  return subject.replace(/^[.#\w-]*\./, '').replace(/^[.#]/, '')
}

function isPanel(selector, fileHasFixed) {
  return subjects(selector).some((s) => {
    const name = subjectName(s)
    if (CONTROL_SUBJECT.test(name) || SCRIM_SUBJECT.test(name)) return false
    if (PANEL_SUBJECT.test(name)) return true
    return fileHasFixed && BOX_SUBJECT.test(name)
  })
}

function isScrim(selector) {
  return subjects(selector).some((s) => {
    const name = subjectName(s)
    if (!SCRIM_SUBJECT.test(name)) return false
    return /mask$/.test(name) || /modal|dialog|drawer|dlg|confirm/.test(name)
  })
}

function backgroundValues(body) {
  const values = []
  const re = /(?:^|;)\s*background(?:-color)?\s*:\s*([^;]+)/g
  let m
  while ((m = re.exec(body))) values.push(m[1])
  return values
}

function leadingToken(value) {
  const match = value.match(/var\(\s*(--[\w-]+)/)
  return match ? match[1] : null
}

function lineOf(text, index) {
  return text.slice(0, index).split(/\n/).length
}

function findLine(text, selector) {
  const first = selector.split(',')[0].trim().replace(/\s+/g, ' ')
  const escaped = first.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
  const match = new RegExp(`(^|[^\\w.-])${escaped}(?![\\w-])`).exec(text)
  return match ? lineOf(text, match.index) : 1
}

function teleportedClasses(template) {
  const inside = new Set()
  const outside = new Set()
  const re = /<\/?([A-Za-z][\w:-]*)\b([^>]*)>/g
  let depth = 0
  let m
  while ((m = re.exec(template))) {
    const raw = m[1]
    const name = raw.toLowerCase()
    const closing = template[m.index + 1] === '/'
    const selfClose = /\/>$/.test(m[0]) || m[2].trimEnd().endsWith('/')
    const portal = name === 'teleport' || name === 'el-dialog'
    if (closing) {
      if (portal && depth > 0) depth -= 1
      continue
    }
    const classes = [...m[2].matchAll(/\bclass\s*=\s*"([^"]*)"/g)].flatMap((c) => c[1].split(/\s+/))
    for (const cls of classes) {
      if (!cls) continue
      if (depth > 0) inside.add(cls)
      else outside.add(cls)
    }
    if (portal && !selfClose) depth += 1
  }
  const onlyInside = new Set()
  for (const cls of inside) if (!outside.has(cls)) onlyInside.add(cls)
  return onlyInside
}

function rescued(rules, selector) {
  const classes = subjects(selector).flatMap(classTokens)
  if (!classes.length) return false
  return rules.some((rule) => {
    if (!/has-bg-image|app-bg-image-mode/.test(rule.selector)) return false
    if (!classes.some((cls) => rule.selector.includes(`.${cls}`))) return false
    const values = backgroundValues(rule.body)
    if (!values.length) return false
    const tokens = values.map(leadingToken).filter(Boolean)
    return tokens.some((token) => !WIPED.has(token) && token !== WEAKENED)
  })
}

function classifyFile(rel, text) {
  const template = rel.endsWith('.vue')
    ? (text.match(/<template[^>]*>([\s\S]*?)<\/template>/)?.[1] ?? '')
    : ''
  const css = rel.endsWith('.vue')
    ? [...text.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map((m) => m[1]).join('\n')
    : text
  const rules = parseRules(css)
  const portal = teleportedClasses(template)
  const fileHasFixed = rules.some((rule) => /position\s*:\s*fixed/.test(rule.body))
  const errors = []
  const warnings = []
  for (const rule of rules) {
    const values = backgroundValues(rule.body)
    if (!values.length) continue
    const tokens = [...new Set(values.map(leadingToken).filter(Boolean))]
    const wiped = tokens.filter((token) => WIPED.has(token))
    const weakened = tokens.includes(WEAKENED)
    if (!wiped.length && !weakened) continue
    const classes = subjects(rule.selector).flatMap(classTokens)
    if (classes.some((cls) => portal.has(cls))) continue
    if (rule.selector.includes('.el-dialog')) continue
    if (rescued(rules, rule.selector)) continue
    const panel = isPanel(rule.selector, fileHasFixed)
    const scrim = !panel && isScrim(rule.selector) && wiped.length > 0
    if (!panel && !scrim) continue
    const hit = {
      file: rel,
      line: findLine(text, rule.selector),
      selector: rule.selector.replace(/\s+/g, ' ').trim(),
      tokens: wiped.length ? wiped : [WEAKENED],
      kind: panel ? 'panel' : 'scrim',
    }
    if (wiped.length) errors.push(hit)
    else warnings.push(hit)
  }
  return { errors, warnings }
}

function scanRoots(roots) {
  const errors = []
  const warnings = []
  let files = 0
  for (const root of roots) {
    for (const abs of walk(root)) {
      files += 1
      const rel = path.relative(ROOT, abs).split(path.sep).join('/')
      const text = fs.readFileSync(abs, 'utf8')
      const found = classifyFile(rel, text)
      errors.push(...found.errors)
      warnings.push(...found.warnings)
    }
  }
  return { files, errors, warnings }
}

function selfTest() {
  const bad = `
    <template><div class="demo-modal"><div class="demo-modal__box"></div></div></template>
    <style>
    .demo-modal { position: fixed; inset: 0; }
    .demo-modal__box { background: var(--el-bg-color); }
    </style>`
  const fixed = bad.replace(
    '</style>',
    `.app-layout.has-bg-image .demo-modal__box { background-color: var(--glass-strong-bg); background-image: linear-gradient(var(--glass-strong-bg), var(--glass-strong-bg)); }
    </style>`,
  )
  const teleported = `
    <template><Teleport to="body"><div class="demo-modal__box"></div></Teleport></template>
    <style>.demo-modal__box { background: var(--el-bg-color); }</style>`
  const card = `<style>.card { background: var(--el-bg-color); }</style>`
  const problems = []
  if (!classifyFile('bad.vue', bad).errors.length) problems.push('阳性样本没有报红')
  if (classifyFile('fixed.vue', fixed).errors.length) problems.push('已补玻璃底的样本被误报')
  if (classifyFile('teleport.vue', teleported).errors.length) problems.push('Teleport 到 body 的样本被误报')
  if (classifyFile('card.vue', card).errors.length) problems.push('普通卡片被误报')
  return problems
}

const problems = selfTest()
if (problems.length) {
  console.error('check-image-mode-float 自检失败：')
  for (const problem of problems) console.error(`  - ${problem}`)
  process.exit(1)
}

const { files, errors, warnings } = scanRoots([
  path.join(ROOT, 'Plugins'),
  path.join(ROOT, 'ForgeSelf.Web', 'src'),
])

function printHit(hit) {
  console.error(`  ${hit.file}:${hit.line}  ${hit.kind}  ${hit.selector}  ← ${hit.tokens.join(', ')}`)
}

const baselinePath = path.join(ROOT, 'scripts', 'image-mode-float-baseline.json')
const baseline = JSON.parse(fs.readFileSync(baselinePath, 'utf8'))
const today = new Date().toISOString().slice(0, 10)
const known = new Set(baseline.map((item) => `${item.file} ${item.selector}`))
const fresh = []
const expired = []
for (const hit of errors) {
  const key = `${hit.file} ${hit.selector}`
  const entry = baseline.find((item) => `${item.file} ${item.selector}` === key)
  if (!entry) fresh.push(hit)
  else if (entry.expires < today) expired.push({ ...hit, expires: entry.expires })
}
const stale = baseline.filter((item) => !errors.some((hit) => hit.file === item.file && hit.selector === item.selector))
const verbose = process.argv.includes('--verbose')

if (verbose && warnings.length) {
  console.log(`半透提示 ${warnings.length} 处（--el-bg-color-overlay 在图片模式约 12%，字仍可能透；不拦截）：`)
  for (const hit of warnings) console.log(`  ${hit.file}:${hit.line}  ${hit.kind}  ${hit.selector}`)
}

const failed = fresh.length + expired.length + stale.length
if (failed) {
  if (fresh.length) {
    console.error(`check-image-mode-float FAIL（新增 ${fresh.length} 处浮层底色会在图片模式变成全透明）：`)
    for (const hit of fresh) printHit(hit)
  }
  if (expired.length) {
    console.error('check-image-mode-float FAIL（存量豁免已到期，修掉或在 baseline 里写明续期理由）：')
    for (const hit of expired) printHit(hit)
  }
  if (stale.length) {
    console.error('check-image-mode-float FAIL（baseline 里这些选择器已经不再违规，请从 scripts/image-mode-float-baseline.json 删掉）：')
    for (const item of stale) console.error(`  ${item.file}  ${item.selector}`)
  }
  console.error('修法：浮层改用 var(--glass-strong-bg)（可叠层），或在 .app-layout.has-bg-image 下另写底色；遮罩改用不会被抽空的 --el-text-color-primary / --el-mask-color。')
  process.exit(1)
}

console.log(`check-image-mode-float OK：扫描 ${files} 个样式文件，新增全透明浮层 0 处，存量 ${known.size} 处，半透提示 ${warnings.length} 处`)
