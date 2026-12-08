<script setup lang="ts">
/**
 * 预算面板：CRUD + 实时达成率。
 *
 * 超支以**页面内横幅**呈现（FR-3.6），**不发通知**——
 * 观测类信息不该打断用户，通知权留给业务事件。
 */
import { onMounted, ref } from 'vue'
import { ElButton, ElInput, ElInputNumber, ElOption, ElSelect } from 'element-plus'
import { confirmAction } from '../confirm'
import { costApi, type BudgetItem } from '../http'

interface Achievement {
  name: string
  scope: string
  target: string
  period: string
  limitAmount: number
  achievement: {
    usedAmount: number
    remaining: number
    usageRatio: number
    level: 'Ok' | 'Warning' | 'Exceeded'
    shouldAlert: boolean
  }
}

const rows = ref<BudgetItem[]>([])
const achievement = ref<Achievement[]>([])
const error = ref('')

const draft = ref({ name: '', scope: 'global', target: '', limitAmount: 100, period: 'month', alertThreshold: 0.8 })
const editing = ref<string | null>(null)

async function load() {
  error.value = ''
  try {
    rows.value = await costApi.listBudgets()
    achievement.value = (await costApi.budgetAchievement()) as Achievement[]
  } catch (ex) {
    error.value = (ex as Error).message
  }
}

async function submit() {
  if (!draft.value.name.trim()) {
    error.value = '请填写规则名'
    return
  }
  if (draft.value.scope !== 'global' && !draft.value.target.trim()) {
    error.value = '非全局规则须填写目标'
    return
  }
  error.value = ''
  try {
    if (editing.value) await costApi.updateBudget({ ...draft.value, name: editing.value })
    else await costApi.createBudget({ ...draft.value })
    editing.value = null
    draft.value = { name: '', scope: 'global', target: '', limitAmount: 100, period: 'month', alertThreshold: 0.8 }
    await load()
  } catch (ex) {
    error.value = (ex as Error).message
  }
}

async function remove(name: string) {
  const ok = await confirmAction({
    title: '删除预算',
    message: `删除预算「${name}」？`,
    confirmText: '删除',
    danger: true,
  })
  if (!ok) return
  error.value = ''
  try {
    await costApi.deleteBudget(name)
    await load()
  } catch (ex) {
    error.value = (ex as Error).message
  }
}

function pct(v: number) {
  return `${(v * 100).toFixed(1)}%`
}

onMounted(load)
</script>

<template>
  <section class="panel">
    <p v-if="error" class="panel__error">{{ error }}</p>

    <!-- 超支/预警横幅：页面内呈现，不发通知 -->
    <aside v-for="a in achievement.filter(x => x.achievement.shouldAlert)" :key="a.name" class="banner"
      :class="a.achievement.level === 'Exceeded' ? 'banner--over' : 'banner--warn'">
      <strong>{{ a.name }}</strong>
      已用 {{ a.achievement.usedAmount }} / 限额 {{ a.limitAmount }}（{{ pct(a.achievement.usageRatio) }}）
      <span v-if="a.achievement.level === 'Exceeded'">—— 已超支</span>
    </aside>

    <form class="panel__form" @submit.prevent="submit">
      <ElInput v-model="draft.name" class="panel__field panel__field--name" placeholder="规则名" :disabled="!!editing" />
      <ElSelect v-model="draft.scope" class="panel__field" placeholder="作用域">
        <ElOption label="全局" value="global" />
        <ElOption label="按模型" value="model" />
        <ElOption label="按供应商" value="provider" />
      </ElSelect>
      <ElInput
        v-if="draft.scope !== 'global'"
        v-model="draft.target"
        class="panel__field panel__field--target"
        placeholder="目标（模型/供应商名）"
      />
      <ElInputNumber v-model="draft.limitAmount" class="panel__field" :min="0" :step="0.01" placeholder="限额" />
      <ElSelect v-model="draft.period" class="panel__field" placeholder="周期">
        <ElOption label="日" value="day" />
        <ElOption label="月" value="month" />
        <ElOption label="季" value="quarter" />
        <ElOption label="年" value="year" />
        <ElOption label="全部" value="all" />
      </ElSelect>
      <ElInputNumber v-model="draft.alertThreshold" class="panel__field" :min="0.01" :max="1" :step="0.05" placeholder="预警比例" />
      <ElButton type="primary" native-type="submit">{{ editing ? '更新' : '新增' }}</ElButton>
      <ElButton v-if="editing" text @click="editing = null">取消</ElButton>
    </form>

    <table>
      <thead>
        <tr><th>规则</th><th>作用域</th><th>目标</th><th>周期</th><th>限额</th><th>预警比</th><th>已用</th><th></th></tr>
      </thead>
      <tbody>
        <tr v-for="b in rows" :key="b.name">
          <td>{{ b.name }}</td>
          <td>{{ b.scope }}</td>
          <td>{{ b.target || '—' }}</td>
          <td>{{ b.period }}</td>
          <td>{{ b.limitAmount }}</td>
          <td>{{ pct(b.alertThreshold) }}</td>
          <td>
            <template v-if="achievement.find(a => a.name === b.name)">
              {{ achievement.find(a => a.name === b.name)!.achievement.usedAmount }}
            </template>
            <template v-else>—</template>
          </td>
          <td>
            <ElButton text size="small" @click="editing = b.name; draft = {
              name: b.name, scope: b.scope, target: b.target,
              limitAmount: b.limitAmount, period: b.period, alertThreshold: b.alertThreshold }">编辑</ElButton>
            <ElButton type="danger" text size="small" @click="remove(b.name)">删除</ElButton>
          </td>
        </tr>
        <tr v-if="!rows.length"><td colspan="8">尚无预算规则</td></tr>
      </tbody>
    </table>
  </section>
</template>

<style scoped>
.panel { display: flex; flex-direction: column; gap: 10px; }
.panel__error { color: var(--el-color-danger); }
.panel__form { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
.panel__field { width: 120px; }
.panel__field--name { width: 140px; }
.panel__field--target { width: 180px; }
.banner { border-radius: 4px; padding: 8px 12px; font-size: 13px; border: 1px solid transparent; }
.banner--warn { background: var(--el-color-warning-light-9); color: var(--el-color-warning); }
.banner--over { background: var(--el-color-danger-light-9); color: var(--el-color-danger); }
table { width: 100%; border-collapse: collapse; font-size: 13px; }
th, td { text-align: left; padding: 4px 6px; border-bottom: 1px solid var(--el-border-color-lighter); }
</style>