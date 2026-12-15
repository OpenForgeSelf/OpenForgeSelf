<script setup lang="ts">
import { ATTACH_KINDS } from './session.logic'
import type { AgentAttachment, AgentCatalogAgent, AgentCatalogModel, AgentMode, AgentStuck } from './types'
import type { AskItem } from '../composerContext'
import ComposerAskStack from './ComposerAskStack.vue'
import { ElButton, ElOption, ElSelect } from 'element-plus'

const props = defineProps<{
  mode: AgentMode
  agentId: string
  modelId: string
  agents: AgentCatalogAgent[]
  models: AgentCatalogModel[]
  attachments: AgentAttachment[]
  attachOpen: boolean
  running: boolean
  disabled?: boolean
  /** 嵌入方（如智能终端侧栏）可藏掉智能体下拉，固定用默认角色。 */
  showAgent?: boolean
  askItems?: AskItem[]
  stuck?: AgentStuck | null
}>()
const stuckInput = defineModel<string>('stuckInput', { default: '' })
const emit = defineEmits<{
  'update:mode': [AgentMode]
  'update:agentId': [string]
  'update:modelId': [string]
  'update:attachOpen': [boolean]
  send: []
  stop: []
  attach: [kind: AgentAttachment['kind'], name: string]
  removePin: [id: string]
  askResolve: [payload: { id: string; decision: string }]
  intervene: [action: 'continue' | 'skip' | 'override' | 'retry' | 'cancel']
}>()
const draft = defineModel<string>('draft', { default: '' })

const canSend = () => draft.value.trim().length > 0 && !props.running

function onKey(e: KeyboardEvent) {
  if (e.key === 'Enter' && !e.shiftKey) {
    e.preventDefault()
    if (canSend()) emit('send')
  }
}
</script>

<template>
  <div class="aa-dock">
    <div class="aa-dock-inner">
      <ComposerAskStack
        :ask-items="askItems ?? []"
        :stuck="stuck ?? null"
        v-model:stuck-input="stuckInput"
        @resolve="(e) => emit('askResolve', e)"
        @intervene="(a) => emit('intervene', a)"
      />
      <div class="aa-composer">
        <div v-if="attachments.length" class="aa-pins">
          <span v-for="pin in attachments" :key="pin.id" class="aa-pin">
            {{ pin.name }}
            <el-button text circle type="danger" aria-label="移除" @click="emit('removePin', pin.id)">×</el-button>
          </span>
        </div>
        <textarea
          v-model="draft"
          rows="2"
          placeholder="说明你要做的事。Enter 发送，Shift+Enter 换行。"
          :disabled="running"
          @keydown="onKey"
        />
        <div class="aa-composer-bar">
          <div class="aa-attach">
            <el-button text class="aa-attach-btn"
              aria-label="附加上下文"
              title="附加上下文"
              @click="emit('update:attachOpen', !attachOpen)">
              <svg width="14" height="14" viewBox="0 0 14 14" fill="none"><path d="M7 2.5v9M2.5 7h9" stroke="currentColor" stroke-width="1.4" stroke-linecap="round"/></svg>
            </el-button>
            <div class="aa-attach-menu" :class="{ 'is-open': attachOpen }">
              <button
                v-for="item in ATTACH_KINDS"
                :key="item.kind"
                type="button"
                @click="emit('attach', item.kind, item.name)"
              >{{ item.name }}</button>
            </div>
          </div>
          <div class="aa-seg">
            <el-button text :class="{ 'is-on': mode === 'open' }" @click="emit('update:mode', 'open')">开放任务</el-button>
            <el-button text :class="{ 'is-on': mode === 'planned' }" @click="emit('update:mode', 'planned')">计划任务</el-button>
          </div>
          <ElSelect
            v-if="showAgent !== false"
            class="aa-select"
            :model-value="agentId"
            placeholder="智能体"
            size="small"
            @update:model-value="emit('update:agentId', $event ?? '')"
          >
            <ElOption v-for="a in agents" :key="a.id" :label="a.name" :value="a.id" />
          </ElSelect>
          <ElSelect
            class="aa-select"
            :model-value="modelId"
            placeholder="已配置模型"
            size="small"
            @update:model-value="emit('update:modelId', $event ?? '')"
          >
            <ElOption v-for="m in models" :key="m.id" :label="m.name" :value="m.id" />
          </ElSelect>
          <span class="aa-spacer"></span>
          <el-button type="primary" v-if="!running"
            
            class="aa-send"
            aria-label="发送"
            :disabled="!draft.trim()"
            @click="canSend() && emit('send')">
            <svg width="14" height="14" viewBox="0 0 14 14" fill="none"><path d="M2 7h10M8 3l4 4-4 4" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>
          </el-button>
          <el-button type="danger" v-else
            
            class="aa-send is-stop"
            aria-label="停止"
            title="任务进行中，可以停止，或等它完成后再继续追问"
            @click="emit('stop')">
            <svg width="10" height="10" viewBox="0 0 10 10"><rect x="1" y="1" width="8" height="8" fill="currentColor" rx="1"/></svg>
          </el-button>
        </div>
      </div>
      <p class="aa-hint">{{ running ? '任务进行中，可以停止，或等它完成后再继续追问。' : '复用宿主已配置的模型，不另开账号。' }}</p>
    </div>
  </div>
</template>
