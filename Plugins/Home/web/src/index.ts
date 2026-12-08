/**
 * 首页（Home）插件界面入口。
 *
 * 约定（契约见 specs/010-plugin-frontend-runtime/contracts/frontend-contributes.md）：
 * - 产物为 ESM，入口固定 `web/dist/index.js`。
 * - 导出名必须与 plugin.json 中 `frontend.views[0]` 一致（当前为 `HomeView`），
 *   宿主加载器按该名字取组件；取不到时回退到 default 导出。
 * - vue / element-plus 等为外部依赖，经宿主页面的 import map 解析到宿主同一份实例。
 *
 * Element Plus 组件须在各 SFC 中显式 `import { ElXxx } from 'element-plus'`，
 * 并在此按需引入对应 `element-plus/es/components/<x>/style/css`（仅限宿主 exposeSharedDeps 已暴露的符号）。
 */

import { createApp, h } from 'vue'
import './styles/tailwind.css'
import HomeView from './HomeView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/dialog/style/css'
import 'element-plus/es/components/overlay/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/date-picker/style/css'

export { HomeView }
export default HomeView

/**
 * 独立预览挂载（仅用于本地开发调试，宿主加载时不会调用）。
 * 直接以静态方式打开 dist/index.html 时可看到界面；宿主远程加载走上面的具名导出。
 */
if (typeof document !== 'undefined' && document.getElementById('home-preview')) {
  createApp({ render: () => h(HomeView) }).mount('#home-preview')
}