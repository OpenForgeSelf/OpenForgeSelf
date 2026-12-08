<script setup lang="ts">
/**
 * 任务事件流视图：把后端归一化事件渲染成可读的时间线。
 *
 * 事件词表（与后端 AgentEventTypes 一一对应，新增类型必须在这里加分支，
 * 否则会掉到 default 兜底——不是崩溃，但用户看不懂裸 JSON）：
 *   Text / Thought / ToolCall / ToolResult / FileChange / Diff / PermissionRequest / Error / Exit / Meta
 */

import { computed, ref } from 'vue'
import { ElSwitch } from 'element-plus'
import type { TaskEventDto } from './http'
import { hasReadablePayload, readablePayload, taskEventPayload } from './runtimePresent'

const props = defineProps<{
  events: TaskEventDto[]
  loading?: boolean
}>()

/** 折叠开关：默认只展开「有内容」的事件类型，噪音类型（Meta）默认收起。 */
const showMeta = ref(false)

const visibleEvents = computed(() =>
  showMeta.value ? props.events : props.events.filter(
    (e) => e.type === 'Exit' || hasReadablePayload(taskEventPayload(e), e.type),
  ),
)

const hiddenCount = computed(() => props.events.length - visibleEvents.value.length)

/** 事件类型 → 中文标签 + 样式后缀。 */
function typeMeta(type: string): { label: string; cls: string } {
  switch (type) {
    case 'Text':
      return { label: '输出', cls: 'text' }
    case 'Thought':
      return { label: '思考', cls: 'thought' }
    case 'ToolCall':
      return { label: '工具调用', cls: 'tool' }
    case 'ToolResult':
      return { label: '工具结果', cls: 'tool' }
    case 'FileChange':
      return { label: '文件变更', cls: 'file' }
    case 'Diff':
      return { label: '差异', cls: 'file' }
    case 'PermissionRequest':
      return { label: '权限申请', cls: 'perm' }
    case 'Error':
      return { label: '错误', cls: 'error' }
    case 'Exit':
      return { label: '进程退出', cls: 'exit' }
    case 'Meta':
      return { label: '元信息', cls: 'meta' }
    default:
      return { label: type, cls: 'meta' }
  }
}

function payloadText(evt: TaskEventDto): string {
  return readablePayload(taskEventPayload(evt), evt.type)
}

function timeText(ts?: string): string {
  if (!ts) return ''
  const d = new Date(ts)
  return Number.isNaN(d.getTime()) ? '' : d.toLocaleTimeString('zh-CN', { hour12: false })
}
</script>

<template>
  <div class="ok-stream">
    <div class="ok-stream__head">
      <span class="ok-stream__title">
        事件流（{{ visibleEvents.length }}<template v-if="hiddenCount > 0"> / {{ events.length }}</template>）
      </span>
      <div v-if="hiddenCount >= 0" class="ok-stream__toggle">
        <ElSwitch id="agent-hub-show-meta" v-model="showMeta" size="small" />
        <span>显示元信息{{ hiddenCount > 0 && !showMeta ? `（已折叠 ${hiddenCount} 条）` : '' }}</span>
      </div>
    </div>

    <div v-if="loading" class="ok-stream__empty">正在读取事件…</div>
    <div v-else-if="!visibleEvents.length" class="ok-stream__empty">
      <template v-if="events.length">
        暂无可读事件。另有 {{ events.length }} 条元信息，勾选上方「显示元信息」可查看。
      </template>
      <template v-else>暂无事件。</template>
    </div>

    <ul v-else class="ok-stream__list">
      <li v-for="e in visibleEvents" :key="e.seq" class="ok-evt" :class="'ok-evt--' + typeMeta(e.type).cls">
        <span class="ok-evt__seq">{{ e.seq }}</span>
        <span class="ok-evt__type">{{ typeMeta(e.type).label }}</span>
        <span class="ok-evt__body">
          <template v-if="e.type === 'Exit'">
            退出码 {{ (() => { try { return JSON.parse(taskEventPayload(e) ?? '{}').exitCode ?? '—' } catch { return '—' } })() }}
          </template>
          <template v-else>{{ payloadText(e) || '（无内容）' }}</template>
          <span v-if="e.truncated" class="ok-evt__trunc">内容已截断</span>
          <details v-if="taskEventPayload(e)" class="ok-raw">
            <summary>查看事件原文</summary>
            <pre class="ok-evt__raw">{{ taskEventPayload(e) }}</pre>
          </details>
        </span>
        <span class="ok-evt__time">{{ timeText(e.timestamp) }}</span>
      </li>
    </ul>
  </div>
