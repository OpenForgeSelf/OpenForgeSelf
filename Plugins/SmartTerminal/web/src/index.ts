/**
 * 智能终端（smart-terminal）插件界面入口（specs/010-plugin-frontend-runtime）。
 *
 * - 产物为 ESM，入口固定 web/dist/index.js。
 * - 导出名须与 plugin.json 的 frontend.views[0] 一致（SmartTerminalView）。
 * - vue / element-plus 等为 external，运行时经宿主 import map 解析到同一份实例。
 */
import SmartTerminalView from './SmartTerminalView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/dialog/style/css'
import 'element-plus/es/components/overlay/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/input-number/style/css'
import 'element-plus/es/components/select/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/message/style/css'

export { SmartTerminalView }
export default SmartTerminalView