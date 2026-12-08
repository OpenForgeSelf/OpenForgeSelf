<script setup lang="ts">
/**
 * 新建任务（抽屉内）：标题、项目、优先级、备注和目标直接可填。
 * 正文 / 验收 / 验证再展开——下发前才用得上，不在打开时铺满。
 * 创建成功后由父级切到这条任务的详情，失败保留已填内容。
 */
import { computed, nextTick, onMounted, onUnmounted, ref } from 'vue'
import { ElButton, ElOption, ElSelect } from 'element-plus'
import * as store from '../store'
import { projectOptionLabel, toProjectOptions } from '../actions'
import type { TodoSaveRequest } from '../types'

const emit = defineEmits<{
  close: []
}>()

const titleEl = ref<HTMLInputElement | null>(null)
const title = ref('')
const projectId = ref(0)
const priority = ref(1)
const remark = ref('')
const objective = ref('')
const content = ref('')
const acceptance = ref('')
const verification = ref('')
const moreOpen = ref(false)
const busy = ref(false)
let dismissed = false

const projectOptions = computed(() => toProjectOptions(store.state.projects))
const canSubmit = computed(() => !!title.value.trim() && !busy.value)
const moreFilled = computed(() => [content.value, acceptance.value, verification.value].some(v => v.trim()))

onMounted(() => {
  void nextTick(() => titleEl.value?.focus())
})
onUnmounted(() => { dismissed = true })

function optionalText(value: string): string | undefined {
  return value.trim() ? value : undefined
}

async function submit(): Promise<void> {
  if (!canSubmit.value) return
  const body: TodoSaveRequest & { title: string } = {
    title: title.value.trim(),
    priority: priority.value
  }
  if (projectId.value) body.projectId = projectId.value
  if (remark.value.trim()) body.remark = remark.value.trim()
  if (objective.value.trim()) body.objective = objective.value.trim()
  const taskContent = optionalText(content.value)
  const taskAcceptance = optionalText(acceptance.value)
  const taskVerification = optionalText(verification.value)
  if (taskContent) body.content = taskContent
  if (taskAcceptance) body.acceptance = taskAcceptance
  if (taskVerification) body.verification = taskVerification

  busy.value = true
  try {
    const created = await store.createTodo(body)
    if (!created || dismissed) return
    await store.selectTodo(created.id)
    if (!dismissed) emit('close')
  } finally {
    busy.value = false
  }
}

function close(): void {
  dismissed = true
  emit('close')
}
</script>

<template>
  <form class="tc" data-test="task-composer" @submit.prevent="submit">
    <header class="tc-head">
      <div>
        <h2>新建任务</h2>
        <p>写下标题，选一个项目。工作内容可以现在写，也可以创建后再补。</p>
      </div>
      <button type="button" class="tc-close" aria-label="关闭" data-test="drawer-close" @click="close">×</button>
    </header>

    <div class="tc-scroll">
      <label class="tc-label" for="create-title">标题</label>
      <input
        id="create-title"
        ref="titleEl"
        v-model="title"
        class="tc-input tc-title"
        data-test="create-title"
        maxlength="200"
        autocomplete="off"
        placeholder="这条任务要完成什么"
      >

      <label class="tc-label" for="create-project">所属项目</label>
      <ElSelect
        id="create-project"
        v-model="projectId"
        class="tc-project"
        data-test="create-project"
        aria-label="新建任务所属项目"
        placeholder="不选项目"
        filterable
        :no-data-text="projectOptions.length ? '无匹配项目' : '暂无项目档案'"
      >
        <ElOption :value="0" label="不选项目" />
        <ElOption v-for="p in projectOptions" :key="p.value" :value="p.value" :label="projectOptionLabel(p)">
          <span class="tc-opt-name">{{ p.label }}</span>
          <span class="tc-opt-root">{{ p.root }}</span>
        </ElOption>
      </ElSelect>
      <p v-if="!projectOptions.length" class="tc-note">还没有项目档案。可以先不选，创建后再关联。</p>

      <div class="tc-split">
        <div>
          <label class="tc-label" for="create-priority">优先级</label>
          <select id="create-priority" v-model.number="priority" class="tc-input" data-test="create-priority">
            <option :value="1">P1</option>
            <option :value="2">P2</option>
            <option :value="3">P3</option>
          </select>
        </div>
        <div class="tc-grow">
          <label class="tc-label" for="create-remark">备注</label>
          <input id="create-remark" v-model="remark" class="tc-input" maxlength="1000" placeholder="给人看的补充，不会进下发正文">
        </div>
      </div>

      <label class="tc-label" for="create-objective">可验证目标</label>
      <input
        id="create-objective"
        v-model="objective"
        class="tc-input"
        maxlength="500"
        data-test="create-objective"
        placeholder="做完后能怎样确认，一句话。可以稍后填"
      >

      <section class="tc-more" data-test="create-more">
        <button type="button" class="tc-more-head" :aria-expanded="moreOpen" @click="moreOpen = !moreOpen">
          <span>正文、验收与验证</span>
          <span class="tc-more-preview">{{ moreFilled ? '已补充' : '下发前再补也行' }}</span>
          <span class="tc-chevron" :class="{ 'is-open': moreOpen }">▸</span>
        </button>
        <Transition name="tc-fold">
          <div v-if="moreOpen" class="tc-more-body">
            <label class="tc-label" for="create-content">任务正文</label>
            <textarea id="create-content" v-model="content" class="tc-input tc-area" rows="5" placeholder="要做什么、背景与约束"></textarea>
            <label class="tc-label" for="create-acceptance">验收判据（每行一条）</label>
            <textarea id="create-acceptance" v-model="acceptance" class="tc-input tc-area" rows="3" placeholder="- [ ] 可被命令或界面判定的结论"></textarea>
            <label class="tc-label" for="create-verify">验证命令（每行一条）</label>
            <textarea id="create-verify" v-model="verification" class="tc-input tc-area" rows="2" placeholder="dotnet test --filter ~TodoTracker"></textarea>
          </div>
        </Transition>
      </section>
    </div>

    <footer class="tc-foot">
      <p v-if="!title.trim()" id="create-hint" class="tc-hint" data-test="create-hint">填写标题后才能创建</p>
      <span class="tc-spacer"></span>
      <button type="button" class="tc-cancel" @click="close">取消</button>
      <ElButton native-type="submit" type="primary" class="tc-submit" data-test="create-submit" :disabled="!canSubmit" :aria-describedby="title.trim() ? undefined : 'create-hint'">
        {{ busy ? '创建中…' : '创建' }}
      </ElButton>
    </footer>
  </form>
