<script setup lang="ts">
import { ref, onMounted } from 'vue'
import ForgeCard from '@/components/ForgeCard.vue'
import EmptyState from '@/components/EmptyState.vue'
import { memoryApi } from '@/services/memoryApi'
import {
  MemoryThreadStatus,
  memoryThreadStatusLabels,
  type MemoryThread,
  type MemoryThreadDetail
} from '@/types/memoryThread'

const loading = ref(false)
const keyword = ref('')
const threads = ref<MemoryThread[]>([])
const total = ref(0)
const selected = ref<MemoryThreadDetail | null>(null)

const showOpen = ref(false)
const showClip = ref(false)
const showSettle = ref(false)

const openForm = ref({ title: '', hypothesis: '', workspacePath: '' })
const clipForm = ref({ sourceKind: 'note', excerpt: '', note: '' })
const settleForm = ref({ conclusion: '' })

async function loadThreads() {
  loading.value = true
  try {
    const res = await memoryApi.searchThreads({ keyword: keyword.value || undefined, page: 1, pageSize: 50 })
    threads.value = res.items
    total.value = res.total
  } finally {
    loading.value = false
  }
}

async function openThread() {
  if (!openForm.value.title.trim()) return
  await memoryApi.openThread({
    title: openForm.value.title.trim(),
    hypothesis: openForm.value.hypothesis.trim() || undefined,
    workspacePath: openForm.value.workspacePath.trim() || undefined
  })
  showOpen.value = false
  openForm.value = { title: '', hypothesis: '', workspacePath: '' }
  await loadThreads()
}

async function selectThread(t: MemoryThread) {
  selected.value = await memoryApi.getThread(t.id)
}

async function addClip() {
  if (!selected.value || !clipForm.value.excerpt.trim()) return
  await memoryApi.addThreadClip({
    threadId: selected.value.id,
    sourceKind: clipForm.value.sourceKind,
    excerpt: clipForm.value.excerpt.trim(),
    note: clipForm.value.note.trim() || undefined
  })
  showClip.value = false
  clipForm.value = { sourceKind: 'note', excerpt: '', note: '' }
  selected.value = await memoryApi.getThread(selected.value.id)
  await loadThreads()
}

async function settleThread() {
  if (!selected.value || !settleForm.value.conclusion.trim()) return
  await memoryApi.settleThread({
    threadId: selected.value.id,
    conclusion: settleForm.value.conclusion.trim(),
    writeToMemory: true
  })
  showSettle.value = false
  settleForm.value = { conclusion: '' }
  selected.value = await memoryApi.getThread(selected.value.id)
  await loadThreads()
}

function statusLabel(status: MemoryThreadStatus) {
  return memoryThreadStatusLabels[status] ?? String(status)
}

onMounted(loadThreads)
</script>

