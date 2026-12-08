/**
 * Agent 中枢插件界面入口。
 *
 * 约定（契约见 specs/010-plugin-frontend-runtime/contracts/frontend-contributes.md）：
 * - 产物为 ESM，入口固定 `web/dist/index.js`。
 * - 导出名必须与 plugin.json 中 `Frontend.Views[0]` 一致（`AgentHubView`），
 *   宿主加载器按该名字取组件；取不到时回退 default 导出。
 * - vue / element-plus 等为外部依赖，经宿主页面的 import map 解析到宿主同一份实例。
 */
import { createApp, h } from 'vue'
import AgentHubView from './AgentHubView.vue'

// Element Plus 界面组件样式（组件经 import map 从宿主共享桥取同一份实例，样式由插件自备）
import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/dialog/style/css'
import 'element-plus/es/components/overlay/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/input-number/style/css'
import 'element-plus/es/components/select/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/checkbox/style/css'
import 'element-plus/es/components/checkbox-group/style/css'
import 'element-plus/es/components/message/style/css'
import 'element-plus/es/components/message-box/style/css'

export { AgentHubView }
export default AgentHubView

/**
 * 独立预览挂载（仅本地调试；宿主远程加载走上面的具名导出）。
 */
if (typeof document !== 'undefined' && document.getElementById('agent-hub-preview')) {
  createApp({ render: () => h(AgentHubView) }).mount('#agent-hub-preview')
}