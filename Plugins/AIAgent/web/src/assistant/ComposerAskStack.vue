<script setup lang="ts">
/**
 * 输入框正上方的瞬时动作区：工具审批（AskPanel）+ 运行卡住介入（与消息流拆开）。
 */
import '../agent-core/styles/widget.css'
import AskPanel from '../agent-core/components/AskPanel.vue'
import type { AskItem } from '../composerContext'
import type { AgentStuck } from './types'
import { ElButton } from 'element-plus'

defineProps<{
  askItems: AskItem[]
  stuck: AgentStuck | null
}>()

const stuckInput = defineModel<string>('stuckInput', { default: '' })

const emit = defineEmits<{
  resolve: [payload: { id: string; decision: string }]
  intervene: [action: 'continue' | 'skip' | 'override' | 'retry' | 'cancel']
}>()

function can(stuck: AgentStuck, action: AgentStuck['allowedActions'][number]) {
  return stuck.allowedActions.includes(action)
}
</script>

<template>
  <div v-if="askItems.length || stuck" class="aa-composer-ask" role="region" aria-label="待你处理">
    <AskPanel
      v-if="askItems.length"
      :items="askItems"
      @resolve="(e) => emit('resolve', e)"
    />
    <div v-if="stuck" class="aa-card aa-composer-stuck">
      <h3>已卡住</h3>
      <p>{{ stuck.reason }}</p>
      <textarea
        v-if="can(stuck, 'continue')"
        v-model="stuckInput"
        class="aa-composer-stuck-input"
        rows="2"
        placeholder="补充信息后继续"
      />
      <div class="aa-actions">
        <el-button
          v-if="can(stuck, 'continue')"
          type="primary"
          class="aa-btn pri"
          @click="emit('intervene', 'continue')"
        >补充后继续</el-button>
        <el-button v-if="can(stuck, 'skip')" class="aa-btn" @click="emit('intervene', 'skip')">跳过</el-button>
        <el-button v-if="can(stuck, 'cancel')" text class="aa-btn ghost" @click="emit('intervene', 'cancel')">取消</el-button>
      </div>
    </div>
  </div>
</template>