<script setup lang="ts">
/**
 * 标签列表输入（PILOT-079 FR-7 任务网关小节：命令前缀 / 同意关键字 / 拒绝关键字共用）。
 * 交互：ElInput 回车/失焦成 ElTag chip；纯受控 v-model:string[]。
 */
import { ref } from 'vue'
import { ElInput, ElTag } from 'element-plus'

const props = defineProps<{
  modelValue: string[]
  /** 输入框占位文案（如「如 /task 或 任务：」）。 */
  placeholder?: string
  /** 禁用（总开关 off / 审批子开关 off 时由父组件传入），禁用≠隐藏、数值保留。 */
  disabled?: boolean
  /** 输入框无障碍名。 */
  inputLabel: string
}>()

const emit = defineEmits<{ (e: 'update:modelValue', value: string[]): void }>()

/** 当前草稿（回车/失焦时提交成 chip）。 */
const draft = ref('')

/** 提交草稿：trim、空串不入列、去重（保留既有顺序）。 */
function commitDraft(): void {
  const v = draft.value.trim()
  draft.value = ''
  if (props.disabled || !v || props.modelValue.includes(v)) return
  emit('update:modelValue', [...props.modelValue, v])
}

/** 删除第 index 个 chip（禁用时不响应）。 */
function removeAt(index: number): void {
  if (props.disabled) return
  emit('update:modelValue', props.modelValue.filter((_, i) => i !== index))
}
</script>

<template>
  <div class="ig-tags" :class="{ 'ig-tags--disabled': disabled }">
    <el-tag
      v-for="(tag, i) in modelValue"
      :key="`${tag}-${i}`"
      class="ig-chip"
      :closable="!disabled"
      :disable-transitions="true"
      size="small"
      @close="removeAt(i)"
    >
      {{ tag }}
    </el-tag>
    <el-input
      v-model="draft"
      class="ig-tags__input"
      :placeholder="placeholder"
      :disabled="disabled"
      :aria-label="inputLabel"
      @keydown.enter.prevent="commitDraft"
      @blur="commitDraft"
    />
  </div>
</template>

<style>
.ig-tags {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.ig-tags--disabled {
  opacity: 0.6;
}
.ig-chip {
  flex: none;
  max-width: 100%;
  font-family: var(--font-mono, monospace);
}
.ig-tags__input {
  flex: 1;
  min-width: 120px;
}
</style>