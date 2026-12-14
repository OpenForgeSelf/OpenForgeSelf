<script setup lang="ts">
import { MODE_LABEL, statusLabel } from './session.logic'
import type { AgentSessionStatus, AgentSessionSummary } from './types'
import { ElButton } from 'element-plus'

defineProps<{
  sessions: AgentSessionSummary[]
  activeId: string | null
  showDemo?: boolean
  showBack?: boolean
}>()
const emit = defineEmits<{
  select: [id: string]
  demo: []
  chat: []
}>()

function dotClass(status: AgentSessionStatus): string {
  if (status === 'running' || status === 'planning') return 'run'
  if (status === 'awaiting_plan' || status === 'awaiting_approval') return 'wait'
  if (status === 'stuck' || status === 'failed') return status === 'failed' ? 'fail' : 'stuck'
  if (status === 'completed') return 'done'
  return ''
}
</script>

<template>
  <aside class="aa-sidebar">
    <div class="aa-side-head">
      <div class="aa-side-label">会话</div>
      <el-button text v-if="showBack"  class="aa-btn ghost" @click="emit('chat')">返回对话</el-button>
    </div>
    <div class="aa-session-list">
      <button
        v-for="s in sessions"
        :key="s.id"
        type="button"
        class="aa-session"
        :class="{ 'is-on': s.id === activeId }"
        @click="emit('select', s.id)"
      >
        <div class="aa-name">{{ s.title || '未命名会话' }}</div>
        <div class="aa-meta">
          <span class="aa-dot" :class="dotClass(s.status)"></span>
          <span>{{ MODE_LABEL[s.mode] }}</span>
          <span>{{ statusLabel(s.status) }}</span>
        </div>
      </button>
    </div>
    <el-button v-if="showDemo"  class="aa-demo" @click="emit('demo')">预览助手面板</el-button>
  </aside>
</template>
