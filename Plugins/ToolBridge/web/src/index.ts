/**
 * ToolBridge 插件界面入口（契约同 Plugins/QuickLinks/web/src/index.ts）：
 * - 产物 ESM，入口固定 web/dist/index.js；
 * - 导出名必须等于 plugin.json 的 views[0]（ToolBridgeView），宿主取不到时回退 default。
 */

import ToolBridgeView from './ToolBridgeView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/checkbox/style/css'
import 'element-plus/es/components/tag/style/css'
import 'element-plus/es/components/radio/style/css'
import 'element-plus/es/components/radio-group/style/css'

export { ToolBridgeView }
export default ToolBridgeView
