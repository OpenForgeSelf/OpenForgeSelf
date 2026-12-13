/**
 * 插件界面远程加载器（specs/010-plugin-frontend-runtime）。
 *
 * 职责：按插件清单声明的界面入口，在**运行期**动态加载插件目录下的界面资源，
 * 并把它包装成 Vue 异步组件，使「加载中 / 加载成功 / 加载失败」三态可在路由层表达。
 *
 * 关键点：
 * - 使用运行期 URL 的动态 `import()`，并加 `@vite-ignore` 阻止构建器把它当作
 *   主包内的静态依赖（否则会被静态分析并打包进宿主产物，失去远程加载意义）。
 * - 共享依赖（vue / vue-router / pinia / element-plus）由 index.html 的 import map
 *   解析到宿主实例，插件产物不携带副本，从而避免 Vue 双实例（FR-005）。
 * - 缓存键 = 插件 id + 版本：版本提升即键变化，重新加载，刷新即生效（FR-008）。
 * - 加载失败不抛出到全局，而是渲染错误占位界面，隔离在单条路由内（FR-007 / FR-009）。
 * - **样式顺序契约**：插件样式一律排在宿主样式**之前**。插件产物必然携带
 *   Element Plus 默认 `:root` token 块（EP 每个组件样式都先 import
 *   `base/style/css.mjs` → `theme-chalk/base.css`），与宿主主题 `:root` 同为
 *   (0,1,0) 特异性 —— 追加在 `<head>` 末尾会把宿主浅色主题 token 整体顶回
 *   EP 默认值。排在宿主样式之前后，宿主主题永远后加载、永远胜出。
 */

import { defineAsyncComponent, defineComponent, h, type Component } from 'vue'

/** 插件界面加载选项。 */
export interface LoadPluginViewOptions {
  /** 插件标识（kebab-case，如 ai-agent）。 */
  pluginId: string
  /** 插件显示名称（用于错误提示）。 */
  pluginName?: string
  /** 插件版本，参与缓存键与资源 URL 的缓存标识。 */
  version: string
  /** 界面资源入口 URL（由 buildPluginAssetUrl 生成）。 */
  entryUrl: string
  /** 插件声明的导出名（views[0]）；缺省时回退到 default 导出。 */
  exportName?: string
  /** 加载超时（毫秒），默认 15 秒。 */
  timeout?: number
}

/** 已解析组件的缓存：键为「插件 id + 版本」。 */
const componentCache = new Map<string, Component>()

/**
 * 生成插件样式资源 URL：`{入口同目录}/style.css?v={版本}`。
 *
 * 与 {@link buildPluginAssetUrl} 一致携带版本缓存标识，确保样式与脚本同步
 * 随内容变化失效（修复旧实现丢弃查询串导致 CSS 始终走 no-cache、与脚本版本脱节的问题）。
 *
 * @param entryUrl 界面入口 URL（可能已含 ?v= 查询）
 * @param version 插件版本/内容指纹；为空时不附加缓存标识
 */
export function buildPluginStyleUrl(entryUrl: string, version?: string): string {
  const base = entryUrl.split('?')[0]
  const styleUrl = base.slice(0, base.lastIndexOf('/') + 1) + 'style.css'
  return version ? `${styleUrl}?v=${encodeURIComponent(version)}` : styleUrl
}

/** 插件样式节点的标记属性：去重与卸载移除的唯一依据。 */
const PLUGIN_STYLE_ATTR = 'data-plugin-style'

/**
 * 文档顺序位掩码：anchor 位于 link 之后（Node.DOCUMENT_POSITION_FOLLOWING）。
 * 用常量而非全局 Node，避免非浏览器环境缺全局。
 */
const DOCUMENT_POSITION_FOLLOWING = 4

/**
 * 查找「宿主样式流」的起点节点。
 *
 * 宿主自己的样式节点 = `<link rel="stylesheet">` 或 `<style>`；
 * 插件自己的样式节点（带 `data-plugin-style` 标记）一律跳过。
 * 取**第一个**宿主样式节点作为锚点 ⇒ 插件样式整体排在宿主样式之前。
 *
 * 为什么取「第一个」而不是「主题那个」：生产态宿主样式被打包成**单个** CSS
 * 文件（主题与 Element Plus 基础样式同处一个文件），运行时不存在独立的
 * 「主题节点」可锚；dev 态 Vite 把每个 CSS 拆成多个 `<style>`，锚到主题文件
 * 会导致 dev 与生产两套顺序语义不一致（验证环境与发布产物对不上）。
 * 「一律排在宿主样式之前」在两种形态下语义相同：宿主样式永远后加载、永远胜出。
 *
 * @returns 锚点节点；宿主尚无任何样式节点时返回 null
 */
