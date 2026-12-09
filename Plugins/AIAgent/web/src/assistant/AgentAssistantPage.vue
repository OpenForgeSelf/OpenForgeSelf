<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import AgentAssistant from './AgentAssistant.vue'
import { PAGE_TOOL_SCOPE, agentFocusFromQuery, agentRouteQuery } from './session.logic'
import type { AgentAssistantLayout } from './types'
// 2026-12-08 主视图切换：/ai-agent 默认即本页（新版助手，与智能终端侧栏同款）；
// 旧三栏工作台经 ?view=classic 保留（归档/Agent 管理等能力尚未全部迁入，退役另批）。
import AiAgentView from '../AiAgentView.vue'

const route = useRoute()
const router = useRouter()
const layout = computed<AgentAssistantLayout>(() =>
  route.query.layout === 'panel' ? 'panel' : 'page'
)
const focus = computed(() => agentFocusFromQuery(route.query as Record<string, unknown>))
// 旧三栏入口：?view=classic（主视图已是新版助手，classic 仅作过渡深链）
const classic = computed(() => route.query.view === 'classic')

// AC6 路由写回：活动会话变化 → router.replace 保留既有 query 覆盖 id（不进历史栈）。
function writeBackSession(id: string | null) {
  const current = focus.value.sessionId
  if (id === current) return
  void router.replace({ query: agentRouteQuery(route.query as Record<string, unknown>, id) })
}
</script>

<template>
  <AiAgentView v-if="classic" />
  <AgentAssistant
    v-else
    :layout="layout"
    :context="{ pluginId: 'ai-agent' }"
    :tool-scope="PAGE_TOOL_SCOPE"
    :initial-session="focus.sessionId"
    :initial-plan-id="focus.planId"
    :default-agent-name="focus.agent || undefined"
    @session-changed="writeBackSession"
  />
</template>