<template>
  <div class="threads-panel">
    <div class="threads-toolbar">
      <div class="search-box">
        <i class="fa-solid fa-search" />
        <input v-model="keyword" type="text" placeholder="搜索脉络…" @keyup.enter="loadThreads" />
      </div>
      <el-button type="primary" @click="showOpen = true">
        <i class="fa-solid fa-plus" /> 打开脉络
      </el-button>
    </div>

    <div v-loading="loading" class="threads-layout">
      <ForgeCard class="threads-list" :padding="12">
        <div v-if="threads.length === 0" class="threads-empty">
          <EmptyState title="暂无工作脉络" description="用「打开脉络」开始串起一轮调查或开发。" />
        </div>
        <button
          v-for="t in threads"
          :key="t.id"
          type="button"
          class="thread-row"
          :class="{ active: selected?.id === t.id }"
          @click="selectThread(t)"
        >
          <span class="thread-title">{{ t.title }}</span>
          <span class="thread-meta">{{ statusLabel(t.status) }} · {{ new Date(t.updatedAt).toLocaleString('zh-CN') }}</span>
        </button>
        <p v-if="total > threads.length" class="thread-more">共 {{ total }} 条，显示前 {{ threads.length }} 条</p>
      </ForgeCard>

      <ForgeCard v-if="selected" class="thread-detail" :padding="16">
        <h3 class="detail-title">{{ selected.title }}</h3>
        <p v-if="selected.hypothesis" class="detail-hypo">{{ selected.hypothesis }}</p>
        <p v-if="selected.conclusion" class="detail-conclusion">结论：{{ selected.conclusion }}</p>
        <p v-if="selected.memoryId" class="detail-memory">已沉淀事实 #{{ selected.memoryId }}</p>

        <div class="detail-actions">
          <el-button
            v-if="selected.status !== MemoryThreadStatus.Settled"
            @click="showClip = true"
          >
            追加片段
          </el-button>
          <el-button
            v-if="selected.status !== MemoryThreadStatus.Settled"
            type="primary"
            @click="showSettle = true"
          >
            收束
          </el-button>
        </div>

        <ul class="clip-list">
          <li v-for="c in selected.clips" :key="c.id" class="clip-item">
            <span class="clip-kind">{{ c.sourceKind }}</span>
            <pre class="clip-excerpt">{{ c.excerpt }}</pre>
          </li>
        </ul>
      </ForgeCard>
      <ForgeCard v-else class="thread-detail thread-detail--empty" :padding="16">
        <EmptyState title="选择一条脉络" description="左侧列表查看详情与片段。" />
      </ForgeCard>
    </div>

    <el-dialog v-model="showOpen" title="打开工作脉络" width="480px">
      <el-form label-position="top">
        <el-form-item label="标题" required>
          <el-input v-model="openForm.title" />
        </el-form-item>
        <el-form-item label="假设 / 目标">
          <el-input v-model="openForm.hypothesis" type="textarea" :rows="2" />
        </el-form-item>
        <el-form-item label="工作区路径">
          <el-input v-model="openForm.workspacePath" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="showOpen = false">取消</el-button>
        <el-button type="primary" @click="openThread">创建</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="showClip" title="追加片段" width="520px">
      <el-form label-position="top">
        <el-form-item label="来源">
          <el-select v-model="clipForm.sourceKind">
            <el-option label="手贴笔记" value="note" />
            <el-option label="终端" value="terminal" />
            <el-option label="Git" value="git" />
            <el-option label="监控" value="monitor" />
            <el-option label="待办" value="todo" />
          </el-select>
        </el-form-item>
        <el-form-item label="摘录" required>
          <el-input v-model="clipForm.excerpt" type="textarea" :rows="4" />
        </el-form-item>
        <el-form-item label="备注">
          <el-input v-model="clipForm.note" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="showClip = false">取消</el-button>
        <el-button type="primary" @click="addClip">保存</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="showSettle" title="收束脉络" width="520px">
      <el-form label-position="top">
        <el-form-item label="结论" required>
          <el-input v-model="settleForm.conclusion" type="textarea" :rows="4" />
        </el-form-item>
      </el-form>
      <p class="settle-hint">收束后将写入长期事实，来源标记为 memory:thread。</p>
      <template #footer>
        <el-button @click="showSettle = false">取消</el-button>
        <el-button type="primary" @click="settleThread">收束并沉淀</el-button>
      </template>
    </el-dialog>
  </div>
</template>

<style scoped>
.threads-panel {
  display: flex;
  flex-direction: column;
  gap: 16px;
  min-height: 400px;
}
.threads-toolbar {
  display: flex;
  gap: 12px;
  align-items: center;
}
.search-box {
  flex: 1;
  position: relative;
  max-width: 420px;
}
.search-box i {
  position: absolute;
  left: 12px;
  top: 50%;
  transform: translateY(-50%);
  color: var(--el-text-color-secondary);
}
.search-box input {
  width: 100%;
  padding: 8px 12px 8px 36px;
  border: 1px solid var(--border-default);
  border-radius: var(--el-border-radius-base);
  background: var(--glass-bg);
  color: var(--el-text-color-primary);
  font-size: 14px;
}
.search-box input:focus {
  outline: none;
  border-color: var(--el-color-primary);
}
.threads-layout {
  display: grid;
  grid-template-columns: minmax(240px, 320px) 1fr;
  gap: 16px;
  align-items: start;
}
.thread-row {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  width: 100%;
  text-align: left;
  padding: 10px 8px;
  border: none;
  border-radius: 8px;
  background: transparent;
  cursor: pointer;
}
.thread-row:hover,
.thread-row.active {
  background: var(--paper-tint);
}
.thread-title {
  font-weight: 600;
  font-size: 14px;
}
.thread-meta {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.detail-title {
  margin: 0 0 8px;
  font-size: 18px;
}
.detail-hypo,
.detail-conclusion {
  margin: 0 0 8px;
  color: var(--el-text-color-secondary);
  font-size: 14px;
}
.detail-actions {
  display: flex;
  gap: 8px;
  margin: 12px 0;
}
.clip-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.clip-kind {
  font-size: 11px;
  text-transform: uppercase;
  color: var(--el-text-color-secondary);
}
.clip-excerpt {
  margin: 4px 0 0;
  white-space: pre-wrap;
  font-size: 13px;
  font-family: inherit;
}
.settle-hint {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.thread-more {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  margin: 8px 0 0;
}
</style>