/**
 * todo-tracker 插件界面入口（契约：spec 010 插件界面远程加载）。
 *
 * - 产物为 ESM，入口固定 `web/dist/index.js`；
 * - 导出名必须等于 plugin.json 的 `frontend.views[0]`（TodoView），宿主加载器按该名取组件；
 * - vue / vue-router / pinia / element-plus 在 vite.config.ts 声明为 external，
 *   运行时经宿主 import map 解析到同一份实例。
 * - 模板中的 EP 组件须在各 SFC 中显式从 element-plus 导入 ElXxx，
 *   并在本入口按需引入各组件的 style/css（仅限宿主 exposeSharedDeps 已暴露的符号）。
 */
import { createApp, h } from 'vue'
import './styles/tailwind.css'
import TodoView from './TodoView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/select/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/checkbox/style/css'
import 'element-plus/es/components/message/style/css'
import 'element-plus/es/components/message-box/style/css'

export { TodoView }
export default TodoView

/** 独立预览挂载（本地调试用；宿主远程加载只走上面的具名导出，不会调用这里）。 */
if (typeof document !== 'undefined' && document.getElementById('todo-tracker-preview')) {
  createApp({ render: () => h(TodoView) }).mount('#todo-tracker-preview')
}