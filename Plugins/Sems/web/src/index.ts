/**
 * sems 插件界面入口。
 * 产物为 ESM，入口固定 `web/dist/index.js`；导出名与 plugin.json 的
 * `Frontend.Views[0]`（SemsView）一致，宿主加载器按该名字取组件。
 * vue / element-plus 等为 external，经宿主 import map 解析到宿主同一份实例。
 *
 * Element Plus 组件须在各 SFC 中显式 `import { ElXxx } from 'element-plus'`，
 * 并在此按需引入各组件的 style/css（仅限宿主 exposeSharedDeps 已暴露的符号）。
 *
 * v1.3.0：SemsView 改为「项目工作台 + 经典视图」双模式入口；
 * 原界面另存为 LegacySemsView 并继续导出，便于宿主或外部按需直接引用。
 */
import { createApp, h } from 'vue'
import SemsView from './SemsView.vue'
import LegacySemsView from './LegacySemsView.vue'
import WorkbenchView from './workbench/WorkbenchView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/checkbox/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/message/style/css'
import 'element-plus/es/components/message-box/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/select/style/css'

export { SemsView, LegacySemsView, WorkbenchView }
export default SemsView

/**
 * 独立预览挂载（仅本地开发调试用，宿主加载时不会调用）。
 */
if (typeof document !== 'undefined' && document.getElementById('sems-preview')) {
  createApp({ render: () => h(SemsView) }).mount('#sems-preview')
}