<template>
  <!-- 执行记录面板（029 计划驱动执行，tasks.md T025）：
       Run 列表（状态徽标）+ Run 详情（步骤时间线、入参出参、卡住原因）+ 操作按钮。
       以 ElDialog 呈现（宿主共享桥已导出 ElDialog，插件模板显式 import 经 import map 解析）。 -->
  <ElDialog
    :model-value="visible"
    title="执行记录"
    width="820px"
    top="6vh"
    @update:model-value="(v) => $emit('update:visible', v)"
  >
    <div class="rrp">
      <!-- 左：Run 列表（当前会话，按时间倒序） -->
      <aside class="rrp__list">
        <!-- FR-3 目标模式：新建执行（普通 / 目标两态；事件行即时追加） -->
        <div class="rrp__new">
          <ElInput
            v-model="newTask"
            type="textarea"
            :rows="2"
            placeholder="输入任务，点「开始执行」…"
            :disabled="launching"
          />
          <ElCheckbox v-model="goalMode" :disabled="launching" class="rrp__new-check">
            按目标执行（直到验收达标）
          </ElCheckbox>
          <template v-if="goalMode">
            <ElInput
              v-model="criteriaText"
              type="textarea"
              :rows="3"
              placeholder="验收标准，每行一条（达标后才收束）…"
              :disabled="launching"
            />
            <div class="rrp__new-row">
              <span class="rrp__new-label">最大评估轮数</span>
              <ElInputNumber v-model="maxRounds" :min="1" :max="10" :disabled="launching" />
            </div>
            <p v-if="parsedCriteria.length === 0" class="rrp__new-hint">未填验收标准，将按普通执行</p>
          </template>
          <div class="rrp__new-actions">
            <ElButton
              type="primary"
              size="small"
              :loading="launching"
              :disabled="!newTask.trim() || !activeAgentId"
              @click="onLaunch"
            >开始执行</ElButton>
          </div>
          <!-- 运行事件行（goal_round_started / goal_evaluated / step / done / stuck） -->
          <div v-if="liveEvents.length" class="rrp__live">
            <p v-for="(l, i) in liveEvents" :key="i" class="rrp__live-line">{{ l }}</p>
          </div>
        </div>
        <div class="rrp__list-head">
          <span class="rrp__list-title">运行记录</span>
          <el-button text class="rrp__reload" title="刷新" @click="reloadList()">
            <Refresh :size="12" class="rrp__ico" />
          </el-button>
        </div>
        <ElScrollbar class="rrp__list-body">
          <button
            v-for="r in runs"
            :key="r.id"
            type="button"
            class="rrp__run"
            :class="{ 'rrp__run--on': selected?.id === r.id }"
            @click="openRun(r.id)"
          >
            <span class="rrp__run-badge" :class="`rrp__run-badge--${runStatusName(r.status)}`">{{ runStatusText(r.status) }}</span>
            <span class="rrp__run-task">{{ r.taskInput }}</span>
            <span class="rrp__run-meta">
              {{ r.stepCount ?? 0 }} 步{{ r.totalTokens ? ` · ${r.totalTokens} tok` : '' }}
            </span>
          </button>
          <p v-if="runs.length === 0" class="rrp__empty">
            当前会话暂无执行记录。使用「计划任务」模式的 Agent 发送任务后会自动生成。
          </p>
        </ElScrollbar>
      </aside>

      <!-- 右：Run 详情（步骤时间线 + 入参出参 + 卡住原因 + 操作） -->
      <main class="rrp__detail">
        <template v-if="selected">
          <div class="rrp__detail-head">
            <span class="rrp__detail-status" :class="`rrp__detail-status--${runStatusName(selected.status)}`">
              {{ runStatusText(selected.status) }}
            </span>
            <span class="rrp__detail-id">#{{ selected.id }}</span>
            <span class="rrp__detail-time">{{ fmtTime(selected.createTime) }}</span>
          </div>

          <!-- 卡住原因 / 失败原因 -->
          <div v-if="selected.stuckReason" class="rrp__stuck">
            <WarningFilled :size="12" class="rrp__ico" />
            <span>{{ selected.stuckReason }}</span>
          </div>

          <!-- B2③：Run 结果收据（终态冻结：改了哪些文件 / 跑了什么验证 / 证据计数；缺席则整块不渲染） -->
          <div v-if="receipt" class="rrp__receipt">
            <div class="rrp__receipt-head">
              <span class="rrp__receipt-title">结果收据</span>
              <span
                class="rrp__receipt-status"
                :class="`rrp__receipt-status--${receipt.status.toLowerCase()}`"
              >{{ receiptStatusText(receipt.status) }}</span>
              <span
                v-if="verifyBadge"
                class="rrp__receipt-verify"
                :class="`rrp__receipt-verify--${verifyBadge.label}`"
              >{{ verifyBadge.text }}</span>
            </div>
            <p v-if="receipt.summary" class="rrp__receipt-summary">{{ receipt.summary }}</p>
            <div v-if="verifyItems.length" class="rrp__receipt-verifies">
              <div v-for="(v, vi) in verifyItems" :key="vi" class="rrp__receipt-verify-item">
                <span class="rrp__receipt-tick" :class="v.passed ? 'rrp__receipt-tick--ok' : 'rrp__receipt-tick--fail'">{{ v.passed ? '✓' : '✗' }}</span>
                <span class="rrp__receipt-verify-text">{{ v.text }}</span>
                <span class="rrp__receipt-verify-detail">{{ v.detail }}</span>
              </div>
            </div>
            <div v-if="receipt.filesChanged.length" class="rrp__receipt-files">
              <span class="rrp__label">改动文件</span>
              <span
                v-for="(f, fi) in receipt.filesChanged"
                :key="fi"
                class="rrp__receipt-file"
                :title="f.path"
              >
                <span class="rrp__receipt-file-change">{{ f.change }}</span>{{ shortPath(f.path) }}
              </span>
            </div>
            <p class="rrp__receipt-meta">
              工具 {{ receipt.toolOkCount }}/{{ receipt.toolCallCount }} 成功<template v-if="receipt.frozenAt"> · 冻结于 {{ fmtTime(receipt.frozenAt) }}</template>
            </p>
          </div>

          <!-- B9-3：规划过程（plan:{runId} scratch 会话只读投影；自动生成徽标 / 规则回退徽标 / 原始日志切换） -->
          <div class="rrp__plan">
            <div class="rrp__plan-head">
              <el-button text class="rrp__plan-toggle" @click="planOpen = !planOpen">
                <span class="rrp__plan-title">规划过程</span>
                <span
                  v-if="selected.status !== 1"
                  class="rrp__plan-badge"
                  :class="planGenerated ? 'rrp__plan-badge--auto' : 'rrp__plan-badge--fallback'"
                >{{ planGenerated ? '自动生成' : '规则回退' }}</span>
                <span class="rrp__plan-arrow">{{ planOpen ? '▾' : '▸' }}</span>
              </el-button>
              <el-button text size="small" v-if="planEntries.length"
                
                class="rrp__plan-raw"
                @click="showRaw = !showRaw">{{ showRaw ? '投影视图' : '查看原始日志' }}</el-button>
            </div>
            <ElScrollbar v-if="planOpen" class="rrp__plan-body">
              <p v-if="planLoading" class="rrp__empty">加载规划过程…</p>
              <p v-else-if="!planEntries.length" class="rrp__empty">无规划会话日志（该 Run 走规则回退或规划会话已清理）。</p>
              <template v-else-if="!showRaw">
                <div v-for="entry in planEntries" :key="entry.id" class="rrp__plan-entry">
                  <span class="rrp__plan-role" :class="`rrp__plan-role--${entry.role}`">{{ planRoleLabel(entry.role) }}</span>
                  <pre class="rrp__pre">{{ entry.content }}</pre>
                </div>
              </template>
              <pre v-else class="rrp__pre rrp__pre--raw">{{ planRawText }}</pre>
            </ElScrollbar>
          </div>

          <!-- 步骤时间线 -->
          <div class="rrp__steps">
            <div
              v-for="s in steps"
              :key="s.id"
              class="rrp__step"
              :class="{ 'rrp__step--current': s.stepIndex === selected.currentStepIndex }"
            >
              <div class="rrp__step-row">
                <span class="rrp__step-ico" :class="`rrp__step-ico--${stepStatusName(s.status)}`">
                  <Clock v-if="stepStatusName(s.status) === 'pending'" :size="12" class="rrp__ico" />
                  <Loading v-else-if="stepStatusName(s.status) === 'running'" :size="12" class="rrp__ico rrp__ico--spin" />
                  <CircleCheck v-else-if="stepStatusName(s.status) === 'completed'" :size="12" class="rrp__ico" />
                  <Right v-else-if="stepStatusName(s.status) === 'skipped'" :size="12" class="rrp__ico" />
                  <WarningFilled v-else-if="stepStatusName(s.status) === 'stuck'" :size="12" class="rrp__ico" />
                  <CircleClose v-else :size="12" class="rrp__ico" />
                </span>
                <span class="rrp__step-idx">{{ s.stepIndex + 1 }}</span>
                <span class="rrp__step-name">{{ s.name || `步骤 ${s.stepIndex + 1}` }}</span>
                <span class="rrp__step-status" :class="`rrp__step-status--${stepStatusName(s.status)}`">{{ stepStatusText(s.status) }}</span>
                <span v-if="s.durationMs != null" class="rrp__step-dur">{{ (s.durationMs / 1000).toFixed(1) }}s</span>
              </div>
              <!-- 展开详情：目标 / 入参 / 出参 / 卡住原因 / 人工介入 -->
              <div v-if="stepDetailVisible(s)" class="rrp__step-detail">
                <p v-if="s.objective" class="rrp__line"><span class="rrp__label">目标</span>{{ s.objective }}</p>
                <p v-if="s.stuckReason" class="rrp__line rrp__line--stuck">
                  <span class="rrp__label">卡住</span>{{ s.stuckReason }}
                </p>
                <p v-if="s.humanNote" class="rrp__line rrp__line--human">
                  <span class="rrp__label">批注</span>{{ s.humanNote }}
                </p>
                <p v-if="s.humanOverride" class="rrp__line rrp__line--human">
                  <span class="rrp__label">补位</span>{{ s.humanOverride }}
                </p>
                <pre v-if="s.inputJson" class="rrp__pre"><span class="rrp__label">入参</span>{{ s.inputJson }}</pre>
                <pre v-if="s.outputJson" class="rrp__pre"><span class="rrp__label">出参</span>{{ s.outputJson }}</pre>
                <!-- 工具调用轨迹（AgentStepRun.ToolCallsJson 落库，029 既已落库，本次补渲染） -->
                <div v-if="stepToolCalls(s).length" class="rrp__toolcalls">
                  <span class="rrp__label">工具调用</span>
                  <div v-for="(t, ti) in stepToolCalls(s)" :key="ti" class="rrp__toolcall">
                    <span class="rrp__toolcall-name">{{ t.name }}</span>
                    <span class="rrp__toolcall-badge" :class="t.success ? 'rrp__toolcall-badge--ok' : 'rrp__toolcall-badge--fail'">{{ t.success ? '成功' : '失败' }}</span>
                    <pre v-if="t.args" class="rrp__pre"><span class="rrp__label">参数</span>{{ t.args }}</pre>
                    <pre v-if="t.result" class="rrp__pre"><span class="rrp__label">结果</span>{{ t.result }}</pre>
                  </div>
                </div>
                <p v-if="s.retryCount" class="rrp__line rrp__line--meta">重试 {{ s.retryCount }} 次</p>
              </div>
            </div>
          </div>
          <p v-if="steps.length === 0" class="rrp__empty">该 Run 暂无步骤明细。</p>

          <!-- 操作按钮：继续 / 重开 / 跳过 / 补位 / 取消 -->
          <div class="rrp__actions">
            <ElButton size="small" :disabled="!canResume" :loading="acting === 'resume'" @click="onResume">
              <RefreshRight :size="12" class="rrp__ico" />继续
            </ElButton>
            <ElButton size="small" :loading="acting === 'restart'" @click="onRestart">
              <Refresh :size="12" class="rrp__ico" />重开
            </ElButton>
            <ElButton size="small" :disabled="!canIntervene" :loading="acting === 'skip'" @click="onSkip">
              <Right :size="12" class="rrp__ico" />跳过
            </ElButton>
            <ElButton size="small" :disabled="!canIntervene" :loading="acting === 'override'" @click="onOverride">
              <EditPen :size="12" class="rrp__ico" />补位
            </ElButton>
            <span class="rrp__actions-spacer"></span>
            <ElButton size="small" :disabled="!canCancel" :loading="acting === 'cancel'" @click="onCancel">
              <CircleClose :size="12" class="rrp__ico" />取消
            </ElButton>
          </div>
        </template>
        <div v-else class="rrp__empty rrp__empty--center">从左侧选择一条运行记录查看详情</div>
      </main>
    </div>
  </ElDialog>
