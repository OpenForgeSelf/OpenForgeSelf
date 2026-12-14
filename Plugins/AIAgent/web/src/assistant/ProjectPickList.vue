<script setup lang="ts">
import { computed, ref } from 'vue'
import { isProjectBound, normalizeProjectRoot, parseProjectOptions, projectBoundRoot } from './session.logic'

const props = defineProps<{
  /** 项目面板 detail：projects + context.cwd。null 表示清单还在读。 */
  detail: Record<string, unknown> | null
}>()

const emit = defineEmits<{
  select: [root: string]
}>()

const query = ref('')
const options = computed(() => parseProjectOptions(props.detail))
const locked = computed(() => isProjectBound(props.detail))
const bound = computed(() => (locked.value ? normalizeProjectRoot(projectBoundRoot(props.detail)) : ''))

const visible = computed(() => {
  const q = query.value.trim().toLowerCase()
  if (!q) return options.value
  return options.value.filter((p) => `${p.name} ${p.root} ${p.description}`.toLowerCase().includes(q))
})

function selected(root: string): boolean {
  return !!bound.value && normalizeProjectRoot(root) === bound.value
}

function onPick(root: string) {
  if (!root || locked.value) return
  emit('select', root)
}
</script>

<template>
  <div class="aa-project-inline" data-testid="project-picks">
    <p v-if="!detail" class="aa-muted-line">正在读取项目清单…</p>
    <template v-else>
      <p v-if="!locked" class="aa-muted-line">选择一个项目作为本会话的工作目录。</p>
      <input
        v-if="options.length > 8"
        v-model="query"
        class="aa-project-filter"
        type="search"
        placeholder="筛选项目"
        aria-label="筛选项目"
      />
      <button
        v-for="p in visible"
        :key="p.root"
        type="button"
        class="aa-project-pick"
        data-testid="project-pick"
        :class="{ 'is-on': selected(p.root) }"
        :disabled="locked"
        :aria-pressed="selected(p.root) ? 'true' : 'false'"
        @click="onPick(p.root)"
      >
        <span class="aa-project-opt-name">{{ p.name || p.root }}</span>
        <span class="aa-project-opt-root">{{ p.root }}</span>
      </button>
      <p v-if="options.length && !visible.length" class="aa-muted-line">没有匹配的项目。</p>
      <p v-else-if="!options.length" class="aa-muted-line">
        {{ detail.projectsLoadFailed ? '项目清单加载失败，请重试' : '暂无项目，请先在项目中登记目录' }}
      </p>
      <p v-if="locked" class="aa-muted-line">已选择项目，本会话不可再改。</p>
    </template>
  </div>
</template>
