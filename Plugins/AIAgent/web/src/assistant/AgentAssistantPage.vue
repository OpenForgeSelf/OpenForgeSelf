<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import AgentAssistant from './AgentAssistant.vue'
import { PAGE_TOOL_SCOPE, agentFocusFromQuery, agentRouteQuery } from './session.logic'
import type { AgentAssistantLayout } from './types'

const route = useRoute()
const router = useRouter()
const layout = computed<AgentAssistantLayout>(() =>
  route.query.layout === 'panel' ? 'panel' : 'page'
)
const focus = computed(() => agentFocusFromQuery(route.query as Record<string, unknown>))

// AC6 路由写回：活动会话变化 → router.replace 保留既有 query 覆盖 id（不进历史栈）。
function writeBackSession(id: string | null) {
  const current = focus.value.sessionId
  if (id === current) return
  void router.replace({ query: agentRouteQuery(route.query as Record<string, unknown>, id) })
}
</script>

<template>
  <AgentAssistant
    :layout="layout"
    :context="{ pluginId: 'ai-agent' }"
    :tool-scope="PAGE_TOOL_SCOPE"
    :initial-session="focus.sessionId"
    :initial-plan-id="focus.planId"
    :default-agent-name="focus.agent || undefined"
    @session-changed="writeBackSession"
  />
</template>