</template>

<script setup lang="ts">
/**
 * 执行记录面板（029，tasks.md T025）。
 *
 * 数据：全部来自 AgentRunsController 真实 API（零 mock）：
 * - 列表：GET /api/ai-agent/runs?sessionId=…（打开/刷新时加载）
 * - 详情：GET /api/ai-agent/runs/{id}（点击 Run 加载，含步骤明细）
 * - 操作：resume（继续）/ restart（重开）/ cancel（取消）/ PATCH steps/{index}（跳过/补位）
 *
 * 状态流转：resume 走 SSE 流式（复用 AiAgentView 的计划驱动流），本面板只负责
 * 记录查询与人工介入；确认/补位走 confirm.ts + toast.ts（EP MessageBox / Message）。
 */
import { computed, ref, watch } from 'vue'
import { ElButton, ElCheckbox, ElDialog, ElInput, ElInputNumber, ElScrollbar } from 'element-plus'
import { confirmAction, promptTextarea } from '../confirm'
import { showFailure, showToast } from '../toast'
import {
  CircleCheck,
  CircleClose,
  Clock,
  EditPen,
  Loading,
  Refresh,
  RefreshRight,
  Right,
  WarningFilled,
} from '@element-plus/icons-vue'
import {
  cancelRun,
  getChatHistory,
  getRunDetail,
  interveneRun,
  listRuns,
  restartRun,
  resumeAgentRun,
  streamAgentRun,
  type AgentRunDto,
  type AgentStepRunDto,
  type ChatHistoryItem,
} from '../http'
import { runStatusName, stepStatusName, VERIFY_STATUS_NAMES, type RunResultReceipt, type RunVerifyReport } from '../types'
import { runStatusText } from '../runStatusLabels'

