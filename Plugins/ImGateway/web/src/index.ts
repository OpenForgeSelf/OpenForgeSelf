/**
 * IM 多渠道网关插件界面入口。
 *
 * 契约（specs/010-plugin-frontend-runtime）：
 * - 产物为 ESM，入口固定 web/dist/index.js。
 * - 导出名必须与 plugin.json 中 frontend.views[0] 一致（ImGatewayView），
 *   宿主加载器按该名字取组件；取不到时回退 default 导出。
 * - vue / element-plus 等为外部依赖，经宿主 import map 解析到宿主同一份实例。
 *
 * Element Plus 组件须在各 SFC 中显式 `import { ElXxx } from 'element-plus'`，
 * 并在此按需引入对应 `element-plus/es/components/<x>/style/css`（仅限宿主 exposeSharedDeps 已暴露的符号）。
 */
import { createApp, h } from 'vue'
import ImGatewayView from './ImGatewayView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/dialog/style/css'
import 'element-plus/es/components/overlay/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/input-number/style/css'
import 'element-plus/es/components/select/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/switch/style/css'
import 'element-plus/es/components/tag/style/css'
import 'element-plus/es/components/message/style/css'

export { ImGatewayView }
export default ImGatewayView

/**
 * 独立预览挂载（仅本地调试；宿主远程加载走上面的具名导出）。
 */
if (typeof document !== 'undefined' && document.getElementById('im-gateway-preview')) {
  createApp({ render: () => h(ImGatewayView) }).mount('#im-gateway-preview')
}