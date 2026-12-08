<script setup lang="ts">
/**
 * 任务台对话：按轮次渲染提示词与流式输出。
 * 连续文本分片合并成一段；思考/工具/原始内容默认折叠；运行中带光标并自动跟底。
 */
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { ElButton } from 'element-plus'
import type { SessionRecordDto, TaskEventDto } from './http'
import { buildConversationBlocks, renderMarkdownLite, type ConversationBlock } from './friendlyStream'

const props = defineProps<{
  prompt?: string
  events?: TaskEventDto[]
  records?: SessionRecordDto[]
  running?: boolean
}>()

const blocks = computed(() =>
  buildConversationBlocks(props.events?.length ? props.events : props.records),
)

type Row =
  | { kind: 'block'; key: string; block: ConversationBlock }
  | { kind: 'tools'; key: string; items: ConversationBlock[] }

/** 连续工具调用收成一组，默认折叠；对话只保留文字轮次。 */
const rows = computed<Row[]>(() => {
  const out: Row[] = []
  for (const b of blocks.value) {
    if (b.kind !== 'tool') {
      out.push({ kind: 'block', key: b.key, block: b })
      continue
    }
    const last = out[out.length - 1]
    if (last?.kind === 'tools') {
      last.items.push(b)
      last.key += `+${b.key}`
    } else {
      out.push({ kind: 'tools', key: `t-${b.key}`, items: [b] })
    }
  }
  return out
})

const lastKey = computed(() => blocks.value[blocks.value.length - 1]?.key ?? '')

const box = ref<HTMLElement | null>(null)
const stick = ref(true)
const unseen = ref(0)
let lastCount = 0
let lastLen = 0

/** 流式文本只增长单块时块数不变，必须同时观察文本长度。 */
const signature = computed(() => {
  let len = 0
  for (const b of blocks.value) len += b.text?.length ?? 0
  return len
})

function timeText(ts?: string): string {
  if (!ts) return ''
  const d = new Date(ts)
  return Number.isNaN(d.getTime())
    ? ''
    : d.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit', hour12: false })
}

function scrollToBottom() {
  const el = box.value
  if (el) el.scrollTop = el.scrollHeight
}

function onScroll() {
  const el = box.value
  if (!el) return
  const nearBottom = el.scrollHeight - el.scrollTop - el.clientHeight < 48
  stick.value = nearBottom
  if (nearBottom) unseen.value = 0
}

function jumpToBottom() {
  stick.value = true
  unseen.value = 0
  scrollToBottom()
}

watch(
  () => [blocks.value.length, signature.value] as const,
  async ([nextCount, nextLen]) => {
    const grew = nextCount > lastCount || nextLen > lastLen
    if (grew && !stick.value) {
      unseen.value = Math.max(unseen.value + (nextCount - lastCount), 1)
    }
    lastCount = nextCount
    lastLen = nextLen
    if (stick.value) {
      await nextTick()
      scrollToBottom()
    }
  },
)

watch(
  () => [props.events, props.records] as const,
  async () => {
    stick.value = true
    unseen.value = 0
    lastCount = blocks.value.length
    lastLen = signature.value
    await nextTick()
    scrollToBottom()
  },
)

watch(
  () => props.prompt,
  async () => {
    stick.value = true
    unseen.value = 0
    await nextTick()
    scrollToBottom()
  },
)

onMounted(async () => {
  lastCount = blocks.value.length
  await nextTick()
  scrollToBottom()
})
</script>

