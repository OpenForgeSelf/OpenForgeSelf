/**
 * AIAgent 插件界面入口。
 *
 * - `/ai-agent` 路由仍挂载三栏工作台 `AiAgentView`（SessionPanel / Agent 管理 / 归档等 e2e 与能力对齐）。
 * - `AgentAssistant` / `AgentAssistantPage` 供嵌入（智能终端侧栏）与深链助手页试验；不经由 plugin.json 主视图导出。
 * 导出名 AiAgentView 与 plugin.json frontend.views[0] 一致。
 *
 * 不在此引 element-plus 组件样式：宿主已全局加载；插件再引会盖掉主题令牌（见历史 tail 智能终端配色回退）。
 */

import { createApp, h } from 'vue'
import AgentAssistant from './assistant/AgentAssistant.vue'
import AgentAssistantPage from './assistant/AgentAssistantPage.vue'
import AiAgentViewComponent from './AiAgentView.vue'

export { AgentAssistant, AgentAssistantPage }
export const AiAgentView = AiAgentViewComponent
export default AiAgentViewComponent

if (typeof document !== 'undefined' && document.getElementById('aiagent-preview')) {
  createApp({ render: () => h(AiAgentViewComponent) }).mount('#aiagent-preview')
}