const props = defineProps<{
  /** 面板是否打开。 */
  visible: boolean
  /** 当前聊天会话 id（Run 列表按会话过滤）。 */
  sessionId: string
  /** 当前激活 Agent id（新建执行用；空则禁用开始按钮）。 */
  activeAgentId?: string
  /** 深链要打开的计划 Run。列表刷新完再选中，避免被刷新清掉。 */
  initialRunId?: number
}>()

const emit = defineEmits<{
  (e: 'update:visible', v: boolean): void
}>()

/** Run 列表。 */
const runs = ref<AgentRunDto[]>([])
/** 当前选中的 Run。 */
const selected = ref<AgentRunDto | null>(null)
/** 当前选中 Run 的步骤明细。 */
const steps = ref<AgentStepRunDto[]>([])
/** 正在执行的操作（用于按钮 loading 与互斥）。 */
const acting = ref<'resume' | 'restart' | 'skip' | 'override' | 'cancel' | ''>('')
const loadingList = ref(false)

/* ---- B2③：Run 结果收据 + Verify 阶段（resultReceipt / verifyReport JSON 宽松解析，坏数据 = 不渲染） ---- */

/** 宽松 JSON 解析：缺席/坏数据一律 null（收据块整体不渲染，绝不因半截 JSON 白屏）。 */
function parseLoose<T>(raw?: string | null): T | null {
  if (!raw) return null
  try {
    return JSON.parse(raw) as T
  } catch {
    return null
  }
}

/** 冻结收据（终态一次写入）。 */
const receipt = computed<RunResultReceipt | null>(() => parseLoose<RunResultReceipt>(selected.value?.resultReceipt))

/** Verify 阶段报告（逐条判据结论）。 */
const verifyReport = computed<RunVerifyReport | null>(() => parseLoose<RunVerifyReport>(selected.value?.verifyReport))

/** 验收明细优先取报告；报告缺席时回退收据随行的 verifications（同一来源两份快照）。 */
const verifyItems = computed(() => verifyReport.value?.items ?? receipt.value?.verifications ?? [])

