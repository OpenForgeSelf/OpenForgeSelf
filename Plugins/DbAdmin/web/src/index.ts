/**
 * 数据库管理（db-admin）插件界面入口（specs/010-plugin-frontend-runtime）。
 *
 * - 产物为 ESM，入口固定 web/dist/index.js。
 * - 导出名须与 plugin.json 的 frontend.views[0] 一致（DbAdminView）。
 * - vue / element-plus 等为 external，运行时经宿主 import map 解析到同一份实例。
 *
 * Element Plus 组件须在各 SFC 中显式 `import { ElXxx } from 'element-plus'`，
 * 并在此按需引入各组件的 style/css（仅限宿主 exposeSharedDeps 已暴露的符号）。
 */
import DbAdminView from './DbAdminView.vue'

import 'element-plus/es/components/button/style/css'
import 'element-plus/es/components/dialog/style/css'
import 'element-plus/es/components/overlay/style/css'
import 'element-plus/es/components/input/style/css'
import 'element-plus/es/components/input-number/style/css'
import 'element-plus/es/components/select/style/css'
import 'element-plus/es/components/option/style/css'
import 'element-plus/es/components/drawer/style/css'
import 'element-plus/es/components/message/style/css'
import 'element-plus/es/components/message-box/style/css'

export { DbAdminView }
export default DbAdminView