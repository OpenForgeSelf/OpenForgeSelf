/**
 * 插件样式注入的「顺序契约」单测（S3 加载层修法 · 2026-12-13）。
 *
 * 缺陷机制（已钉死）：
 *   插件产物必然携带 Element Plus 默认 `:root` token 块（EP 每个组件样式都先
 *   import `base/style/css.mjs` → `theme-chalk/base.css`），它与宿主主题的 `:root`
 *   同为 (0,1,0) 特异性 —— 谁后加载谁胜。旧实现 `document.head.appendChild(link)`
 *   把插件样式追加在宿主样式**之后** ⇒ 宿主浅色主题 token 被整体顶回 EP 默认值。
 *
 * 本组用例锁死三条语义：
 *   ① 位置：插件样式排在宿主样式**之前**（宿主主题永远后加载、永远胜出）；
 *   ② 去重：同一「插件 id + 版本」重复注入不重复插入，且不替换既有节点；
 *   ③ 卸载：按 `data-plugin-style` 标记移除插件样式，不误伤宿主样式。
 *
 * ⚠️ jsdom 的已知边界（与 themes/workshop-forge.contrast.test.ts 同）：
 *   jsdom **不实现特异性**，只按「文档顺序后者胜」处理。因此本组用例覆盖的是
 *   「文档顺序」这一条机制（也正是本次缺陷的机制）；「`html.dark` 特异性更高
 *   所以暗色免疫」需真实浏览器验证（已用 Playwright 实测，见交付记录）。
 *
 * 文件名用 .test.ts 而非 .spec.ts：vitest 配置排除了 spec.ts 后缀（那是 Playwright e2e 的约定）。
 */

import { describe, expect, it, beforeEach } from 'vitest'
import { readFileSync, existsSync } from 'node:fs'
import path from 'node:path'
import { clearPluginViewCache, injectPluginStyles } from '@/utils/pluginViewLoader'

/** 宿主主题的浅色 token（取自 src/styles/themes/workshop-forge.css）。 */
const HOST_THEME_CSS = ':root{--el-bg-color-page:#F4EEDF;--el-color-primary:#B45309;--el-color-error:#C0392B;}'

/** 宿主样式节点：既可模拟 <style>（dev 态），也可模拟 <link>（生产态打包产物）。 */
function addHostStyle(css: string, as: 'style' | 'link' = 'style'): HTMLElement {
  if (as === 'style') {
    const el = document.createElement('style')
    el.textContent = css
    document.head.appendChild(el)
    return el
  }
  const el = document.createElement('link')
  el.rel = 'stylesheet'
  el.href = '/assets/index-host.css'
  document.head.appendChild(el)
  return el
}

/** 读取指定键的插件样式节点。 */
function pluginLink(key: string): HTMLLinkElement {
  const el = document.querySelector(`link[data-plugin-style="${key}"]`)
  if (!el) throw new Error(`未找到插件样式节点：${key}`)
  return el as HTMLLinkElement
}

/**
 * 让 jsdom 的层叠顺序与浏览器一致。
 *
 * jsdom 的 `document.styleSheets` 按**样式节点的插入顺序**排列，而真实浏览器
 * 按**DOM 位置**决定层叠顺序（`getComputedStyle` 的级联取 DOM 顺序后者胜）。
 * 本组用例把 `<style>` 节点按其当前 DOM 顺序重新插入一次，令两者对齐；
 * 插件样式节点是 `<link>`（jsdom 不加载它、无对应样式表），不参与此重排。
 */
function normalizeStyleSheetOrder(): void {
  const styles = [...document.head.querySelectorAll('style')]
  for (const s of styles) s.remove()
  for (const s of styles) document.head.appendChild(s)
}