/** Verify 徽标：passed/failed/pending；未配置（none/缺字段）→ null 不渲染。 */
const verifyBadge = computed<{ label: string; text: string } | null>(() => {
  const name =
    verifyReport.value?.status?.toLowerCase() ??
    (selected.value?.verifyStatus != null ? VERIFY_STATUS_NAMES[selected.value.verifyStatus] : null)
  if (!name || name === 'none') return null
  const text = name === 'passed' ? '验收通过' : name === 'failed' ? '验收未通过' : '待验收'
  return { label: name, text }
})

/** 收据状态词 → 中文（Completed/Stuck/Failed/Cancelled 如实展示）。 */
function receiptStatusText(status: string): string {
  switch (status.toLowerCase()) {
    case 'completed': return '已完成'
    case 'stuck': return '已卡住'
    case 'failed': return '已失败'
    case 'cancelled': return '已取消'
    default: return status
  }
}

/** 文件 chip 短路径：保留最后两级目录 + 文件名，完整路径进 title。 */
function shortPath(path: string): string {
  const parts = path.split(/[\\/]/).filter(Boolean)
  return parts.length <= 3 ? parts.join('/') : '…/' + parts.slice(-2).join('/')
}

/* ---- FR-3 目标模式：新建执行（普通 / 目标两态） ---- */
const newTask = ref('')
const goalMode = ref(false)
const criteriaText = ref('')
const maxRounds = ref(3)
const launching = ref(false)
/** 运行事件行（含 goal_round_started / goal_evaluated，即时追加）。 */
const liveEvents = ref<string[]>([])

/** 验收标准：非空行去空格；0 条 = 目标模式退化为普通执行（02-spec FR-3 UI）。 */
const parsedCriteria = computed(() =>
  criteriaText.value
    .split('\n')
    .map((s) => s.trim())
    .filter(Boolean),
)

/** 新建执行：SSE 直连（面板内起流），事件行追加；结束刷新列表并选中新 Run。 */
async function onLaunch() {
  const task = newTask.value.trim()
  const agentId = props.activeAgentId
  if (!task || !agentId || launching.value) return
  launching.value = true
  liveEvents.value = []
  let runId = 0
  try {
    await streamAgentRun(
      {
        sessionId: props.sessionId || undefined,
        agentId,
        taskInput: task,
        ...(goalMode.value && parsedCriteria.value.length > 0
          ? { successCriteria: parsedCriteria.value, maxGoalRounds: maxRounds.value }
          : {}),
      },
      {
        onPlanCreated: (p) => {
          runId = Number((p?.plan as { runId?: number } | undefined)?.runId) || runId
          liveEvents.value.push('已生成执行计划')
        },
        onStepStarted: (p) => liveEvents.value.push(`步骤 ${p.stepIndex + 1} 开始`),
        onStepCompleted: (p) => liveEvents.value.push(`步骤 ${p.stepIndex + 1} 完成`),
        onGoalRoundStarted: (p) =>
          liveEvents.value.push(`目标评估 第 ${p.round}/${p.maxRounds} 轮`), 
        onGoalEvaluated: (p) =>
          liveEvents.value.push(
            p.achieved
              ? `第 ${p.round} 轮评估：达标${p.summary ? ` — ${p.summary}` : ''}`
              : `第 ${p.round} 轮评估：未达成${p.missing?.length ? ` — ${p.missing.join('；')}` : ''}`,
          ),
        onRunStuck: (p) =>
          liveEvents.value.push(`已暂停等待人工处理${p.reason ? `：${p.reason}` : ''}`),
        onDone: () => liveEvents.value.push('执行完成'),
        onError: (msg) => liveEvents.value.push(`出错：${msg}`),
      },
    )
  } catch (e) {
    liveEvents.value.push(`连接失败：${e instanceof Error ? e.message : String(e)}`)
  } finally {
    launching.value = false
    await reloadList()
    if (runId > 0) void openRun(runId)
  }
}

/* ---- 打开/关闭时刷新 ---- */
watch(
  () => props.visible,
  (v) => {
    if (!v) return
    void reloadList().then(() => {
      if (props.initialRunId && props.initialRunId > 0) void openRun(props.initialRunId)
    })
  },
)

/** 加载 Run 列表（当前会话，取最近 50 条）。 */
async function reloadList() {
  loadingList.value = true
  try {
    const data = await listRuns(props.sessionId || undefined, undefined, 1, 50)
    runs.value = data?.items ?? []
    // 若当前选中项仍在列表则保留，否则清空选中
    if (selected.value && !runs.value.some((r) => r.id === selected.value?.id)) {
      selected.value = null
      steps.value = []
    }
  } catch {
    runs.value = []
  } finally {
    loadingList.value = false
  }
}

/** 点击 Run：加载详情（含步骤）+ 规划过程（plan:{runId} 会话投影）。 */
async function openRun(id: number) {
  selected.value = runs.value.find((r) => r.id === id) ?? null
  steps.value = []
  planEntries.value = []
  void loadPlanSession(id)
  try {
    const data = await getRunDetail(id)
    if (data?.run) selected.value = data.run
    steps.value = data?.steps ?? []
  } catch (e) {
    showFailure('加载 Run 详情', e)
  }
}

/* ---- B9-3：规划过程（plan:{runId} scratch 会话只读投影） ---- */
const planEntries = ref<ChatHistoryItem[]>([])
const planLoading = ref(false)
const planOpen = ref(false)
const showRaw = ref(false)

/** 规划会话有日志 → 自动生成；无（回退/清理）→ 规则回退。 */
const planGenerated = computed(() => planEntries.value.length > 0)

/** 原始日志视图：历史条目的原样 JSON 行（对齐 ChatRecordDetail raw 视图语义）。 */
const planRawText = computed(() =>
  planEntries.value.map((e) => JSON.stringify({ role: e.role, content: e.content, createTime: e.createTime })).join('\n'),
)