<template>
  <div class="ok-conv">
    <div ref="box" class="ok-conv__scroll" @scroll.passive="onScroll">
      <div v-if="prompt" class="ok-msg ok-msg--you">
        <div class="ok-msg__who">你</div>
        <div class="ok-msg__text">{{ prompt }}</div>
      </div>

      <template v-for="row in rows" :key="row.key">
        <div v-if="row.kind === 'block' && row.block.kind === 'text'" class="ok-msg ok-msg--agent">
          <div class="ok-msg__who">
            Agent
            <span v-if="timeText(row.block.time)" class="ok-msg__meta">{{ timeText(row.block.time) }}</span>
          </div>
          <div class="ok-msg__text ok-md">
            <div class="ok-md__body" v-html="renderMarkdownLite(row.block.text)" />
            <span v-if="running && row.block.key === lastKey" class="ok-conv__caret" />
          </div>
        </div>

        <details v-else-if="row.kind === 'block' && row.block.kind === 'thought'" class="ok-conv__fold">
          <summary>
            思考过程
            <template v-if="timeText(row.block.time)"> · {{ timeText(row.block.time) }}</template>
          </summary>
          <div class="ok-conv__fold-body">{{ row.block.text }}</div>
        </details>

        <details v-else-if="row.kind === 'tools' && row.items.length > 1" class="ok-conv__steps">
          <summary>
            执行了 {{ row.items.length }} 个步骤 · {{ row.items[0].label }} {{ row.items[0].text }}
          </summary>
          <div class="ok-conv__steps-body">
            <div v-for="b in row.items" :key="b.key" class="ok-conv__tool">
              <span class="ok-conv__tool-label">{{ b.label }}</span>
              <span class="ok-conv__tool-text">{{ b.text }}</span>
              <span v-if="timeText(b.time)" class="ok-msg__meta">{{ timeText(b.time) }}</span>
              <details v-if="b.detail" class="ok-raw">
                <summary>原文</summary>
                <pre class="ok-conv__raw">{{ b.detail }}</pre>
              </details>
            </div>
          </div>
        </details>

        <div v-else-if="row.kind === 'tools'" class="ok-conv__tool">
          <span class="ok-conv__tool-label">{{ row.items[0].label }}</span>
          <span class="ok-conv__tool-text">{{ row.items[0].text }}</span>
          <span v-if="timeText(row.items[0].time)" class="ok-msg__meta">{{ timeText(row.items[0].time) }}</span>
          <details v-if="row.items[0].detail" class="ok-raw">
            <summary>原文</summary>
            <pre class="ok-conv__raw">{{ row.items[0].detail }}</pre>
          </details>
        </div>

        <div v-else-if="row.kind === 'block' && row.block.kind === 'perm'" class="ok-conv__alert ok-conv__alert--warn">
          <span class="ok-conv__alert-label">{{ row.block.label }}</span>
          {{ row.block.text }}
          <span v-if="timeText(row.block.time)" class="ok-msg__meta">{{ timeText(row.block.time) }}</span>
        </div>

        <div v-else-if="row.kind === 'block' && row.block.kind === 'error'" class="ok-conv__alert ok-conv__alert--err">
          <span class="ok-conv__alert-label">{{ row.block.label }}</span>
          {{ row.block.text }}
          <span v-if="timeText(row.block.time)" class="ok-msg__meta">{{ timeText(row.block.time) }}</span>
        </div>

        <div v-else-if="row.kind === 'block' && row.block.kind === 'exit'" class="ok-conv__exit">
          {{ row.block.label }} ·
          {{ row.block.code == null ? '退出码未知' : `退出码 ${row.block.code}` }}
          <span v-if="timeText(row.block.time)" class="ok-msg__meta">{{ timeText(row.block.time) }}</span>
        </div>

        <div v-else-if="row.kind === 'block'" class="ok-conv__note">
          <span class="ok-msg__meta">{{ row.block.label }}</span>
          {{ row.block.text }}
        </div>
      </template>

      <div v-if="!blocks.length" class="ok-empty">
        {{ running ? '等待 Agent 输出…' : (prompt ? '这条任务没有可读输出。' : '暂无可读内容。') }}
      </div>
    </div>

    <el-button v-if="unseen > 0" size="small" class="ok-btn ok-btn--sm ok-conv__jump" @click="jumpToBottom">
      有 {{ unseen }} 条新输出 · 回到底部
    </el-button>
  </div>
</template>

