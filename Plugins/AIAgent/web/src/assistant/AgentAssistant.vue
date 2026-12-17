<script setup lang="ts">
import { computed, onMounted, watch, ref } from 'vue'
import RunRecordPanel from '../components/RunRecordPanel.vue'
import AgentComposer from './AgentComposer.vue'
import AgentEmptyState from './AgentEmptyState.vue'
import AgentPageHead from './AgentPageHead.vue'
import AgentSessionList from './AgentSessionList.vue'
import AgentThread from './AgentThread.vue'
import AgentWorkspace from './AgentWorkspace.vue'
import './assistant.css'
import type { AgentAssistantLayout, AgentEmbedContext, AgentToolScope, AgentAttachment } from './types'
import { useAgentSession } from './useAgentSession'

const props = withDefaults(
  defineProps<{
    layout?: AgentAssistantLayout
    context?: AgentEmbedContext
    toolScope?: AgentToolScope
    surfaceKey?: string
    initialPanel?: string
    initialSession?: string
    initialPlanId?: string
    /** 藏掉 composer 的智能体下拉（嵌入方固定用一个角色时使用）。 */
    hideAgentPicker?: boolean
    /** 默认智能体名称，如「通用助手」；名单缺失时退回首项。 */
    defaultAgentName?: string
    /** 嵌入侧栏：隐藏角色下拉时一并锁定为该默认智能体。 */
    lockDefaultAgent?: boolean
    /** 宿主上下文说明：随每条消息发给模型，让助手知道自己在驱动宿主的哪个对象。 */
    contextNote?: string
  }>(),
  { layout: 'page' }
)

const emit = defineEmits<{
  insertText: [text: string]
  openPath: [path: string]
  sessionChanged: [id: string | null]
}>()

const session = useAgentSession({
  layout: () => props.layout,
  context: () => props.context ?? { pluginId: 'ai-agent' },
  toolScope: () => props.toolScope,
  surfaceKey: () => props.surfaceKey ?? props.context?.surfaceKey,
  defaultAgentName: () => props.defaultAgentName,
  lockDefaultAgent: () => !!props.lockDefaultAgent,
  contextNote: () => props.contextNote,
})

const rootClass = computed(() => [
  'agent-assistant',
  props.layout === 'panel' ? 'is-panel' : 'is-page',
  props.layout === 'panel' ? `is-${session.panelLayer.value}` : '',
])

function previewPanel() {
  const url = new URL(window.location.href)
  url.searchParams.set('layout', 'panel')
  window.location.assign(url.toString())
}

function addPin(kind: AgentAttachment['kind'], name: string) {
  const id = `${kind}-${Date.now()}`
  session.attachments.value = [...session.attachments.value, { kind, id, name }]
  session.attachOpen.value = false
}

function removePin(id: string) {
  session.attachments.value = session.attachments.value.filter((p) => p.id !== id)
}

async function onRetry() {
  await session.actStuck('retry')
}

const runVisible = ref(false)
const planNumber = computed(() => {
  const n = Number(props.initialPlanId)
  return Number.isInteger(n) && n > 0 ? n : 0
})

// 深链恢复（AC5）：活动会话变化写回由父级监听 sessionChanged 完成；
// 反向：URL id 与当前活动会话一致时不重放，避免写回循环。
watch(
  () => props.initialSession,
  (id) => {
    if (id && id !== session.activeId.value) {
      if (planNumber.value > 0) void session.openToolApprovals(id)
      else void session.openSession(id)
    }
  },
)

// AC6：活动会话变化上报父级（AgentAssistantPage 用它 router.replace 写回 ?id=）
watch(session.activeId, (id) => emit('sessionChanged', id))

onMounted(async () => {
  await session.loadCatalogs()
  if (props.initialSession) await session.refreshSessions()
  else await session.adoptSurface()
  if (!props.initialSession) await session.loadProjectPicker()
  if (props.initialSession) {
    // 带运行记录深链（PILOT-079）：走审批恢复；纯会话深链：全量恢复详情（AC5）
    if (planNumber.value > 0) await session.openToolApprovals(props.initialSession)
    else await session.openSession(props.initialSession)
  }
  if (props.initialPanel && props.initialPanel !== 'catalog') {
    await session.openPanel(props.initialPanel as 'plan')
  }
  if (planNumber.value > 0) runVisible.value = true
})

