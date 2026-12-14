<script setup lang="ts">
import { MODE_LABEL } from './session.logic'
import type { AgentAssistantLayout, AgentMode } from './types'
import { ElButton } from 'element-plus'

const props = defineProps<{
  layout: AgentAssistantLayout
  title: string
  mode: AgentMode
  kind: 'new' | 'confirm-plan' | 'approve' | 'retry'
  sessionId?: string | null
}>()

function openLlmTrace() {
  const id = props.sessionId?.trim()
  if (!id) return
  const q = new URLSearchParams({ key: id, source: 'Agent' })
  window.open(`/chat-records?${q.toString()}`, '_blank', 'noopener,noreferrer')
}
const emit = defineEmits<{
  new: []
  sessions: []
  workspace: []
}>()
</script>

<template>
  <header class="aa-pagehead">
    <div>
      <div class="aa-eyebrow">智能体 · {{ MODE_LABEL[mode] }}</div>
      <h1>{{ title }}</h1>
    </div>
    <div class="aa-head-actions">
      <el-button v-if="sessionId" text class="aa-btn ghost" data-testid="agent-llm-trace" @click="openLlmTrace">LLM 溯源</el-button>
      <el-button text v-if="layout === 'panel'"  class="aa-layer-btn" @click="emit('sessions')">会话</el-button>
      <el-button text v-if="layout === 'panel'"  class="aa-layer-btn" @click="emit('workspace')">工作区</el-button>
      <el-button text v-if="kind !== 'new'"
        
        class="aa-btn ghost"
        @click="emit('new')">新建会话</el-button>
      <el-button type="primary" v-else
        
        class="aa-btn pri"
        @click="emit('new')">新建会话</el-button>
    </div>
  </header>
</template>
