/**
 * 智能体助手加载器的「样式注入顺序」守卫（2026-12-13 同族入口修复）。
 *
 * 缺陷机制（与 themes/workshop-forge.contrast.test.ts 同一类）：
 *   插件产物必然携带 Element Plus 默认 `:root` token 块（EP 每个组件样式都先
 *   import `base/style/css.mjs` → `theme-chalk/base.css`），它与宿主主题的 `:root`
 *   同为 (0,1,0) 特异性 —— 谁后加载谁胜。插件样式若被追加在 `<head>` 末尾
 *   （污染位），宿主浅色主题 token 会被整体顶回 EP 默认值。
 *
 * 为什么这条要单独守：助手入口 `loadAgentAssistant` 与整页 loader **共用同一个
 * `data-plugin-style` 键**，但它过去自己 `document.head.appendChild(link)` ——
 * 于是「纯助手场景」（用户从不打开该插件整页）仍处污染位。
 * 修法：改走 `pluginViewLoader.injectPluginStyles`（`insertBefore` 锚点），
 * 键名 / 去重 / 卸载语义保持不变。
 *
 * 本组用例只验「注入位置 + 去重 + URL」，不碰真实产物加载：
 * 动态 `import()` 的运行期 URL 在 jsdom 下必然加载失败，用例断言的是
 * **失败之前**已经发生的样式注入（注入在 import 之前）。
 */

import { beforeEach, describe, expect, it } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { loadAgentAssistant } from '@/shared/agent-assistant/loadAgentAssistant'
import { usePluginManifestStore } from '@/stores/pluginManifest'
import type { PluginFrontendManifest } from '@/types/plugin'

const AI_AGENT_MANIFEST: PluginFrontendManifest = {
  id: 'ai-agent',
  name: '智能体',
  version: '1.0.0',
  webVersion: 'webhash123',
  frontend: { views: ['AgentAssistant'], entry: 'frontend/index.js' },
  isEnabled: true,
}

/** 宿主样式节点：dev 态是 `<style>`，生产态是打包后的 `<link rel="stylesheet">`。 */
function addHostStyle(as: 'style' | 'link' = 'style'): HTMLElement {
  if (as === 'style') {
    const el = document.createElement('style')
    el.textContent = ':root{--el-bg-color-page:#F4EEDF;--el-color-primary:#B45309;}'
    document.head.appendChild(el)
    return el
  }
  const el = document.createElement('link')
  el.rel = 'stylesheet'
  el.href = '/assets/index-host.css'
  document.head.appendChild(el)
  return el
}

/** 助手入口的样式节点（与整页 loader 共用同一 `data-plugin-style` 键）。 */
function assistantStyleLink(key = `ai-agent@${AI_AGENT_MANIFEST.webVersion}`): HTMLLinkElement {
  const el = document.querySelector(`link[data-plugin-style="${key}"]`)
  if (!el) throw new Error(`未找到助手样式节点：${key}`)
  return el as HTMLLinkElement
}

/**
 * 触发助手 loader。
 *
 * loader 末尾的运行期 `import()` 在 jsdom 下必然失败（产物 URL 不存在），
 * 这里吞掉那个失败——用例关心的是**它之前**已经完成的样式注入。
 */
async function runAssistantLoader(): Promise<void> {
  const comp = loadAgentAssistant() as unknown as { __asyncLoader: () => Promise<unknown> }
  await comp.__asyncLoader().catch(() => undefined)
}

describe('智能体助手加载器的样式注入位置', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    document.head.replaceChildren()
    const store = usePluginManifestStore()
    store.manifest = [AI_AGENT_MANIFEST]
    store.loaded = true
  })

  it('助手样式排在宿主样式之前（dev 态 <style> 宿主样式）—— 不是 head 末尾的污染位', async () => {
    const host = addHostStyle('style')

    await runAssistantLoader()

    const link = assistantStyleLink()
    const order = [...document.head.children]
    expect(order.indexOf(link)).toBeLessThan(order.indexOf(host))
  })

  it('助手样式排在宿主样式之前（生产态 <link> 宿主样式）', async () => {
    const host = addHostStyle('link')

    await runAssistantLoader()

    const link = assistantStyleLink()
    const order = [...document.head.children]
    expect(order.indexOf(link)).toBeLessThan(order.indexOf(host))
  })

  it('宿主尚无任何样式节点时回退到 head 最前（样式不丢）', async () => {
    await runAssistantLoader()

    expect(document.head.firstElementChild).toBe(assistantStyleLink())
  })

  it('样式 URL 与版本缓存标识不变（style.css?v={webVersion}）', async () => {
    await runAssistantLoader()

    expect(assistantStyleLink().getAttribute('href')).toBe(
      '/plugins/ai-agent/frontend/style.css?v=webhash123'
    )
  })

  it('重复加载助手不重复插入样式节点（去重语义不变）', async () => {
    await runAssistantLoader()
    await runAssistantLoader()

    expect(document.querySelectorAll('link[data-plugin-style]')).toHaveLength(1)
  })

  it('已被别处插入在污染位（head 末尾）的同键节点会被挪回宿主样式之前', async () => {
    const host = addHostStyle('style')

    // 模拟「整页 loader 之外的旧路径」把样式追加在 head 末尾
    const stale = document.createElement('link')
    stale.rel = 'stylesheet'
    stale.href = '/plugins/ai-agent/frontend/style.css?v=webhash123'
    stale.setAttribute('data-plugin-style', `ai-agent@${AI_AGENT_MANIFEST.webVersion}`)
    document.head.appendChild(stale)

    await runAssistantLoader()

    expect(document.querySelectorAll('link[data-plugin-style]')).toHaveLength(1)
    const order = [...document.head.children]
    expect(order.indexOf(assistantStyleLink())).toBeLessThan(order.indexOf(host))
  })
})
