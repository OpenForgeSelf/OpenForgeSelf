import { existsSync, readFileSync } from 'node:fs'
import path from 'node:path'
import { afterAll, beforeEach, describe, expect, it } from 'vitest'

/**
 * 主题 token 明暗语义守卫（PC-025 G2）。
 *
 * 背景（2026-11-06 用户输入1）：暗色下 DbAdmin 选中连接行背景 `--el-color-primary-light-8`
 * 被定义成亮金 #FDE68A，文字 `--el-text-color-primary` 为 #F4F0E7，实测对比度 1.10:1。
 * 根因是 `html.dark` 的 `--el-color-primary-light-3..9` 比主色更亮，与 Element Plus 暗色语义
 * （light-N = 主色与黑混合、N 越大越暗的**背景级** token）相反。
 *
 * 本测试直接解析主题真源文件，枚举两套主题的 token 并断言：
 * 1) 暗色 light-N 必须逐级变暗且都低于主色亮度；
 * 2) primary 浅底与常用前景的 WCAG 对比度 ≥4.5；
 * 3) 浅色选中行同样 ≥4.5（防修暗色时压坏浅色）。
 *
 * 注意：文件必须以 `.test.ts` 结尾——`vitest.config.ts` 的 exclude 含 `**\/*.spec.ts`
 *（`.spec.ts` 留给 Playwright e2e），命名为 spec 会被静默跳过。
 */

// vitest 由 Vite 转译，import.meta.url 是 http(s) 形态，不能直接交给 readFileSync；
// 兼容「从 ForgeSelf.Web 运行」与「从仓库根运行」两种 cwd。
const CSS_PATH = [
  path.resolve(process.cwd(), 'src/styles/themes/workshop-forge.css'),
  path.resolve(process.cwd(), 'ForgeSelf.Web/src/styles/themes/workshop-forge.css'),
].find((candidate) => existsSync(candidate))
if (!CSS_PATH) throw new Error('未找到 workshop-forge.css（cwd 应为 ForgeSelf.Web 或仓库根）')
const css = readFileSync(CSS_PATH, 'utf8')

function extractBlock(selector: string): string {
  const selectorIndex = css.indexOf(`${selector} {`)
  if (selectorIndex < 0) {
    throw new Error(`主题文件缺少选择器 ${selector}（解析失败即红灯，不允许静默跳过）`)
  }
  const open = css.indexOf('{', selectorIndex)
  let depth = 0
  for (let i = open; i < css.length; i++) {
    if (css[i] === '{') depth++
    else if (css[i] === '}') {
      depth--
      if (depth === 0) return css.slice(open + 1, i)
    }
  }
  throw new Error(`主题文件 ${selector} 块未闭合`)
}

function parseTokens(block: string): Record<string, string> {
  const tokens: Record<string, string> = {}
  for (const match of block.matchAll(/(--[a-zA-Z][\w-]*)\s*:\s*([^;]+);/g)) {
    tokens[match[1]] = match[2].trim()
  }
  return tokens
}

const lightTokens = parseTokens(extractBlock(':root'))
const darkTokens = parseTokens(extractBlock('html.dark'))

function hexToRgb(hex: string): [number, number, number] {
  const value = hex.trim().toLowerCase()
  if (!/^#[0-9a-f]{3,8}$/.test(value)) throw new Error(`不是 hex 色值: ${hex}`)
  if (value.length === 4) {
    return [
      parseInt(value[1] + value[1], 16),
      parseInt(value[2] + value[2], 16),
      parseInt(value[3] + value[3], 16),
    ]
  }
  return [
    parseInt(value.slice(1, 3), 16),
    parseInt(value.slice(3, 5), 16),
    parseInt(value.slice(5, 7), 16),
  ]
}

function luminance(hex: string): number {
  const channels = hexToRgb(hex).map((channel) => {
    const ratio = channel / 255
    return ratio <= 0.03928 ? ratio / 12.92 : ((ratio + 0.055) / 1.055) ** 2.4
  })
  return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2]
}