watch(
  () => props.layout,
  (layout) => {
    if (layout === 'page') session.panelLayer.value = 'chat'
  }
)

defineExpose({ insertText: (text: string) => emit('insertText', text) })
</script>

<template>
  <div :class="rootClass" data-testid="agent-assistant" :data-layout="layout">
    <AgentSessionList
      v-if="layout === 'page' || session.panelLayer.value === 'sessions'"
      :sessions="session.sessions.value"
      :active-id="session.activeId.value"
      :show-demo="layout === 'page'"
      :show-back="layout === 'panel'"
      @select="session.openSession($event); session.panelLayer.value = 'chat'"
      @demo="previewPanel"
      @chat="session.panelLayer.value = 'chat'"
    />
    <div v-if="layout === 'page' || session.panelLayer.value === 'chat'" class="aa-main">
      <AgentPageHead
        :layout="layout"
        :title="session.title.value"
        :mode="session.mode.value"
        :kind="session.kind.value"
        :session-id="session.activeId.value"
        @new="session.newSession()"
        @sessions="session.panelLayer.value = 'sessions'"
        @workspace="session.panelLayer.value = 'workspace'"
      />
      <p v-if="session.error.value" class="aa-error">{{ session.error.value }}</p>
      <div class="aa-stage" :class="{ 'is-empty': session.empty.value }">
        <AgentEmptyState />
        <AgentThread :items="session.thread.items" />
        <AgentComposer
          :draft="session.draft.value"
          :show-agent="!props.hideAgentPicker"
          @update:draft="session.draft.value = $event"
          :mode="session.mode.value"
          :agent-id="session.agentId.value"
          :model-id="session.modelId.value"
          :agents="session.agents.value"
          :models="session.models.value"
          :attachments="session.attachments.value"
          :attach-open="session.attachOpen.value"
          :running="session.running.value"
          :ask-items="session.composerAskItems.value"
          :stuck="session.composerStuck.value"
          v-model:stuck-input="session.stuckInput.value"
          @ask-resolve="(e) => session.onComposerAskResolve(e)"
          @intervene="session.actStuck($event)"
          @update:mode="session.changeMode($event)"
          @update:agent-id="session.agentId.value = $event"
          @update:model-id="session.modelId.value = $event"
          @update:attach-open="session.attachOpen.value = $event"
          @send="session.send()"
          @stop="session.stop()"
          @attach="addPin"
          @remove-pin="removePin"
        />
      </div>
    </div>
    <AgentWorkspace
      v-if="layout === 'page' || session.panelLayer.value === 'workspace'"
      :layout="layout"
      :panel="session.workspacePanel.value"
      :catalog="session.thread.catalog"
      :plan="session.thread.plan"
      :detail="session.workspaceDetail.value"
      :project-detail="session.projectPickerDetail.value"
      :kind="session.kind.value"
      :revising="session.revising.value"
      :status="session.thread.status"
      :revise-note="session.reviseNote.value"
      @update:revise-note="session.reviseNote.value = $event"
      :memory-draft="session.memoryDraft.value"
      @update:memory-draft="session.memoryDraft.value = $event"
      @chat="session.panelLayer.value = 'chat'"
      @open="session.openPanel($event)"
      @select-project="session.selectProject"
      @confirm="session.confirm()"
      @start-revise="session.revising.value = true"
      @revise="session.revise()"
      @retry="onRetry"
      @write-memory="session.writeMemory()"
      @commit-design="session.commitDesign()"
      @dispatch-todo="session.dispatchTodo($event)"
      @pause-workflow="session.pauseWorkflow()"
      @cancel-workflow="session.cancelWorkflow()"
    />
    <RunRecordPanel
      v-if="planNumber > 0"
      :visible="runVisible"
      :session-id="initialSession || ''"
      :active-agent-id="session.agentId.value"
      :initial-run-id="planNumber"
      @update:visible="runVisible = $event"
    />
  </div>
</template>