async function loadPlanSession(runId: number) {
  planLoading.value = true
  try {
    const data = await getChatHistory(`plan:${runId}`)
    planEntries.value = data ?? []
  } catch {
    planEntries.value = [] // 规划会话不存在（规则回退）属常态，静默降级为「规则回退」徽标
  } finally {
    planLoading.value = false
  }
}

/** 规划会话角色 → 展示标签（映射照 B9-3 方案：user→原始任务 / assistant→规划思考 / tool→工具结果）。 */
function planRoleLabel(role: string): string {
  switch (role) {
    case 'user':
      return '原始任务'
    case 'assistant':
      return '规划思考'
    case 'tool':
      return '工具结果'
    case 'system':
      return '系统'
    default:
      return role
  }
}

/* ---- 状态派生（按钮可用性） ---- */
const canResume = computed(
  () => !!selected.value && (runStatusName(selected.value.status) === 'stuck' || runStatusName(selected.value.status) === 'failed'),
)
const canIntervene = computed(
  () => !!selected.value && (runStatusName(selected.value.status) === 'stuck' || runStatusName(selected.value.status) === 'running'),
)
const canCancel = computed(
  () =>
    !!selected.value &&
    !['completed', 'failed', 'cancelled'].includes(runStatusName(selected.value.status)),
)

/* ---- 操作 ---- */
/**
 * 继续：面板内起 resume SSE 流（POST runs/{id}/resume，仅 Stuck/Failed）。
 * 与新建执行同模式（onLaunch）：事件行即时追加到 liveEvents，结束后刷新列表与详情；
 * 面板保持打开，方便直接看到恢复后的步骤推进。
 */
async function onResume() {
  const run = selected.value
  if (!run || acting.value) return
  acting.value = 'resume'
  liveEvents.value = []
  try {
    await resumeAgentRun(run.id, {
      onPlanCreated: () => liveEvents.value.push('已恢复执行（从当前步骤继续）'),
      onStepStarted: (p) => liveEvents.value.push(`步骤 ${p.stepIndex + 1} 开始`),
      onStepCompleted: (p) => liveEvents.value.push(`步骤 ${p.stepIndex + 1} 完成`),
      onGoalRoundStarted: (p) =>
        liveEvents.value.push(`目标评估 第 ${p.round}/${p.maxRounds} 轮`),
      onGoalEvaluated: (p) =>
        liveEvents.value.push(
          p.achieved
            ? `第 ${p.round} 轮评估：达标${p.summary ? ` — ${p.summary}` : ''}`
            : `第 ${p.round} 轮评估：未达成${p.missing?.length ? ` — ${p.missing.join('；')}` : ''}`,
        ),
      onRunStuck: (p) =>
        liveEvents.value.push(`已暂停等待人工处理${p.reason ? `：${p.reason}` : ''}`),
      onDone: () => liveEvents.value.push('执行完成'),
      onError: (msg) => liveEvents.value.push(`出错：${msg}`),
    })
  } catch (e) {
    liveEvents.value.push(`恢复失败：${e instanceof Error ? e.message : String(e)}`)
  } finally {
    acting.value = ''
    await reloadList()
    void openRun(run.id)
  }
}

/** 重开：以同 Plan 新建 Run 从头执行。 */
async function onRestart() {
  if (!selected.value) return
  acting.value = 'restart'
  try {
    const res = await restartRun(selected.value.id)
    if (res?.success) {
      showToast('已重开，新 Run 已创建', 'success')
      emit('update:visible', false)
    } else {
      showToast('重开失败', 'error')
    }
  } catch (e) {
    showFailure('重开', e)
  } finally {
    acting.value = ''
  }
}

/** 跳过当前卡住/待执行步骤。 */
async function onSkip() {
  const run = selected.value
  if (!run) return
  const idx = run.currentStepIndex ?? steps.value.find((s) => stepStatusName(s.status) === 'stuck')?.stepIndex ?? 0
  const skipOk = await confirmAction({
    title: '跳过确认',
    message: `确定跳过步骤 ${idx + 1} 吗？该步骤标记为「已跳过」，Run 继续推进。`,
    confirmText: '跳过',
    cancelText: '取消',
    danger: true,
  })
  if (!skipOk) return
  acting.value = 'skip'
  try {
    const res = await interveneRun(run.id, idx, { action: 'skip' })
    showToast(`已跳过步骤 ${idx + 1}`, 'success')
    await openRun(run.id)
  } catch (e) {
    showFailure('跳过', e)
  } finally {
    acting.value = ''
  }
}

/** 补位：人工产出覆盖当前步骤（跳过 LLM）。 */
async function onOverride() {
  const run = selected.value
  if (!run) return
  const idx = run.currentStepIndex ?? steps.value.find((s) => stepStatusName(s.status) === 'stuck')?.stepIndex ?? 0
  const output = await promptTextarea({
    title: `补位步骤 ${idx + 1}`,
    message: '输入人工补位产出（将直接作为该步骤结果并继续执行）：',
    placeholder: '人工产出内容…',
    confirmText: '补位',
    cancelText: '取消',
  })
  if (!output) return
  acting.value = 'override'
  try {
    await interveneRun(run.id, idx, { action: 'override', output })
    showToast(`步骤 ${idx + 1} 已补位`, 'success')
    await openRun(run.id)
  } catch (e) {
    showFailure('补位', e)
  } finally {
    acting.value = ''
  }
}

/** 取消 Run。 */
async function onCancel() {
  const run = selected.value
  if (!run) return
  const cancelOk = await confirmAction({
    title: '取消确认',
    message: '确定取消该 Run 吗？',
    confirmText: '取消 Run',
    cancelText: '再想想',
    danger: true,
  })
  if (!cancelOk) return
  acting.value = 'cancel'
  try {
    const res = await cancelRun(run.id)
    if (res?.success) {
      showToast('Run 已取消', 'success')
      await openRun(run.id)
    } else {
      showToast('取消失败', 'error')
    }
  } catch (e) {
    showFailure('取消 Run', e)
  } finally {
    acting.value = ''
  }
}