</template>

<style scoped>
.tc {
  height: 100%;
  display: flex;
  flex-direction: column;
  background: var(--el-bg-color);
  color: var(--el-text-color-primary);
}
.tc-head {
  position: relative;
  display: flex;
  align-items: flex-start;
  gap: 12px;
  padding: 16px 44px 12px 16px;
  border-bottom: 1px solid var(--el-border-color-lighter);
  flex-shrink: 0;
}
.tc-head h2 { margin: 0; font-size: 18px; font-weight: 700; line-height: 1.3; }
.tc-head p { margin: 4px 0 0; font-size: 12px; line-height: 1.6; color: var(--el-text-color-secondary); }
.tc-close {
  position: absolute; top: 12px; right: 12px;
  border: 0; background: transparent; font-size: 18px; line-height: 1;
  color: var(--el-text-color-secondary); cursor: pointer;
}
.tc-scroll {
  flex: 1; min-height: 0; overflow: auto;
  display: flex; flex-direction: column; gap: 6px;
  padding: 14px 16px 18px;
}
.tc-scroll > * { flex-shrink: 0; }
.tc-label { margin-top: 8px; font-size: 12px; color: var(--el-text-color-secondary); }
.tc-input {
  width: 100%; box-sizing: border-box;
  border: 1px solid var(--el-border-color);
  background: var(--el-bg-color); color: var(--el-text-color-primary);
  border-radius: var(--el-border-radius-base, 4px);
  padding: 7px 10px; font-size: 13px; line-height: 1.5;
}
.tc-title { font-size: 15px; font-weight: 600; padding: 8px 10px; }
.tc-area { resize: vertical; min-height: 52px; font-family: ui-monospace, Menlo, Consolas, monospace; font-size: 12px; }
.tc-project { width: 100%; }
.tc-note { margin: 0; font-size: 12px; line-height: 1.6; color: var(--el-text-color-secondary); }
.tc-split { display: flex; flex-direction: column; gap: 6px; }
.tc-grow { flex: 1; min-width: 0; }
.tc-opt-name {
  display: block; font-size: 12px; line-height: 1.4; color: var(--el-text-color-primary);
  overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
}
.tc-opt-root {
  display: block; font-size: 10px; line-height: 1.4; color: var(--el-text-color-placeholder);
  overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
}
.tc-more {
  margin-top: 10px;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 4px);
  overflow: hidden;
}
.tc-more-head {
  width: 100%; display: flex; align-items: center; gap: 8px;
  padding: 10px 12px; border: 0; background: var(--el-fill-color-lighter);
  color: var(--el-text-color-primary); cursor: pointer; text-align: left; font-size: 13px; font-weight: 600;
}
.tc-more-head:hover { background: var(--el-fill-color); }
.tc-more-preview {
  margin-left: auto; font-size: 12px; font-weight: 400; color: var(--el-text-color-secondary);
}
.tc-chevron { font-size: 12px; color: var(--el-text-color-secondary); transition: transform 160ms cubic-bezier(0.22, 1, 0.36, 1); }
.tc-chevron.is-open { transform: rotate(90deg); }
.tc-more-body { display: flex; flex-direction: column; gap: 6px; padding: 0 12px 12px; }
.tc-foot {
  flex-shrink: 0; display: flex; align-items: center; gap: 8px; flex-wrap: wrap;
  padding: 12px 16px; border-top: 1px solid var(--el-border-color-lighter);
}
.tc-hint { margin: 0; font-size: 12px; color: var(--el-text-color-secondary); }
.tc-spacer { flex: 1; }
.tc-cancel {
  border: 1px solid var(--el-border-color); background: var(--el-bg-color);
  color: var(--el-text-color-regular); border-radius: var(--el-border-radius-base, 4px);
  padding: 6px 12px; font-size: 13px; cursor: pointer;
}
.tc-submit:active:not(:disabled) { transform: translateY(1px); }
.tc-fold-enter-active { transition: opacity 160ms cubic-bezier(0.22, 1, 0.36, 1), transform 160ms cubic-bezier(0.22, 1, 0.36, 1); }
.tc-fold-leave-active { transition: opacity 110ms ease-in, transform 110ms ease-in; }
.tc-fold-enter-from, .tc-fold-leave-to { opacity: 0; transform: translateY(-6px); }
@media (prefers-reduced-motion: reduce) {
  .tc-chevron, .tc-fold-enter-active, .tc-fold-leave-active { transition: none; }
  .tc-submit:active { transform: none; }
}
</style>