/** 切出 CSS 里**第一个完整的** `:root` 块正文（不做任何长度截断）。 */
function extractFirstRootBlock(source: string): string {
  const match = /(?:^|[^a-zA-Z0-9_-]):root\s*\{/.exec(source)
  if (!match) throw new Error('EP base.css 缺少 :root 块（解析失败即红灯）')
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

describe('插件样式注入顺序（S3 加载层）', () => {
  beforeEach(() => {
    clearPluginViewCache()
    document.head.replaceChildren()
  })

  it('① 插件样式排在宿主样式之前（不是 head 末尾）—— dev 态 <style> 宿主样式', () => {
    const host = addHostStyle(HOST_THEME_CSS)

    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    const link = pluginLink('sems@1.0.0')
    const order = [...document.head.children]
    expect(order.indexOf(link)).toBeLessThan(order.indexOf(host))
  })

  it('① 插件样式排在宿主样式之前 —— 生产态 <link> 宿主样式（打包成单个 CSS）', () => {
    const host = addHostStyle('', 'link')

    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    const link = pluginLink('sems@1.0.0')
    const order = [...document.head.children]
    expect(order.indexOf(link)).toBeLessThan(order.indexOf(host))
  })

  it('① 宿主尚无任何样式节点时回退到 head 最前（不丢样式）', () => {
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    const link = pluginLink('sems@1.0.0')
    expect(document.head.firstElementChild).toBe(link)
  })

  it('① 插件样式不会被排在其它插件样式之后（多插件并存时彼此独立）', () => {
    const host = addHostStyle(HOST_THEME_CSS)

    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    injectPluginStyles('/plugins/ai-agent/web/dist/index.js', 'ai-agent@2.0.0', '2.0.0')

    const order = [...document.head.children]
    const hostIndex = order.indexOf(host)
    for (const key of ['sems@1.0.0', 'ai-agent@2.0.0']) {
      expect(order.indexOf(pluginLink(key))).toBeLessThan(hostIndex)
    }
  })

  it('② 重复注入同一「插件 id + 版本」不重复插入（去重语义不变）', () => {
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    expect(document.querySelectorAll('link[data-plugin-style="sems@1.0.0"]')).toHaveLength(1)
  })

  it('② 重复注入不替换既有节点（样式表不被重新应用）', () => {
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    const first = pluginLink('sems@1.0.0')

    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    expect(pluginLink('sems@1.0.0')).toBe(first)
  })

  it('② 已被别处插入在污染位（head 末尾）的同键节点会被挪回宿主样式之前，且不新增节点', () => {
    const host = addHostStyle(HOST_THEME_CSS)

    // 模拟「智能体助手 loader」先到、把样式追加在 head 末尾的污染位
    const stale = document.createElement('link')
    stale.rel = 'stylesheet'
    stale.href = '/plugins/ai-agent/web/dist/style.css?v=2.0.0'
    stale.setAttribute('data-plugin-style', 'ai-agent@2.0.0')
    document.head.appendChild(stale)

    injectPluginStyles('/plugins/ai-agent/web/dist/index.js', 'ai-agent@2.0.0', '2.0.0')

    expect(document.querySelectorAll('link[data-plugin-style="ai-agent@2.0.0"]')).toHaveLength(1)
    const order = [...document.head.children]
    expect(order.indexOf(pluginLink('ai-agent@2.0.0'))).toBeLessThan(order.indexOf(host))
  })

  it('③ 版本缓存标识 ?v= 保持不变（注入的 href 携带版本指纹）', () => {
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')

    expect(pluginLink('sems@1.0.0').getAttribute('href')).toBe(
      '/plugins/sems/web/dist/style.css?v=1.0.0'
    )
  })

  it('③ 无版本时样式 URL 不带查询串', () => {
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0')

    expect(pluginLink('sems@1.0.0').getAttribute('href')).toBe('/plugins/sems/web/dist/style.css')
  })

  it('③ 卸载按 data-plugin-style 标记移除插件样式，且不误伤宿主样式', () => {
    const host = addHostStyle(HOST_THEME_CSS)
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    injectPluginStyles('/plugins/ai-agent/web/dist/index.js', 'ai-agent@2.0.0', '2.0.0')

    clearPluginViewCache()

    expect(document.querySelectorAll('link[data-plugin-style]')).toHaveLength(0)
    expect(document.head.contains(host)).toBe(true)
  })
})

describe('宿主主题 token 的运行时层叠（文档顺序即唯一变量）', () => {
  beforeEach(() => {
    clearPluginViewCache()
    document.head.replaceChildren()
  })

  it('插件样式排在宿主样式之前时，宿主主题 token 胜出（不被 EP 默认顶回）', () => {
    const host = addHostStyle(HOST_THEME_CSS)

    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    const link = pluginLink('sems@1.0.0')

    // jsdom 不加载 <link>，故把「插件产物里的 EP 默认 :root 块」以 <style> 形式
    // 插到与插件 link 相同的位置（紧随其后），模拟真实产物内容参与层叠。
    const epStyle = document.createElement('style')
    epStyle.textContent = ':root{--el-bg-color-page:#f2f3f5;--el-color-primary:#409eff;--el-color-error:#f56c6c;}'
    link.after(epStyle)
    normalizeStyleSheetOrder()

    const cs = getComputedStyle(document.documentElement)
    expect(cs.getPropertyValue('--el-bg-color-page').trim().toLowerCase()).toBe('#f4eedf')
    expect(cs.getPropertyValue('--el-color-primary').trim().toLowerCase()).toBe('#b45309')
    expect(cs.getPropertyValue('--el-color-error').trim().toLowerCase()).toBe('#c0392b')
  })

  it('自证：插件样式排在宿主样式之后时，宿主 token 被顶回（证明顺序是唯一变量）', () => {
    addHostStyle(HOST_THEME_CSS)
    const epStyle = document.createElement('style')
    epStyle.textContent = ':root{--el-bg-color-page:#f2f3f5;--el-color-primary:#409eff;}'
    document.head.appendChild(epStyle)

    const cs = getComputedStyle(document.documentElement)
    expect(cs.getPropertyValue('--el-bg-color-page').trim().toLowerCase()).toBe('#f2f3f5')
    expect(cs.getPropertyValue('--el-color-primary').trim().toLowerCase()).toBe('#409eff')
  })

  it('真实 EP base.css 的 :root 块也压不过宿主主题（用产物里的真实污染源验证）', () => {
    const epBaseCssPath = [
      path.resolve(process.cwd(), 'node_modules/element-plus/theme-chalk/base.css'),
      path.resolve(process.cwd(), 'ForgeSelf.Web/node_modules/element-plus/theme-chalk/base.css'),
    ].find((candidate) => existsSync(candidate))
    if (!epBaseCssPath) {
      throw new Error('未找到 element-plus/theme-chalk/base.css（先 pnpm -C ForgeSelf.Web install）')
    }
    const epRootBlock = extractFirstRootBlock(readFileSync(epBaseCssPath, 'utf8'))
    if (epRootBlock.length < 1200) {
      throw new Error(`EP :root 块长度异常（${epRootBlock.length} 字符）——提取逻辑疑似被截断`)
    }

    const host = addHostStyle(HOST_THEME_CSS)
    injectPluginStyles('/plugins/sems/web/dist/index.js', 'sems@1.0.0', '1.0.0')
    const link = pluginLink('sems@1.0.0')

    const epStyle = document.createElement('style')
    epStyle.textContent = `:root{${epRootBlock}}`
    link.after(epStyle)
    normalizeStyleSheetOrder()

    const cs = getComputedStyle(document.documentElement)
    expect(cs.getPropertyValue('--el-bg-color-page').trim().toLowerCase()).toBe('#f4eedf')
    expect(cs.getPropertyValue('--el-color-primary').trim().toLowerCase()).toBe('#b45309')
    // 宿主主题未接管的 token 仍取插件产物里的 EP 默认值（未被误清）
    expect(cs.getPropertyValue('--el-color-danger').trim().toLowerCase()).toBe('#f56c6c')
    expect(document.head.contains(host)).toBe(true)
  })
})