/* ---- 展示辅助 ---- */
function stepStatusText(code: number): string {
  switch (stepStatusName(code)) {
    case 'pending':
      return '待执行'
    case 'running':
      return '执行中'
    case 'completed':
      return '完成'
    case 'skipped':
      return '已跳过'
    case 'stuck':
      return '卡住'
    case 'failed':
      return '失败'
    default:
      return stepStatusName(code)
  }
}

/** 步骤是否有可展开明细。 */
function stepDetailVisible(s: AgentStepRunDto): boolean {
  return !!(
    s.objective ||
    s.stuckReason ||
    s.humanNote ||
    s.humanOverride ||
    s.inputJson ||
    s.outputJson ||
    s.toolCallsJson
  )
}

/** 步骤工具调用轨迹（AgentStepRun.ToolCallsJson：StepToolCallTrace 形状
 *  name/argumentsSummary/resultSummary/success）→ 统一展示结构。 */
interface StepToolTrace {
  name?: string
  args?: string
  result?: string
  success?: boolean
}
function stepToolCalls(s: AgentStepRunDto): StepToolTrace[] {
  if (!s.toolCallsJson) return []
  try {
    const arr = JSON.parse(s.toolCallsJson) as unknown
    if (!Array.isArray(arr)) return []
    return (arr as Record<string, unknown>[])
      .filter((t) => !!t && typeof t === 'object')
      .map((t) => ({
        name: typeof t.name === 'string' ? t.name : undefined,
        args: typeof t.argumentsSummary === 'string' ? t.argumentsSummary : undefined,
        result: typeof t.resultSummary === 'string' ? t.resultSummary : undefined,
        success: typeof t.success === 'boolean' ? t.success : undefined,
      }))
  } catch {
    return []
  }
}

function fmtTime(t?: string): string {
  if (!t) return ''
  const d = new Date(t)
  if (Number.isNaN(d.getTime())) return t
  return d.toLocaleString()
}

defineExpose({ selectRun: openRun })
</script>

<style scoped>
.rrp {
  display: flex;
  gap: 16px;
  height: 520px;
  max-height: 70vh;
}

/* 左：Run 列表 */
.rrp__list {
  display: flex;
  flex-direction: column;
  width: 260px;
  flex-shrink: 0;
  border-right: 1px solid var(--el-border-color-lighter);
  padding-right: 12px;
  min-height: 0;
}

.rrp__list-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 8px;
  flex-shrink: 0;
}

/* FR-3 目标模式：新建执行表单（普通 / 目标两态） */
.rrp__new {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin-bottom: 12px;
  padding: 10px;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-base, 6px);
  flex-shrink: 0;
}

.rrp__new-check {
  height: auto;
}

.rrp__new-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.rrp__new-label {
  font-size: var(--el-font-size-small, 13px);
  color: var(--el-text-color-secondary);
}

.rrp__new-hint {
  margin: 0;
  font-size: var(--el-font-size-extra-small, 12px);
  color: var(--el-text-color-secondary);
}

.rrp__new-actions {
  display: flex;
  justify-content: flex-end;
}

.rrp__live {
  display: flex;
  flex-direction: column;
  gap: 2px;
  max-height: 140px;
  overflow: auto;
  padding: 6px 8px;
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-fill-color-light);
}

.rrp__live-line {
  margin: 0;
  font-size: var(--el-font-size-extra-small, 12px);
  line-height: 1.5;
  color: var(--el-text-color-regular);
  word-break: break-all;
}

.rrp__list-title {
  font-size: var(--el-font-size-small, 13px);
  font-weight: 600;
  color: var(--el-text-color-regular);
}

.rrp__reload {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 24px;
  height: 24px;
  border: none;
  border-radius: var(--el-border-radius-small, 4px);
  background: transparent;
  color: var(--el-text-color-secondary);
  cursor: pointer;
}

.rrp__reload:hover {
  background: var(--el-fill-color-light);
  color: var(--el-text-color-primary);
}

.rrp__list-body {
  flex: 1;
  min-height: 0;
}

.rrp__run {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 3px;
  width: 100%;
  padding: 8px 10px;
  margin-bottom: 6px;
  border: 1px solid var(--el-border-color-dark);
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-bg-color);
  text-align: left;
  cursor: pointer;
}

.rrp__run:hover {
  border-color: var(--el-color-primary);
}

.rrp__run--on {
  border-color: var(--el-color-primary);
  background: var(--el-color-primary-light-9);
}

.rrp__run-badge {
  padding: 0 6px;
  border-radius: 999px;
  font-size: 11px;
}

.rrp__run-badge--running,
.rrp__run-badge--planning {
  color: var(--el-color-warning);
  background: color-mix(in srgb, var(--el-color-warning) 12%, transparent);
}

.rrp__run-badge--completed {
  color: var(--el-color-success);
  background: color-mix(in srgb, var(--el-color-success) 12%, transparent);
}

.rrp__run-badge--stuck,
.rrp__run-badge--failed {
  color: var(--el-color-danger);
  background: color-mix(in srgb, var(--el-color-danger) 12%, transparent);
}

.rrp__run-badge--cancelled,
.rrp__run-badge--pending {
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-dark);
}

.rrp__run-task {
  width: 100%;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-size: var(--el-font-size-extra-small, 12px);
  color: var(--el-text-color-primary);
}

.rrp__run-meta {
  font-size: 11px;
  color: var(--el-text-color-placeholder);
}