function findHostStyleAnchor(): Element | null {
  const head = document.head
  if (!head) return null

  for (const el of Array.from(head.children)) {
    if (el.hasAttribute(PLUGIN_STYLE_ATTR)) continue
    if (el.tagName === 'STYLE') return el
    if (el.tagName === 'LINK') {
      const rel = (el.getAttribute('rel') || '').toLowerCase()
      if (rel.includes('stylesheet')) return el
    }
  }
  return null
}

/**
 * 把插件样式节点放到宿主样式流之前。
 *
 * @param link 待插入的插件样式节点
 */
function insertBeforeHostStyles(link: HTMLElement): void {
  const head = document.head
  if (!head) return

  const anchor = findHostStyleAnchor()
  if (anchor) head.insertBefore(link, anchor)
  else head.prepend(link)
}

/**
 * 已有插件样式节点时，确保它仍排在宿主样式流之前。
 *
 * 必要场景：同一份插件样式可能被两处加载器插入（整页视图 loader 与
 * 智能体助手 loader 共用同一 `data-plugin-style` 键），先到者若把节点
 * 追加在 `<head>` 末尾（污染位），后到者必须把它挪回宿主样式之前，
 * 否则宿主主题 token 仍会被插件产物里的 Element Plus 默认 `:root` 顶回。
 *
 * 位置已正确则**不动**该节点（不触发样式表重新应用）。
 *
 * @param link 已存在的插件样式节点
 */
function ensureBeforeHostStyles(link: Element): void {
  const head = document.head
  if (!head) return

  const anchor = findHostStyleAnchor()
  if (!anchor) {
    if (link.parentNode !== head) head.prepend(link)
    return
  }
  // anchor 已在 link 之后 ⇒ link 排在宿主样式流之前，位置正确
  if (link.compareDocumentPosition(anchor) & DOCUMENT_POSITION_FOLLOWING) return
  head.insertBefore(link, anchor)
}

/**
 * 注入插件界面样式（幂等）。
 *
 * 背景：Vite 的 lib 模式把 CSS 作为**独立产物**输出，产物 JS 不会引用它，
 * 因此宿主必须自行加载。约定产物目录内的样式文件固定名为 `style.css`
 * （由插件侧 vite 配置 `assetFileNames` 保证）。
 *
 * 去重策略：以「插件 id + 版本」为 data 属性标记，重复加载不会重复插入；
 * 插件卸载/版本变化时由调用方按标记移除。
 *
 * 位置策略（2026-12-13 · S3 加载层修法）：插件样式**排在宿主样式之前**。
 * 插件产物必然携带 Element Plus 的默认 `:root` token 块（EP 每个组件样式都
 * 先 import `base/style/css.mjs` → `theme-chalk/base.css`），它与宿主主题的
 * `:root` 同为 (0,1,0) 特异性 —— 谁后加载谁胜。追加在 `<head>` 末尾时，
 * 插件产物会把宿主浅色主题 token 整体顶回 EP 默认值（暖白顶栏 + 冷灰蓝插件区）。
 * 排在宿主样式之前后，宿主主题（含 `html.dark`）永远后加载、永远胜出。
 *
 * @param entryUrl 界面入口 URL，样式取同目录下的 style.css
 * @param cacheKey 插件缓存键（插件 id + 版本）
 * @param version 插件版本/内容指纹，用于样式 URL 的缓存标识（?v=）
 */
export function injectPluginStyles(entryUrl: string, cacheKey: string, version?: string): void {
  const styleUrl = buildPluginStyleUrl(entryUrl, version)
  const selector = `link[${PLUGIN_STYLE_ATTR}="${cacheKey}"]`

  const existing = document.querySelector(selector)
  if (existing) {
    // 去重：已存在则不重复插入；仅在位置不对时把它挪回宿主样式之前。
    ensureBeforeHostStyles(existing)
    return
  }

  const link = document.createElement('link')
  link.rel = 'stylesheet'
  link.href = styleUrl
  link.setAttribute(PLUGIN_STYLE_ATTR, cacheKey)
  insertBeforeHostStyles(link)
}