</template>

<style>
.ok-stream {
  margin-top: 4px;
}
.ok-stream__head {
  display: flex;
  justify-content: space-between;
  align-items: center;
  margin-bottom: 8px;
}
.ok-stream__title {
  font-size: 13px;
  font-weight: 600;
}
.ok-stream__toggle {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
  cursor: pointer;
}
.ok-stream__empty {
  padding: 20px;
  text-align: center;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.ok-stream__list {
  list-style: none;
  margin: 0;
  padding: 0;
  max-height: 420px;
  overflow-y: auto;
  font-size: 12px;
}
.ok-evt {
  display: grid;
  grid-template-columns: 34px 68px 1fr 62px;
  gap: 8px;
  align-items: baseline;
  padding: 5px 8px;
  border-left: 2px solid var(--el-border-color-lighter);
  margin-bottom: 2px;
  border-radius: 0 var(--el-border-radius-base, 6px) var(--el-border-radius-base, 6px) 0;
}
.ok-evt__seq {
  color: var(--el-text-color-placeholder);
  font-family: var(--font-mono, monospace);
  text-align: right;
}
.ok-evt__type {
  font-weight: 500;
  white-space: nowrap;
}
.ok-evt__body {
  line-height: 1.6;
  word-break: break-word;
  white-space: pre-wrap;
  color: var(--el-text-color-regular);
}
.ok-evt__time {
  color: var(--el-text-color-placeholder);
  font-family: var(--font-mono, monospace);
  text-align: right;
}
.ok-evt__trunc {
  margin-left: 6px;
  font-size: 11px;
  color: var(--el-color-warning);
}
.ok-evt__raw {
  margin: 6px 0 0;
  max-height: 240px;
  overflow: auto;
  white-space: pre-wrap;
  word-break: break-word;
  font-size: 11px;
  color: var(--el-text-color-secondary);
}
/* 按事件语义着色（全部走 --el-* token） */
.ok-evt--text {
  border-left-color: var(--el-color-primary);
}
.ok-evt--text .ok-evt__type {
  color: var(--el-color-primary);
}
.ok-evt--thought {
  border-left-color: var(--el-text-color-placeholder);
}
.ok-evt--thought .ok-evt__body {
  color: var(--el-text-color-secondary);
  font-style: italic;
}
.ok-evt--tool {
  border-left-color: var(--el-color-primary-light-3);
}
.ok-evt--tool .ok-evt__type {
  color: var(--el-color-primary-light-3);
}
.ok-evt--file {
  border-left-color: var(--el-color-success);
}
.ok-evt--file .ok-evt__type {
  color: var(--el-color-success);
}
.ok-evt--perm {
  border-left-color: var(--el-color-warning);
  background: var(--el-color-warning-light-9);
}
.ok-evt--perm .ok-evt__type {
  color: var(--el-color-warning);
}
.ok-evt--error {
  border-left-color: var(--el-color-danger);
  background: var(--el-color-danger-light-9);
}
.ok-evt--error .ok-evt__type {
  color: var(--el-color-danger);
}
.ok-evt--exit {
  border-left-color: var(--el-text-color-secondary);
  font-weight: 500;
}
.ok-evt--meta .ok-evt__body {
  color: var(--el-text-color-placeholder);
}
</style>