/* 右：详情 */
.rrp__detail {
  display: flex;
  flex-direction: column;
  flex: 1;
  min-width: 0;
  min-height: 0;
}

.rrp__detail-head {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
  flex-shrink: 0;
}

.rrp__detail-status {
  padding: 1px 8px;
  border-radius: 999px;
  font-size: 12px;
}

.rrp__detail-status--running,
.rrp__detail-status--planning {
  color: var(--el-color-warning);
  background: color-mix(in srgb, var(--el-color-warning) 12%, transparent);
}

.rrp__detail-status--completed {
  color: var(--el-color-success);
  background: color-mix(in srgb, var(--el-color-success) 12%, transparent);
}

.rrp__detail-status--stuck,
.rrp__detail-status--failed {
  color: var(--el-color-danger);
  background: color-mix(in srgb, var(--el-color-danger) 12%, transparent);
}

.rrp__detail-status--cancelled {
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-dark);
}

.rrp__detail-id {
  font-family: var(--font-mono, monospace);
  font-size: var(--el-font-size-extra-small, 12px);
  color: var(--el-text-color-secondary);
}

.rrp__detail-time {
  margin-left: auto;
  font-size: 11px;
  color: var(--el-text-color-placeholder);
}

.rrp__stuck {
  display: flex;
  align-items: flex-start;
  gap: 6px;
  margin-bottom: 10px;
  padding: 6px 8px;
  border-radius: var(--el-border-radius-small, 4px);
  background: color-mix(in srgb, var(--el-color-danger) 8%, transparent);
  color: var(--el-color-danger);
  font-size: var(--el-font-size-extra-small, 12px);
  line-height: 1.5;
}

/* B2③：Run 结果收据（终态冻结块：验收徽标 + 判据清单 + 文件 chips + 证据计数） */
.rrp__receipt {
  margin-bottom: 10px;
  padding: 8px 10px;
  border: 1px solid var(--el-border-color-lighter);
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-fill-color-extra-light);
}

.rrp__receipt-head {
  display: flex;
  align-items: center;
  gap: 8px;
}

.rrp__receipt-title {
  font-size: var(--el-font-size-extra-small, 12px);
  font-weight: 600;
  color: var(--el-text-color-primary);
}

.rrp__receipt-status,
.rrp__receipt-verify {
  padding: 0 6px;
  border-radius: var(--el-border-radius-small, 4px);
  font-size: 10px;
  line-height: 16px;
}

.rrp__receipt-status--completed {
  background: color-mix(in srgb, var(--el-color-success) 12%, transparent);
  color: var(--el-color-success);
}

.rrp__receipt-status--stuck,
.rrp__receipt-status--failed {
  background: color-mix(in srgb, var(--el-color-danger) 12%, transparent);
  color: var(--el-color-danger);
}

.rrp__receipt-status--cancelled {
  background: var(--el-fill-color);
  color: var(--el-text-color-secondary);
}

.rrp__receipt-verify--passed {
  background: color-mix(in srgb, var(--el-color-success) 12%, transparent);
  color: var(--el-color-success);
}

.rrp__receipt-verify--failed {
  background: color-mix(in srgb, var(--el-color-danger) 12%, transparent);
  color: var(--el-color-danger);
}

.rrp__receipt-verify--pending {
  background: var(--el-fill-color);
  color: var(--el-text-color-secondary);
}

.rrp__receipt-summary {
  margin: 6px 0 0;
  font-size: var(--el-font-size-extra-small, 12px);
  color: var(--el-text-color-regular);
  line-height: 1.5;
  display: -webkit-box;
  -webkit-line-clamp: 3;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

.rrp__receipt-verifies {
  margin-top: 6px;
  display: flex;
  flex-direction: column;
  gap: 2px;
}

.rrp__receipt-verify-item {
  display: flex;
  align-items: baseline;
  gap: 6px;
  font-size: 11px;
  line-height: 1.6;
}

.rrp__receipt-tick {
  flex: none;
  width: 14px;
  text-align: center;
  font-weight: 700;
}

.rrp__receipt-tick--ok {
  color: var(--el-color-success);
}

.rrp__receipt-tick--fail {
  color: var(--el-color-danger);
}

.rrp__receipt-verify-text {
  flex: none;
  color: var(--el-text-color-primary);
}

.rrp__receipt-verify-detail {
  color: var(--el-text-color-placeholder);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.rrp__receipt-files {
  margin-top: 8px;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px;
}

.rrp__receipt-file {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  max-width: 100%;
  padding: 1px 6px;
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-fill-color);
  font-size: 11px;
  color: var(--el-text-color-regular);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.rrp__receipt-file-change {
  flex: none;
  font-weight: 700;
  color: var(--el-color-primary);
}

.rrp__receipt-meta {
  margin: 8px 0 0;
  font-size: 10px;
  color: var(--el-text-color-placeholder);
}

/* B9-3：规划过程折叠区 */
.rrp__plan {
  margin-bottom: 10px;
  border: 1px solid var(--el-border-color-dark);
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-bg-color);
  flex-shrink: 0;
}

.rrp__plan-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 4px 8px;
}

.rrp__plan-toggle {
  display: flex;
  align-items: center;
  gap: 8px;
  border: none;
  background: transparent;
  padding: 2px 0;
  cursor: pointer;
  color: inherit;
}

.rrp__plan-title {
  font-size: var(--el-font-size-small, 13px);
  font-weight: 600;
  color: var(--el-text-color-regular);
}

.rrp__plan-badge {
  padding: 0 6px;
  border-radius: 999px;
  font-size: 11px;
}

.rrp__plan-badge--auto {
  color: var(--el-color-success);
  background: color-mix(in srgb, var(--el-color-success) 12%, transparent);
}

