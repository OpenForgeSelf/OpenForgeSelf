#!/usr/bin/env node
// 禁止「新增」硬编码色值（棘轮 ratchet · 文件级增量）。
//
// 背景：AGENTS.md §7 规定「样式只用 --el-* 与 Tailwind 布局原语，不硬编码色值」，
// 但实测仓库存在大量历史硬编码色值（首次测量：ForgeSelf.Web/src 1449 处、Plugins/*/web/src 777 处）。
// 一刀切设为 ESLint error 会直接炸掉 `pnpm run check`，故采用棘轮：记录基线，只禁止增量上涨。
//
// 口径（S14-c · 2026-12-13 由「目录计数」改为「文件级增量」）：
//   旧口径（目录计数）：每个目标目录一个总数 → 同一目录内「A 文件少 N 处、B 文件多 N 处」
//     净值为 0 即放行（别处减少可抵消此处新增）→ 棘轮对单个文件几乎没有约束力；
//     插件目录尤其明显（Sems 基线 178 / 实测 12 = 166 个空槽）。
//   新口径（文件级增量）：逐文件记录基线处数 → 任一文件的实测处数超过它自己的基线即判红；
//     基线里没有的文件（新增文件）按 0 计 → 新文件带任何裸色值都会拦下。
//     「总量」只作汇总读数，不参与判定（总量相等 ≠ 无回归）。
//   基线文件格式：{ generatedAt, mode: "file", total, files: { "<仓库相对路径>": <处数> } }
//   兼容：读到旧格式（只有 dirs、没有 files）→ 回退旧的目录级口径并打印迁移提示；
//         绝不把旧基线按 0 处理（否则会误报全仓红）。
//
// 用法：
//   node scripts/check-style-tokens.mjs            # 对比基线，超出则 exit 1
//   node scripts/check-style-tokens.mjs --update   # 用当前实测值重写基线
//   node scripts/check-style-tokens.mjs --print    # 打印当前逐文件实测（诊断用）
//
// 基线文件：scripts/style-token-baseline.json（随代码入库）。

import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const BASELINE = path.join(ROOT, 'scripts', 'style-token-baseline.json')

// 目标目录（相对仓库根）
const targets = ['ForgeSelf.Web/src']
// token 定义层豁免：主题 token 文件（workshop-forge.css / bg-image-mode.css）天然承载
// 设计稿色板 hex（DESIGN.md「三系统」：token 单一来源），不算「硬编码色值」违规。
// 组件层（*.vue / *.ts / 非 themes/ 的 css）仍受棘轮约束。
const EXCLUDE_SUFFIXES = ['/styles/themes/']

function isExcluded(rel) {
  return EXCLUDE_SUFFIXES.some((s) => rel.includes(s))
}

const pluginsDir = path.join(ROOT, 'Plugins')
if (fs.existsSync(pluginsDir)) {
  for (const d of fs.readdirSync(pluginsDir)) {
    const rel = path.posix.join('Plugins', d, 'web', 'src')
    if (fs.existsSync(path.join(ROOT, rel))) targets.push(rel)
  }
}

const EXT = new Set(['.vue', '.ts', '.tsx', '.css', '.scss', '.less'])
// 硬编码色值：hex / rgb(a) / oklch / hsl(a)
const COLOR_RE = /#[0-9a-fA-F]{3,8}\b|\brgba?\(|\boklch\(|\bhsla?\(/g

function walk(dir, out = []) {
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name)
    if (e.isDirectory()) walk(p, out)
    else if (EXT.has(path.extname(e.name).toLowerCase())) out.push(p)
  }
  return out
}

/** 逐文件统计硬编码色值处数 → Map<仓库相对路径, 处数>（0 处不进表）。 */
function countFiles(rel) {
  const abs = path.join(ROOT, rel)
  const out = new Map()
  if (!fs.existsSync(abs)) return out
  for (const f of walk(abs)) {
    const relF = path.posix.join(rel, path.relative(abs, f).split(path.sep).join('/'))
    if (isExcluded(relF)) continue
    const txt = fs.readFileSync(f, 'utf8')
    const m = txt.match(COLOR_RE)
    if (m && m.length) out.set(relF, m.length)
  }
  return out
}