/**
 * 生成插件界面资源 URL：`/plugins/{插件id}/{入口相对路径}?v={版本}`。
 *
 * 版本作为缓存标识：版本提升即 URL 变化，浏览器自然重新获取，
 * 未提升版本时沿用缓存，避免无谓请求（FR-008）。
 *
 * @param pluginId 插件标识
 * @param entry 清单声明的入口相对路径（如 frontend/index.js）
 * @param version 插件版本；为空时不附加缓存标识
 * @returns 可供浏览器直接请求的资源 URL
 */
export function buildPluginAssetUrl(pluginId: string, entry: string, version?: string): string {
  const normalizedEntry = entry.replace(/^\/+/, '')
  const url = `/plugins/${pluginId}/${normalizedEntry}`
  return version ? `${url}?v=${encodeURIComponent(version)}` : url
}

/** 加载中占位界面。 */
const LoadingView = defineComponent({
  name: 'PluginViewLoading',
  setup() {
    return () =>
      h('div', { class: 'plugin-view-state plugin-view-state--loading' }, [
        h('span', { class: 'plugin-view-state__spinner' }),
        h('span', '正在加载插件界面…'),
      ])
  },
})

/**
 * 加载失败占位界面：展示插件名、资源地址与失败原因，
 * 便于用户与开发者定位问题（FR-007），且不向上传播影响其他路由。
 */
const ErrorView = defineComponent({
  name: 'PluginViewError',
  props: {
    /** 插件显示名称。 */
    pluginLabel: { type: String, required: true },
    /** 资源入口地址。 */
    entryUrl: { type: String, required: true },
    /** 失败原因。 */
    error: { type: null, default: null },
  },
  setup(props) {
    const reason = () => {
      const e = props.error as unknown
      if (e instanceof Error) return e.message
      if (typeof e === 'string' && e.trim()) return e
      return '未知错误'
    }
    return () =>
      h('div', { class: 'plugin-view-state plugin-view-state--error' }, [
        h('h3', '插件界面加载失败'),
        h('p', `插件：${props.pluginLabel}`),
        h('p', `资源：${props.entryUrl}`),
        h('p', `原因：${reason()}`),
      ])
  },
})

/**
 * 远程加载插件界面组件。
 *
 * @param options 加载选项
 * @returns Vue 异步组件（带加载中/失败占位），可直接作为路由 component
 */
export function loadPluginView(options: LoadPluginViewOptions): Component {
  const { pluginId, pluginName, version, entryUrl, exportName, timeout = 15_000 } = options
  const cacheKey = `${pluginId}@${version}`

  const cached = componentCache.get(cacheKey)
  if (cached) return cached

  const component = defineAsyncComponent({
    loader: async (): Promise<Component> => {
      // 产物 JS 不引用自己的 CSS（Vite lib 模式），需宿主按约定注入。
      injectPluginStyles(entryUrl, cacheKey, version)

      // 运行期 URL 动态导入：@vite-ignore 阻止构建器静态分析此依赖。
      const module = (await import(/* @vite-ignore */ entryUrl)) as Record<string, unknown>

      const name = exportName?.trim()
      const resolved = (name ? module[name] : undefined) ?? module.default
      if (!resolved) {
        throw new Error(
          `插件界面入口未导出可用组件：${entryUrl}${name ? `（期望导出名 ${name}）` : ''}`
        )
      }
      return resolved as Component
    },
    loadingComponent: LoadingView,
    errorComponent: defineComponent({
      name: 'PluginViewErrorHost',
      props: { error: { type: null, default: null } },
      setup(props) {
        return () =>
          h(ErrorView, {
            pluginLabel: pluginName ?? pluginId,
            entryUrl,
            error: props.error,
          })
      },
    }),
    delay: 100,
    timeout,
  })

  componentCache.set(cacheKey, component)
  return component
}

/**
 * 清空插件界面缓存。
 * 插件停用、卸载或版本变化时应调用，避免复用过期组件。
 */
export function clearPluginViewCache(): void {
  componentCache.clear()
  // 同步移除插件样式，避免版本变化后新旧样式叠加
  document.querySelectorAll(`link[${PLUGIN_STYLE_ATTR}]`).forEach((el) => el.remove())
}

/** 当前已缓存的插件界面数量（测试与诊断用）。 */
export function getPluginViewCacheSize(): number {
  return componentCache.size
}