function contrast(a: string, b: string): number {
  const [lighter, darker] = [luminance(a), luminance(b)].sort((x, y) => y - x)
  return (lighter + 0.05) / (darker + 0.05)
}

function token(tokens: Record<string, string>, name: string): string {
  const value = tokens[name]
  if (!value) throw new Error(`主题块缺少 token ${name}`)
  return value
}

describe('workshop-forge 主题 token 明暗语义', () => {
  it('阳性对照：两套主题都解析到 primary 阶梯', () => {
    for (const name of ['--el-color-primary', '--el-color-primary-light-3', '--el-color-primary-light-9']) {
      expect(token(lightTokens, name), `light ${name}`).toMatch(/^#[0-9a-fA-F]{3,8}$/)
      expect(token(darkTokens, name), `dark ${name}`).toMatch(/^#[0-9a-fA-F]{3,8}$/)
    }
  })

  it('暗色 primary light-3/5/7/8/9 必须逐级更暗且都低于主色亮度', () => {
    const base = luminance(token(darkTokens, '--el-color-primary'))
    const steps = ['3', '5', '7', '8', '9'].map((n) => {
      const name = `--el-color-primary-light-${n}`
      const value = token(darkTokens, name)
      const lum = luminance(value)
      expect(lum, `${name}=${value} 必须比 --el-color-primary 更暗（当前 ${lum.toFixed(4)} >= ${base.toFixed(4)}）`).toBeLessThan(base)
      return { name, value, lum }
    })

    for (let i = 1; i < steps.length; i++) {
      expect(
        steps[i].lum,
        `${steps[i].name}=${steps[i].value} 必须比 ${steps[i - 1].name}=${steps[i - 1].value} 更暗（N 越大越暗）`,
      ).toBeLessThan(steps[i - 1].lum)
    }
  })

  it('暗色选中行（light-8 底 + text-primary 字）对比度 ≥4.5', () => {
    const background = token(darkTokens, '--el-color-primary-light-8')
    const foreground = token(darkTokens, '--el-text-color-primary')
    const ratio = contrast(background, foreground)
    expect(ratio, `dark light-8 ${background} vs text-primary ${foreground} = ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(4.5)
  })

  it('暗色主色标签/横幅（light-9 底 + primary 字）对比度 ≥4.5', () => {
    const background = token(darkTokens, '--el-color-primary-light-9')
    const foreground = token(darkTokens, '--el-color-primary')
    const ratio = contrast(background, foreground)
    expect(ratio, `dark light-9 ${background} vs primary ${foreground} = ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(4.5)
  })

  it('浅色选中行（light-8 底 + text-primary 字）对比度 ≥4.5', () => {
    const background = token(lightTokens, '--el-color-primary-light-8')
    const foreground = token(lightTokens, '--el-text-color-primary')
    const ratio = contrast(background, foreground)
    expect(ratio, `light light-8 ${background} vs text-primary ${foreground} = ${ratio.toFixed(2)}:1`).toBeGreaterThanOrEqual(4.5)
  })

  // ── AC-11（2026-11-22 绑定 UX 二轮）：GitHub 绑定域自定义面 token 组合明暗两态全部 ≥4.5 ──
  // 注：EP 内建状态横幅（error/warning/success light-9 底 + 主色字）在暗色 <4.5，属主题级既有欠账
  // （暗色主状态色过暗），另批修（TODO：主题暗色状态色对比度），不在绑定域收敛。
  it('AC-11 绑定域：设备码块与次要说明明暗两态对比度 ≥4.5', () => {
    const combos: Array<{ label: string; bg: string; fg: string }> = [
      { label: '设备码块（fill-light 底 + text-primary 字）', bg: '--el-fill-color-light', fg: '--el-text-color-primary' },
      { label: '绑定说明（fill-lighter 底 + text-primary 字）', bg: '--el-fill-color-lighter', fg: '--el-text-color-primary' },
      { label: '次要说明（bg 底 + text-secondary 字）', bg: '--el-bg-color', fg: '--el-text-color-secondary' },
    ]
    for (const themes of [['dark', darkTokens], ['light', lightTokens]] as const) {
      const [themeName, tokens] = themes
      for (const combo of combos) {
        const ratio = contrast(token(tokens, combo.bg), token(tokens, combo.fg))
        expect(
          ratio,
          `${themeName} ${combo.label} = ${ratio.toFixed(2)}:1（须 ≥4.5）`,
        ).toBeGreaterThanOrEqual(4.5)
      }
    }
  })
})

/**
 * 表面 token 接管守卫（G2 · 2026-11-23 W6 走查实证缺陷类）。
 *
 * 缺陷：亮块 `--el-bg-color-overlay` 留 EP 默认纯白 #FFFFFF，暗块却是暖深 #1B1815——
 * EP 浮层组件（el-dialog/messagebox/dropdown 等）在亮色主题下呈纯白大面板，
 * 与宣纸暖调内容区割裂（用户走查反馈，输入23）。暗块先行接管、亮块漏配 =
 * 「两块供给不对称」这一缺陷类的症状。
 *
 * 守卫：表面族 token 在亮/暗两块都必须被主题接管（值 ≠ EP 2.14.3 官方默认）。
 * 语义裁决：--el-fill-color-blank 保留 EP 白（输入/按钮无填充底，白输入面在暖面板上
 * 是有意的层级对比，EP 惯例）——不纳入本守卫；如需暖化另批评审。
 */
const EP_DEFAULT_SURFACES: Record<string, { light: string; dark: string }> = {
  '--el-bg-color': { light: '#ffffff', dark: '#141414' },
  '--el-bg-color-page': { light: '#f2f3f5', dark: '#0a0a0a' },
  '--el-bg-color-overlay': { light: '#ffffff', dark: '#1d1e1f' },
  '--el-fill-color': { light: '#f0f2f5', dark: '#303030' },
  '--el-fill-color-light': { light: '#f5f7fa', dark: '#262727' },
  '--el-fill-color-lighter': { light: '#fafafa', dark: '#1d1e1f' },
}

describe('workshop-forge 主题表面 token 接管（浮层面漏配缺陷类守卫）', () => {
  for (const [name, defaults] of Object.entries(EP_DEFAULT_SURFACES)) {
    it(`${name} 亮/暗两块都被主题接管（≠ EP 默认）`, () => {
      const lightValue = token(lightTokens, name).toLowerCase()
      const darkValue = token(darkTokens, name).toLowerCase()
      expect(
        lightValue,
        `light ${name}=${lightValue} 仍为 EP 默认值——浮层表面漏配（参考 2026-11-23 弹窗白底缺陷）：须在亮块重定义为主题暖调面`,
      ).not.toBe(defaults.light)
      expect(
        darkValue,
        `dark ${name}=${darkValue} 仍为 EP 默认值——浮层表面漏配：须在暗块重定义为主题暖调面`,
      ).not.toBe(defaults.dark)
    })
  }
})

/* ══════════════════════════════════════════════════════════════════════════════
 * 运行时级联守卫（S15 · 补「表面 token 接管守卫」的运行时盲区；2026-12-13 加载层修法落地后收口）
 *
 * 盲区：上面那个守卫**只静态解析主题文件**，断言 6 个 surface token 在主题文件里
 * ≠ EP 默认 —— 它证明的是「主题文件写对了」，**没有**证明「这些 token 真的到达了页面」。
 * 运行时宿主 token 恰被插件产物里的 EP 默认 `:root` 块覆盖回 `#f2f3f5`（浅色），
 * 于是「表面 token 接管」这条保证**已被架空**（vacuous guard）：静态绿灯 ≠ 运行时生效。
 *
 * 本节用 jsdom 的真实层叠把「运行时读数」补上：
 *   - 污染源 = `element-plus/theme-chalk/base.css` 的**完整** `:root` 块。
 *     EP 每个组件的 `style/css.mjs` 都先 `import "../../base/style/css.mjs"` ⇒ 该文件
 *     必然进入产物 ⇒ 任何引入哪怕一个 EP 组件样式的插件产物都带着它。
 *   - 宿主样式 = `src/styles/themes/workshop-forge.css` 真源（浅色块）。
 *   - 两条**位置**语义（本节要钉死的因果）：
 *       ① 修复后（现网）：插件样式排在宿主样式**之前** —— 宿主 `src/utils/pluginViewLoader.ts`
 *          用 `insertBefore` 锚点插到第一个宿主样式节点之前 ⇒ 同特异性 `:root`(0,1,0)
 *          下宿主主题永远后加载、永远胜出；
 *       ② 修复前（旧加载顺序）：插件样式被 `document.head.appendChild(link)` 追加在宿主样式
 *          **之后** ⇒ 后者胜 ⇒ 宿主 token 被顶回 EP 默认值。
 *
 * ⚠️ jsdom 层叠的已知边界（实测）：
 *   jsdom **不实现特异性**，只按「文档顺序后者胜」处理。因此本守卫只覆盖「文档顺序」这一条
 *   机制（也正是本次缺陷的机制）；「`html.dark` 特异性更高所以暗色免疫」这条结论
 *   **不能**用本 harness 断言（jsdom 会给错答案），要验它得上真实浏览器 / e2e。
 *   另注：jsdom 的 `document.styleSheets` 按样式节点**挂载顺序**排列而非 DOM 位置
 *   ⇒ 每次注入后调 `normalizeStyleSheetOrder()` 把两者对齐，
 *   于是「唯一变量 = DOM 位置」在 harness 内成立。
 *
 * 守卫形态（2026-12-13 收口）：原第 4 条是 `it.fails`（"已知缺陷 · 已布防"），
 * 守的是**已经不存在的旧加载顺序** ⇒ 加载层修法落地后它已过时，拆成两条**硬断言**：
 *   - 「守卫·新契约」：插件样式在前 ⇒ 6 个 surface token 全部 == 宿主主题值（绿）；
 *   - 「机制对照·旧顺序」：插件样式在后 ⇒ 6 个 surface token 全部 == EP 默认值（绿），
 *     即「旧顺序会污染」是事实、DOM 位置是唯一变量。
 * 两条合起来把「顺序 → 谁赢」的因果钉死，且不留 `it.fails` 那种「等哪天有人翻过来」的悬置状态。
 * ══════════════════════════════════════════════════════════════════════════════ */

// ── 污染源：EP 默认 token 块（取自 node_modules 的真实产物源）────────────────
const EP_BASE_CSS_PATH = [
  path.resolve(process.cwd(), 'node_modules/element-plus/theme-chalk/base.css'),
  path.resolve(process.cwd(), 'ForgeSelf.Web/node_modules/element-plus/theme-chalk/base.css'),
].find((candidate) => existsSync(candidate))
if (!EP_BASE_CSS_PATH) {
  throw new Error('未找到 element-plus/theme-chalk/base.css（cwd 应为 ForgeSelf.Web 或仓库根；先 pnpm -C ForgeSelf.Web install）')
}
const epBaseCss = readFileSync(EP_BASE_CSS_PATH, 'utf8')

/**
 * 切出 CSS 里**第一个完整的** `:root` 块正文（不做任何长度截断）。
 * EP 那个块实长 4816 字符 —— 任何 `[^}]{0,1200}` 之类的截断匹配都会漏判它。
 */
function extractFirstRootBlock(source: string): string {
  const match = /(?:^|[^a-zA-Z0-9_-]):root\s*\{/.exec(source)
  if (!match) throw new Error('EP base.css 缺少 :root 块（解析失败即红灯，不允许静默跳过）')
  const open = match.index + match[0].length - 1
  let depth = 0
  for (let i = open; i < source.length; i++) {
    if (source[i] === '{') depth++
    else if (source[i] === '}') {
      depth--
      if (depth === 0) return source.slice(open + 1, i)
    }
  }
  throw new Error('EP base.css 的 :root 块未闭合')
}

const epRootBlock = extractFirstRootBlock(epBaseCss)
const epRootTokens = parseTokens(epRootBlock)

// 防回归：确保我们取到的是「完整块」而不是被截断的片段（截断匹配是本守卫类历史上漏判的根因）
if (epRootBlock.length < 1200) {
  throw new Error(`EP :root 块长度异常（${epRootBlock.length} 字符）——提取逻辑疑似被截断，守卫会漏判`)
}

// ── DOM 注入 / 读数辅助 ──────────────────────────────────────────────────────
const GUARD_STYLE_ATTR = 'data-workshop-forge-cascade-guard'

function injectStyle(cssText: string): HTMLElement {
  const style = document.createElement('style')
  style.setAttribute(GUARD_STYLE_ATTR, '1')
  style.textContent = cssText
  document.head.appendChild(style)
  return style
}

/**
 * 把样式节点插到指定节点**之前**（模拟 `pluginViewLoader.insertBeforeHostStyles`
 * 的「插件样式排在宿主样式之前」锚点语义）。
 */
function injectStyleBefore(cssText: string, reference: Element): HTMLElement {
  const style = document.createElement('style')
  style.setAttribute(GUARD_STYLE_ATTR, '1')
  style.textContent = cssText
  document.head.insertBefore(style, reference)
  return style
}

/**
 * 让 jsdom 的层叠顺序与浏览器一致。
 *
 * jsdom 的 `document.styleSheets` 按样式节点的**挂载顺序**排列，而真实浏览器按
 * **DOM 位置**决定层叠顺序（`getComputedStyle` 的级联取 DOM 顺序后者胜）。
 * 本守卫把 `<style>` 节点按其当前 DOM 顺序重新插入一次，令两者对齐 ——
 * 于是「唯一变量 = DOM 位置」这件事在 harness 内成立
 * （与 `src/utils/__tests__/pluginViewLoader.cascade.test.ts` 同法）。
 */
function normalizeStyleSheetOrder(): void {
  const styles = [...document.head.querySelectorAll('style')]
  for (const s of styles) s.remove()
  for (const s of styles) document.head.appendChild(s)
}

function clearInjectedStyles(): void {
  document.head.querySelectorAll(`style[${GUARD_STYLE_ATTR}]`).forEach((el) => el.remove())
}

/** 回读运行时计算值（真实层叠结果），统一小写便于与主题值比对。 */
function computedToken(name: string): string {
  return getComputedStyle(document.documentElement).getPropertyValue(name).trim().toLowerCase()
}

/**
 * 归一化颜色字面量：`#rgb` 展开为 `#rrggbb`、统一小写；非 hex 原样返回。
 *
 * EP 官方默认里 `--el-bg-color` / `--el-bg-color-overlay` 是 3 位 hex（`#fff`），
 * 主题侧是 6 位（`#fbf7ee`）—— 不归一化就会把「同一个颜色」判成不相等。
 */
function normalizeColor(value: string): string {
  const v = value.trim().toLowerCase()
  if (/^#[0-9a-f]{3}$/.test(v)) return `#${v[1]}${v[1]}${v[2]}${v[2]}${v[3]}${v[3]}`
  return v
}

const SURFACE_TOKEN_NAMES = Object.keys(EP_DEFAULT_SURFACES)

describe('宿主主题 token 的运行时级联守卫（插件 :root token 污染类）', () => {
  beforeEach(() => {
    clearInjectedStyles()
    document.documentElement.classList.remove('dark')
  })

  afterAll(() => {
    clearInjectedStyles()
  })

  it('自证①·运行时读数通道有效：只注入宿主主题时，surface token 的计算值 == 主题值', () => {
    injectStyle(css)
    for (const name of SURFACE_TOKEN_NAMES) {
      expect(
        computedToken(name),
        `${name} 的运行时计算值应等于主题文件里的值（说明本 harness 读得到真实层叠结果）`,
      ).toBe(token(lightTokens, name).toLowerCase())
    }
  })

  it('自证②·污染可复现：插件 :root（EP 默认块）后加载时，宿主 surface token 被顶回 EP 默认', () => {
    injectStyle(css)
    injectStyle(`:root{${epRootBlock}}`) // 模拟 pluginViewLoader：插件 CSS 追加在主题 CSS 之后

    const epDefault = token(epRootTokens, '--el-bg-color-page').toLowerCase()
    const themeValue = token(lightTokens, '--el-bg-color-page').toLowerCase()

    expect(epDefault, 'EP 默认 --el-bg-color-page 应与主题值不同，否则本用例无意义').not.toBe(themeValue)
    expect(
      computedToken('--el-bg-color-page'),
      '插件 :root 后加载时，宿主 --el-bg-color-page 应被顶回 EP 默认值（这正是缺陷机制）',
    ).toBe(epDefault)
  })

  it('自证③·唯一变量是文档顺序：插件 :root 先于宿主主题加载时，宿主值胜出', () => {
    injectStyle(`:root{${epRootBlock}}`)
    injectStyle(css)

    expect(
      computedToken('--el-bg-color-page'),
      '同特异性下后出现者胜：插件 :root 在前、宿主主题在后时，宿主值必须胜出',
    ).toBe(token(lightTokens, '--el-bg-color-page').toLowerCase())
  })

  it('守卫·新契约：插件样式排在宿主样式之前时，6 个 surface token 的运行时计算值全部 == 宿主主题值', () => {
    // 模拟**修复后**的加载顺序：宿主主题样式先建为锚点，插件样式用 insertBefore 插到它**前面**
    // （与 `pluginViewLoader.insertBeforeHostStyles` 的锚点语义同构）。
    const hostStyle = injectStyle(css)
    injectStyleBefore(`:root{${epRootBlock}}`, hostStyle)
    normalizeStyleSheetOrder()

    for (const name of SURFACE_TOKEN_NAMES) {
      expect(
        normalizeColor(computedToken(name)),
        `${name} 的运行时计算值应等于宿主主题值 ${normalizeColor(token(lightTokens, name))}（插件样式排在宿主样式之前时，同特异性 :root 下宿主主题永远后加载、永远胜出）`,
      ).toBe(normalizeColor(token(lightTokens, name)))
    }
  })

  it('机制对照·旧顺序：插件样式排在宿主样式之后时，6 个 surface token 全部被顶回 EP 默认值', () => {
    // 模拟**修复前**的加载顺序：插件样式被 `document.head.appendChild(link)` 追加在宿主样式**之后**。
    injectStyle(css)
    injectStyle(`:root{${epRootBlock}}`)
    normalizeStyleSheetOrder()

    for (const name of SURFACE_TOKEN_NAMES) {
      const epDefault = normalizeColor(token(epRootTokens, name))
      const themeValue = normalizeColor(token(lightTokens, name))
      expect(
        epDefault,
        `EP 默认 ${name} 应与主题值不同，否则本用例无意义（EP 默认取自真实 base.css :root 块）`,
      ).not.toBe(themeValue)
      expect(
        normalizeColor(computedToken(name)),
        `${name} 的运行时计算值应等于 EP 默认值 ${epDefault}（插件样式排在宿主样式之后时，旧加载顺序确实会污染宿主 token）`,
      ).toBe(epDefault)
      expect(
        normalizeColor(computedToken(name)),
        `${name} 被插件产物顶回 EP 默认值后不得再等于宿主主题值 ${themeValue}（证明旧顺序确有污染）`,
      ).not.toBe(themeValue)
    }
  })
})