.rrp__plan-badge--fallback {
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-dark);
}

.rrp__plan-arrow {
  font-size: 11px;
  color: var(--el-text-color-placeholder);
}

.rrp__plan-raw {
  border: none;
  background: transparent;
  font-size: 11px;
  color: var(--el-text-color-secondary);
  cursor: pointer;
  text-decoration: underline;
  text-underline-offset: 2px;
}

.rrp__plan-raw:hover {
  color: var(--el-color-primary);
}

.rrp__plan-body {
  max-height: 200px;
  /* PILOT-077 FR-4 同类修：有 max-height 必须配 overflow，否则溢出内容叠画到后续区块。 */
  overflow-y: auto;
  border-top: 1px solid var(--el-border-color-dark);
  padding: 6px 8px;
}

.rrp__plan-entry {
  display: flex;
  flex-direction: column;
  gap: 2px;
  margin-bottom: 8px;
}

.rrp__plan-role {
  font-size: 11px;
  font-weight: var(--el-font-weight-primary, 500);
  color: var(--el-color-primary);
}

.rrp__plan-role--assistant {
  color: var(--el-text-color-secondary);
}

.rrp__plan-role--tool {
  color: var(--el-text-color-placeholder);
}

.rrp__pre--raw {
  max-height: 160px;
}

/* 步骤时间线 */
.rrp__steps {
  flex: 1;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-height: 0;
  padding-right: 4px;
}

.rrp__step {
  /* PILOT-077 FR-4（铁律 8 同类复发修复）：flex 列滚动容器的子项必须 flex-shrink:0，
     否则步骤总高超出容器时被压缩、详情被自身 overflow:hidden 裁出残行（步骤 3/4 间杂内容的根因）。 */
  flex-shrink: 0;
  border: 1px solid var(--el-border-color-dark);
  border-left: 2px solid var(--el-border-color);
  border-radius: var(--el-border-radius-small, 4px);
  background: var(--el-bg-color);
  overflow: hidden;
}

.rrp__step--current {
  border-left-color: var(--el-color-primary);
}

.rrp__step-row {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 6px 10px;
}

.rrp__step-ico {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 16px;
  height: 16px;
  flex-shrink: 0;
}

.rrp__step-ico--pending {
  color: var(--el-text-color-placeholder);
}

.rrp__step-ico--running {
  color: var(--el-color-warning);
}

.rrp__step-ico--completed {
  color: var(--el-color-success);
}

.rrp__step-ico--skipped {
  color: var(--el-text-color-placeholder);
}

.rrp__step-ico--stuck,
.rrp__step-ico--failed {
  color: var(--el-color-danger);
}

.rrp__ico {
  width: 12px;
  height: 12px;
  flex-shrink: 0;
}

.rrp__ico--spin {
  animation: rrp-spin 1s linear infinite;
}

@keyframes rrp-spin {
  to {
    transform: rotate(360deg);
  }
}

.rrp__step-idx {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 18px;
  height: 18px;
  flex-shrink: 0;
  border-radius: 999px;
  background: var(--el-fill-color-dark);
  font-family: var(--font-mono, monospace);
  font-size: 11px;
  color: var(--el-text-color-secondary);
}

.rrp__step-name {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  flex: 1;
  font-size: var(--el-font-size-extra-small, 12px);
  color: var(--el-text-color-regular);
}

.rrp__step-status {
  flex-shrink: 0;
  font-size: 11px;
}

.rrp__step-status--pending {
  color: var(--el-text-color-placeholder);
}

.rrp__step-status--running {
  color: var(--el-color-warning);
}

.rrp__step-status--completed {
  color: var(--el-color-success);
}

.rrp__step-status--skipped {
  color: var(--el-text-color-placeholder);
}

.rrp__step-status--stuck,
.rrp__step-status--failed {
  color: var(--el-color-danger);
}

.rrp__step-dur {
  flex-shrink: 0;
  font-family: var(--font-mono, monospace);
  font-size: 11px;
  color: var(--el-text-color-placeholder);
}

.rrp__step-detail {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 6px 10px;
  border-top: 1px solid var(--el-border-color-dark);
}

.rrp__line {
  margin: 0;
  font-size: var(--el-font-size-extra-small, 12px);
  line-height: 1.6;
  color: var(--el-text-color-secondary);
  word-break: break-word;
}

.rrp__line--stuck {
  color: var(--el-color-danger);
}

.rrp__line--human {
  /* 暗色下 light-N 已是背景级深色（PC-025），文字强调统一用主色 */
  color: var(--el-color-primary);
}

.rrp__line--meta {
  color: var(--el-text-color-placeholder);
}

.rrp__pre {
  margin: 0;
  max-height: 140px;
  overflow-y: auto;
  font-size: var(--el-font-size-extra-small, 12px);
  font-family: var(--font-mono, monospace);
  line-height: 1.5;
  color: var(--el-text-color-secondary);
  white-space: pre-wrap;
  word-break: break-word;
}

.rrp__label {
  display: inline-block;
  margin-right: 6px;
  font-weight: var(--el-font-weight-primary, 500);
  color: var(--el-color-primary);
}

/* 操作按钮区 */
.rrp__actions {
  display: flex;
  align-items: center;
  gap: 8px;
  padding-top: 12px;
  border-top: 1px solid var(--el-border-color-lighter);
  margin-top: 12px;
  flex-shrink: 0;
}

.rrp__actions-spacer {
  flex: 1;
}

.rrp__empty {
  margin: 0;
  padding: 12px;
  font-size: var(--el-font-size-extra-small, 12px);
  line-height: 1.6;
  color: var(--el-text-color-placeholder);
}

.rrp__empty--center {
  text-align: center;
  padding: 80px 0;
}
</style>
