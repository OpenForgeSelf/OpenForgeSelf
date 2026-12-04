/**
 * AIAgent 插件界面入口。
 *
 * 新聊天页为 assistant/ 下的全新实现，不再导出或挂载既有聊天页视图。
 * 导出名 AiAgentView 仍与 plugin.json frontend.views[0] 一致。
 * 另导出 AgentAssistant，供宿主 loadAgentAssistant() 嵌入右侧助手面板。
 */

import { createApp, h } from 'vue'
import AgentAssistant from './assistant/AgentAssistant.vue'
import AgentAssistantPage from './assistant/AgentAssistantPage.vue'
// 不在这里引 element-plus 组件样式：宿主已按「EP 基础变量 → 主题覆盖 → Tailwind」的顺序
// 全局加载 Element Plus 样式（ForgeSelf.Web/src/main.ts:16-33）。插件产物 style.css 由宿主
// 加载器在访问页面之后注入 <link>，若本入口再引 `element-plus/es/.../style/css`，其自带的
// :root{--el-color-primary:#409eff;--el-bg-color:#fff;…} 会盖掉宿主主题令牌，
// 实测后果是「智能终端侧栏一开助手，整站配色退回 EP 默认蓝白」。
// 组件样式一律复用宿主同一份 EP 实例（import map → __FORGE_SHARED__），插件只写自己的 .aa-* 规则。

export { AgentAssistant }
export const AiAgentView = AgentAssistantPage
export default AgentAssistantPage

if (typeof document !== 'undefined' && document.getElementById('aiagent-preview')) {
  createApp({ render: () => h(AgentAssistantPage) }).mount('#aiagent-preview')
}