const currentFiles = new Map()
let total = 0
for (const t of targets) {
  for (const [file, count] of countFiles(t)) {
    currentFiles.set(file, count)
    total += count
  }
}

const sortedFiles = () => [...currentFiles.keys()].sort()

if (process.argv.includes('--print')) {
  for (const file of sortedFiles()) console.log(`${currentFiles.get(file)}\t${file}`)
  console.log(`[style-tokens] 合计 ${total} 处（${currentFiles.size} 个文件 / ${targets.length} 个目录）`)
  process.exit(0)
}

if (process.argv.includes('--update')) {
  const files = {}
  for (const file of sortedFiles()) files[file] = currentFiles.get(file)
  const data = { generatedAt: new Date().toISOString().slice(0, 10), mode: 'file', total, files }
  // 仓库约定：随代码入库的 .json 用 CRLF + UTF-8 无 BOM
  fs.writeFileSync(BASELINE, `${JSON.stringify(data, null, 2).replace(/\n/g, '\r\n')}\r\n`, 'utf8')
  console.log(`[style-tokens] 基线已更新 -> ${path.relative(ROOT, BASELINE)}`)
  console.log(`[style-tokens] 合计 ${total} 处（${currentFiles.size} 个文件 / ${targets.length} 个目录）`)
  process.exit(0)
}

if (!fs.existsSync(BASELINE)) {
  console.log('[style-tokens] 无基线文件，跳过（先运行：node scripts/check-style-tokens.mjs --update）')
  process.exit(0)
}

const base = JSON.parse(fs.readFileSync(BASELINE, 'utf8'))

// 旧格式（只有 dirs）兼容：回退旧的目录级口径，不把旧基线按 0 处理。
if (!base.files || typeof base.files !== 'object') {
  console.log('[style-tokens] 提示：基线仍是旧的「目录计数」格式 → 本次按旧口径校验；迁移：node scripts/check-style-tokens.mjs --update')
  const legacy = []
  for (const t of targets) {
    let now = 0
    for (const [file, count] of currentFiles) if (file.startsWith(`${t}/`)) now += count
    const was = base.dirs?.[t] ?? 0
    if (now > was) legacy.push({ target: t, was, now, delta: now - was })
  }
  console.log(`[style-tokens] 硬编码色值合计 ${total}（基线 ${base.total}，目录计数口径）`)
  if (legacy.length === 0) {
    console.log('[style-tokens] PASS：无新增硬编码色值')
    process.exit(0)
  }
  console.log('[style-tokens] FAIL：以下目录新增了硬编码色值（AGENTS.md §7 禁止）：')
  for (const r of legacy) console.log(`  - ${r.target}：${r.was} -> ${r.now}（+${r.delta}）`)
  process.exit(1)
}

// 新口径：文件级增量。
const regressions = []
for (const [file, now] of currentFiles) {
  const was = base.files[file] ?? 0
  if (now > was) regressions.push({ file, was, now, delta: now - was })
}
const improved = Object.keys(base.files).filter((f) => (currentFiles.get(f) ?? 0) < (base.files[f] ?? 0)).length

console.log(`[style-tokens] 硬编码色值合计 ${total}（基线 ${base.total}，文件级增量口径）`)
if (regressions.length === 0) {
  const notes = []
  if (improved > 0) notes.push(`${improved} 个文件较基线减少`)
  if ((base.total || 0) > total) notes.push(`较基线总量减少 ${(base.total || 0) - total} 处`)
  console.log(`[style-tokens] PASS：无新增硬编码色值${notes.length ? `（${notes.join('，')}）` : ''}`)
  process.exit(0)
}

console.log('[style-tokens] FAIL：以下文件新增了硬编码色值（AGENTS.md §7 禁止）：')
for (const r of regressions.sort((a, b) => b.delta - a.delta || a.file.localeCompare(b.file))) {
  console.log(`  - ${r.file}：${r.was} -> ${r.now}（+${r.delta}）`)
}
console.log('[style-tokens] 基线里没有的文件按 0 计（新增文件、改名后请先确认归属再更新基线）。')
console.log('[style-tokens] 请改用 Element Plus 官方 --el-* 变量或 Tailwind 布局原语；')
console.log('[style-tokens] 若确为合理新增（如第三方集成），先与维护者确认，勿直接跑 --update 抹平。')
process.exit(1)
