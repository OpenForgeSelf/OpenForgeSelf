import { defineAsyncComponent, defineComponent, h, type Component } from 'vue'
import { usePluginManifestStore } from '@/stores/pluginManifest'
import { buildPluginAssetUrl, injectPluginStyles } from '@/utils/pluginViewLoader'

/**
 * 加载智能体插件导出的 AgentAssistant。
 * 不用 loadPluginView 的默认缓存键（不含 exportName），避免和整页 AiAgentView 撞缓存。
 *
 * 样式注入（2026-12-13 同族入口修复）：改走 `pluginViewLoader.injectPluginStyles`。
 *
 * 旧实现在这里 `document.head.appendChild(link)`，把插件样式追加在 `<head>` **末尾**——
 * 那是**污染位**：插件产物必然携带 Element Plus 默认 `:root` token 块（EP 每个组件样式都先
 * import `base/style/css.mjs` → `theme-chalk/base.css`），它与宿主主题的 `:root` 同为
 * (0,1,0) 特异性 ⇒ 后加载者胜 ⇒ 宿主浅色主题 token 被整体顶回 EP 默认值。
 * 纯助手场景（用户从不打开该插件整页）同样受这条顺序契约约束，不能例外。
 *
 * `injectPluginStyles` 的锚点逻辑（`pluginViewLoader.findHostStyleAnchor`）：扫描
 * `document.head.children`，跳过带 `data-plugin-style` 标记的节点，取**第一个**宿主样式节点
 * （`<style>` 或 `<link rel~="stylesheet">`）作为锚点，用 `head.insertBefore(link, anchor)`
 * 把插件样式插到宿主样式**之前** ⇒ 宿主主题永远后加载、永远胜出；宿主尚无样式节点时
 * 回退 `head.prepend(link)`。已存在的同键节点会被 `ensureBeforeHostStyles` 挪回该位置。
 *
 * 键名 / 去重 / 卸载语义与旧实现**完全一致**：同一个 `data-plugin-style` 标记
 * （`{插件id}@{版本}`）、同一份 `style.css?v={版本}` URL、卸载仍由 `clearPluginViewCache`
 * 按该标记移除。
 */
export function loadAgentAssistant(): Component {
  return defineAsyncComponent({
    loader: async () => {
      const store = usePluginManifestStore()
      if (!store.loaded) await store.loadManifest()
      const plugin = store.manifest.find((m) => m.id === 'ai-agent')
      const entry = plugin?.frontend?.entry
      if (!plugin || !entry) throw new Error('未找到智能体插件界面入口')
      const assetVersion = plugin.webVersion ?? plugin.version ?? ''
      const entryUrl = buildPluginAssetUrl(plugin.id, entry, assetVersion)
      // 样式与整页共用同一份 CSS；缓存键带导出名称，避免和 loadPluginView 撞上 AiAgentView
      const key = `${plugin.id}@${assetVersion}`
      // 注入位置受「插件样式排在宿主样式之前」的顺序契约约束（不再是 head 末尾的污染位）
      injectPluginStyles(entryUrl, key, assetVersion)
      const mod = (await import(/* @vite-ignore */ entryUrl)) as Record<string, unknown>
      const resolved = mod.AgentAssistant ?? mod.default
      if (!resolved) throw new Error('智能体插件未导出 AgentAssistant')
      return resolved as Component
    },
    loadingComponent: defineComponent({
      setup: () => () => h('div', { class: 'plugin-view-state' }, '正在加载助手…'),
    }),
  })
}
