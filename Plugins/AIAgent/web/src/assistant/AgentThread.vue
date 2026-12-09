<script setup lang="ts">
import { ref } from 'vue'
import { isLongReply, replyPreview, splitProse, toolExpandText } from './session.logic'
import type { AgentStuck, AgentThreadItem } from './types'
import { ElButton } from 'element-plus'

defineProps<{
  items: AgentThreadItem[]
}>()
const emit = defineEmits<{
  decide: [id: string, approved: boolean]
  intervene: [action: 'continue' | 'skip' | 'override' | 'retry' | 'cancel']
}>()

const openTools = ref<Record<string, boolean>>({})
// 长回复折叠：默认收起（对齐旧版 MessageItem「长回复折叠，视觉裁剪、DOM 全文仍在」）；
// 展开状态按条目 id 记忆，收起按钮随时可再折回。
const expandedReplies = ref<Record<string, boolean>>({})
// 思考条目：默认折叠（对齐旧版 BlockRenderer thinking 块），展开看全文
const openThinking = ref<Record<string, boolean>>({})
const stuckInput = defineModel<string>('stuckInput', { default: '' })

function toggle(id: string) {
  openTools.value = { ...openTools.value, [id]: !openTools.value[id] }
}

function can(stuck: AgentStuck, action: AgentStuck['allowedActions'][number]) {
  return stuck.allowedActions.includes(action)
}

/** 长回复是否处于折叠态：非长文/流式中永不折叠。 */
function collapsed(item: AgentThreadItem & { kind: 'assistant' }) {
  if (item.streaming) return false
  return isLongReply(item.text) && !expandedReplies.value[item.id]
}

function toggleReply(id: string) {
  expandedReplies.value = { ...expandedReplies.value, [id]: !expandedReplies.value[id] }
}

/** 折叠行首摘要：正文首行截断（与旧版「思考 · 首行摘要」同形态）。 */
function firstLine(text: string, max = 60): string {
  const line = text.trim().split('\n')[0] ?? ''
  return line.length <= max ? line : line.slice(0, max) + '…'
}

const toolMark = { running: '◐', done: '✓', failed: '✕' } as const

/** 工具条目状态标记（字符态标，避免引图标库；与 --el 状态色搭配）。 */
function toolMarkOf(item: AgentThreadItem & { kind: 'tool' }): string {
  return toolMark[item.tool.status] ?? '·'
}
</script>

<template>
  <div class="aa-thread">
    <div class="aa-col">
      <template v-for="item in items" :key="item.id">
        <div v-if="item.kind === 'user'" class="aa-msg user">
          <div class="aa-bubble">{{ item.text }}</div>
        </div>
        <div v-else-if="item.kind === 'assistant'" class="aa-msg assistant">
          <div class="aa-prose">
            <template v-for="(part, i) in splitProse(collapsed(item) ? replyPreview(item.text) : item.text)" :key="i">
              <span v-if="part.type === 'text'">{{ part.text }}</span>
              <pre v-else class="aa-fence" :data-lang="part.language"><code>{{ part.content }}</code></pre>
            </template>
          </div>
          <el-button
            v-if="isLongReply(item.text) && !item.streaming"
            text
            class="aa-reply-toggle"
            @click="toggleReply(item.id)"
          >{{ collapsed(item) ? `展开全文（${item.text.split('\n').length} 行）` : '收起' }}</el-button>
        </div>
        <div v-else-if="item.kind === 'thinking'" class="aa-msg assistant">
          <el-button text class="aa-tool" @click="openThinking[item.id] = !openThinking[item.id]">
            <span class="aa-think-mark" :class="{ 'is-done': item.thinking.done }">{{ item.thinking.done ? '✓' : '◐' }}</span>
            {{ item.thinking.done ? `思考${item.thinking.durationMs ? ` · ${(item.thinking.durationMs / 1000).toFixed(1)} 秒` : ''}` : '思考中…' }}
            <span v-if="!openThinking[item.id]" class="aa-think-peek">{{ firstLine(item.thinking.text) }}</span>
          </el-button>
          <pre v-if="openThinking[item.id]" class="aa-tool-detail aa-think-detail">{{ item.thinking.text }}</pre>
        </div>
        <div v-else-if="item.kind === 'tool'" class="aa-msg assistant">
          <el-button text class="aa-tool" :class="[`is-${item.tool.status}`]" @click="toggle(item.id)">
            <span class="aa-tool-mark" :class="{ 'is-done': item.tool.status === 'done', 'is-failed': item.tool.status === 'failed' }">{{ toolMarkOf(item) }}</span>
            {{ item.tool.name }} · {{ item.tool.summary }}
          </el-button>
          <pre v-if="openTools[item.id] && toolExpandText(item.tool)" class="aa-tool-detail">{{ toolExpandText(item.tool) }}</pre>
        </div>
        <div v-else-if="item.kind === 'approval'" class="aa-msg assistant">
          <div class="aa-card">
            <h3>需要确认后再执行</h3>
            <p v-if="item.approval.risk">{{ item.approval.risk }}</p>
            <p>{{ item.approval.summary }}</p>
            <div v-if="!item.approval.resolved" class="aa-actions">
              <el-button type="primary" class="aa-btn pri" @click="emit('decide', item.id, true)">批准后执行</el-button>
              <el-button text class="aa-btn ghost" @click="emit('decide', item.id, false)">取消</el-button>
            </div>
            <p v-else>{{ item.approval.approved ? '已批准' : '已取消' }}</p>
          </div>
        </div>
        <div v-else-if="item.kind === 'stuck'" class="aa-msg assistant">
          <div class="aa-card">
            <h3>{{ item.stuck.outcome === 'cancelled' ? '已取消' : '已卡住' }}</h3>
            <p>{{ item.stuck.reason }}</p>
            <template v-if="!item.stuck.resolved">
              <textarea
                v-if="can(item.stuck, 'continue')"
                v-model="stuckInput"
                class="aa-prose"
                style="width:100%;min-height:64px;background:transparent;border:1px solid var(--border-subtle);border-radius:var(--el-border-radius-base);color:inherit;padding:8px;margin-bottom:8px"
                placeholder="补充信息后继续"
              />
              <div class="aa-actions">
                <el-button type="primary" v-if="can(item.stuck, 'continue')"  class="aa-btn pri" @click="emit('intervene', 'continue')">补充后继续</el-button>
                <el-button v-if="can(item.stuck, 'skip')"  class="aa-btn" @click="emit('intervene', 'skip')">跳过</el-button>
                <el-button text v-if="can(item.stuck, 'cancel')"  class="aa-btn ghost" @click="emit('intervene', 'cancel')">取消</el-button>
              </div>
            </template>
          </div>
        </div>
      </template>
    </div>
  </div>
</template>