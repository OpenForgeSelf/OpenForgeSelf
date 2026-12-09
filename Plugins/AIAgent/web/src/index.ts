/**
 * AIAgent 插件界面入口。
 *
 * - 2026-12-08 主视图切换：`/ai-agent` 默认挂载新版助手页 `AgentAssistantPage`（与智能终端侧栏同款），
 *   与 plugin.json frontend.views[0] 一致；旧三栏工作台 `AiAgentView` 仍导出，经 `?view=classic` 深链可达。
 * - `AgentAssistant` 供嵌入（智能终端侧栏）；`AgentAssistantPage` 为主视图 + 深链（?id=/?planId= 等）。
 *
 * 不在此引 element-plus 组件样式：宿主已全局加载；插件再引会盖掉主题令牌（见历史 tail 智能终端配色回退）。
 */

import { createApp, h } from 'vue'
import AgentAssistant from './assistant/AgentAssistant.vue'
import AgentAssistantPage from './assistant/AgentAssistantPage.vue'
import AiAgentViewComponent from './AiAgentView.vue'

export { AgentAssistant, AgentAssistantPage }
export const AiAgentView = AiAgentViewComponent
// 默认导出对齐主视图：宿主按 views[0] 取具名导出，default 兜底同样给新版助手页。
export default AgentAssistantPage

if (typeof document !== 'undefined' && document.getElementById('aiagent-preview')) {
  createApp({ render: () => h(AiAgentViewComponent) }).mount('#aiagent-preview')
}