<style scoped>
.ok-conv {
  position: relative;
  margin-top: 8px;
}
.ok-conv__scroll {
  display: flex;
  flex-direction: column;
  gap: 10px;
  max-height: 480px;
  overflow-y: auto;
  padding: 12px;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  background: var(--el-bg-color);
}
.ok-msg {
  display: flex;
  flex-direction: column;
  gap: 4px;
  max-width: 92%;
}
.ok-msg--you {
  align-self: flex-end;
  align-items: flex-end;
}
.ok-msg__who {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-msg__meta {
  margin-left: 6px;
  font-size: 11px;
  color: var(--el-text-color-placeholder);
  font-weight: 400;
}
.ok-msg__text {
  padding: 10px 12px;
  border-radius: 10px;
  background: var(--el-fill-color-light);
  color: var(--el-text-color-primary);
  font-size: 13px;
  line-height: 1.7;
  white-space: pre-wrap;
  word-break: break-word;
}
.ok-msg--you .ok-msg__text {
  background: var(--el-color-primary-light-9);
}
.ok-msg--agent .ok-msg__text {
  background: var(--el-fill-color);
  border: 1px solid var(--el-border-color-lighter);
}
.ok-md__body {
  white-space: pre-wrap;
}
.ok-md__body :deep(.ok-md__code) {
  margin: 8px 0;
  padding: 8px 10px;
  background: var(--el-fill-color);
  border-radius: 6px;
  font-family: var(--font-mono, monospace);
  font-size: 12px;
  line-height: 1.6;
  overflow-x: auto;
  white-space: pre-wrap;
  word-break: break-word;
}
.ok-md__body :deep(.ok-md__code-inline) {
  padding: 1px 5px;
  border-radius: 4px;
  background: var(--el-fill-color);
  font-family: var(--font-mono, monospace);
  font-size: 12px;
}
.ok-md__body :deep(.ok-md__h) {
  font-weight: 700;
  color: var(--el-text-color-primary);
}
.ok-conv__fold summary {
  cursor: pointer;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-conv__fold-body {
  margin-top: 6px;
  padding: 8px 10px;
  border-left: 2px solid var(--el-border-color);
  color: var(--el-text-color-secondary);
  font-size: 12px;
  line-height: 1.6;
  white-space: pre-wrap;
  word-break: break-word;
}
.ok-conv__steps {
  min-width: 0;
  max-width: 100%;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-conv__steps > summary {
  cursor: pointer;
  padding: 6px 10px;
  border-left: 2px solid var(--el-color-primary-light-5);
  border-radius: 0 6px 6px 0;
  background: var(--el-fill-color-lighter);
  color: var(--el-text-color-regular);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.ok-conv__steps-body {
  display: flex;
  flex-direction: column;
  gap: 4px;
  margin: 6px 0 0 6px;
}
.ok-conv__tool {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  gap: 6px;
  min-width: 0;
  max-width: 100%;
  padding: 6px 10px;
  border-left: 2px solid var(--el-color-primary-light-5);
  border-radius: 0 6px 6px 0;
  background: var(--el-fill-color-lighter);
  color: var(--el-text-color-regular);
  font-size: 12px;
}
.ok-conv__tool-label {
  font-weight: 600;
  color: var(--el-color-primary);
  white-space: nowrap;
}
.ok-conv__tool-text {
  min-width: 0;
  word-break: break-word;
  overflow-wrap: anywhere;
}
.ok-conv__raw {
  flex: 1 0 100%;
  margin: 4px 0 0;
  max-height: 200px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-word;
  font-size: 11px;
  color: var(--el-text-color-secondary);
}
.ok-conv__alert {
  padding: 8px 10px;
  border-left: 3px solid var(--el-border-color);
  border-radius: 0 6px 6px 0;
  font-size: 12px;
  line-height: 1.6;
  color: var(--el-text-color-regular);
}
.ok-conv__alert--warn {
  border-left-color: var(--el-color-warning);
  background: var(--el-color-warning-light-9);
}
.ok-conv__alert--err {
  border-left-color: var(--el-color-danger);
  background: var(--el-color-danger-light-9);
}
.ok-conv__alert-label {
  font-weight: 600;
  margin-right: 4px;
}
.ok-conv__exit {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-conv__note {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  word-break: break-word;
}
.ok-conv__caret {
  display: inline-block;
  width: 7px;
  height: 14px;
  margin-left: 2px;
  vertical-align: -2px;
  background: var(--el-color-primary);
  animation: ok-caret 1s steps(2) infinite;
}
@keyframes ok-caret {
  0%, 49% { opacity: 1; }
  50%, 100% { opacity: 0; }
}
@media (prefers-reduced-motion: reduce) {
  .ok-conv__caret { animation: none; }
}
.ok-conv__jump {
  position: absolute;
  left: 50%;
  bottom: 10px;
  transform: translateX(-50%);
  box-shadow: var(--el-box-shadow-light);
}
</style>
