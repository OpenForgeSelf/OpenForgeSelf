<script setup lang="ts">
/**
 * Git 分支管理面板（需求 04-git-branches，「分支管理」页签内容）。
 * 列出本地分支并标识当前分支；支持创建（可选立即切换）、切换、安全删除（git branch -d）。
 * 设计内不可用（非 git 仓库 / 未装 git / 超时）展示可读原因，不是报错（同 03-git-panel G-AC1.2）；
 * 写操作失败后端返回 400/409 + 中文原因，界面留痕展示（§3.4 成败可见）；
 * 删除为破坏性动作，走 runWithConfirm 二次确认（取消 → 一个请求都不发）。
 */
import { computed, reactive, ref, watch } from 'vue'
import { ElButton, ElCheckbox, ElInput } from 'element-plus'
import { confirmDialog } from '../../confirm'
import { showToast } from '../../toast'
import { ic } from '../icons'
import { currentProject } from '../workbenchStore'
import {
  createGitBranch, deleteGitBranch, formatCommitTime, getGitBranches, getGitBranchCommits,
  refreshFailedOf, refreshMessageOf, switchGitBranch, GIT_COMMIT_PAGE_SIZE,
  type GitBranchInfo, type GitBranchListData, type GitCommitInfo,
} from '../../gitApi'
import { deleteBranchMessage, errorMessage, runWithConfirm } from '../../confirmOps'
import { isUnauthorizedError } from '../../http'

const p = computed(() => currentProject())
const loading = ref(false)
const loadError = ref<string | null>(null)
const unavailable = ref<string | null>(null)
const data = ref<GitBranchListData | null>(null)
/** 写操作进行中：'' | 'create' | `switch:${name}` | `delete:${name}`（其余按钮同步禁用防并发）。 */
const busy = ref('')
/** 最近一次写操作的失败原因（常驻留痕，直到下一次操作或手动关闭）。 */
const opError = ref<string | null>(null)
/** 最近一次失败的原始异常（用于判 401 → 给「检查令牌」指引）。 */
const opErrorRaw = ref<unknown>(null)
/** 上一次失败的操作（错误面板「重试」的落点；成功或关闭即清空）。 */
const opRetry = ref<null | (() => void)>(null)

/**
 * 列表世代号（S7 · 竞态守卫）：刷新与写操作都会自增。
 * 请求返回时先比对世代 —— 不匹配 = 已被更新的操作取代 → **迟到响应直接丢弃**，
 * 不允许它覆盖更新的列表（否则界面会显示错误的「当前」分支，违反需求 C-AC3.2）。
 */
let listGen = 0
/** 提交面板世代号：resetCommits() 自增，使在途的提交请求作废（需求 C-AC3.2）。 */
let commitsGen = 0
/** 刷新序号：判断 loading 归谁（写操作打断刷新时，旧刷新不得提前清掉 loading）。 */
let refreshSeq = 0

/**
 * 分支提交展开状态（需求 04 追加）：按分支名缓存，避免重复请求；
 * 分支列表刷新或写操作成功后整体重置（分支头可能已变，旧提交页视为过期）。
 */
interface CommitsState {
  open: boolean
  loading: boolean
  moreLoading: boolean
  error: string | null
  commits: GitCommitInfo[]
  hasMore: boolean
  loaded: boolean
}
const commits = reactive(new Map<string, CommitsState>())

function commitsOf(name: string): CommitsState {
  let s = commits.get(name)
  if (!s) {
    s = { open: false, loading: false, moreLoading: false, error: null, commits: [], hasMore: false, loaded: false }
    commits.set(name, s)
  }
  return s
}

/** 模板只读取状态：未展开过的分支返回一次性默认值，避免渲染期改 Map。 */
function cs(name: string): CommitsState {
  return commits.get(name) ?? {
    open: false, loading: false, moreLoading: false,
    error: null, commits: [], hasMore: false, loaded: false,
  }
}

/**
 * 清空提交面板缓存（分支头可能已变，旧提交页视为过期）。
 * 同时自增提交世代号：让**在途**的提交请求作废 —— 否则迟到的提交响应会打穿这次重置，
 * 把已过期的提交列表重新写回界面（违反需求 C-AC3.2）。
 */
function resetCommits() {
  commitsGen++
  commits.clear()
}

/** 展开/收起；首次展开拉第一页（加载中行内 spinner，失败行内原因 + 重试）。 */
async function toggleCommits(branch: GitBranchInfo) {
  const s = commitsOf(branch.name)
  s.open = !s.open
  if (s.open && !s.loaded && !s.loading) await loadCommits(branch, 0)
}

async function loadMoreCommits(branch: GitBranchInfo) {
  const s = commitsOf(branch.name)
  if (s.moreLoading) return
  await loadCommits(branch, s.commits.length)
}

async function loadCommits(branch: GitBranchInfo, skip: number) {
  const project = p.value
  if (!project) return
  const s = commitsOf(branch.name)
  /** 本次请求所属的提交世代（resetCommits 会自增 → 在途请求作废）。 */
  const gen = commitsGen
  if (skip === 0) s.loading = true
  else s.moreLoading = true
  s.error = null
  try {
    const page = await getGitBranchCommits(project.id, branch.name, skip, GIT_COMMIT_PAGE_SIZE)
    // 世代已变（期间发生刷新/写操作 → 提交面板被重置）→ 丢弃这次迟到响应
    if (gen !== commitsGen) return
    if (skip === 0) s.commits = page.commits
    else s.commits.push(...page.commits)
    s.hasMore = page.hasMore
    s.loaded = true
  } catch (e) {
    if (gen !== commitsGen) return
    s.error = errorMessage(e)
  } finally {
    s.loading = false
    s.moreLoading = false
  }
}

const newName = ref('')
const checkoutAfter = ref(true)

/** 分支名长度上限（与后端 GitBranchNames.MaxLength 同值；后端为准，前端只提前拦明显非法的）。 */
const BRANCH_NAME_MAX = 255

/**
 * 分支名即时校验（前端侧，只覆盖「明显非法」）。
 *
 * 完整规则以**后端** GitBranchNames.Validate 为准（含 HEAD / 远端跟踪名等语义校验，
 * 正由后端会话收敛）—— 前端**不复制整张规则表**（两边一漂移就会骗用户），
 * 这里只拦「发过去也一定被拒」的显然非法输入：让用户当场看到原因，而不是等一个 400。
 */
function validateBranchName(name: string): string | null {
  if (!name) return null
  if (name.length > BRANCH_NAME_MAX) return `分支名过长（上限 ${BRANCH_NAME_MAX} 字符）`
  if (/[\s\u0000-\u001f\u007f]/.test(name)) return '分支名不能包含空格或控制字符'
  if (/[\\~^:?*\[]/.test(name)) return '分支名不能包含 \\ ~ ^ : ? * [ 等字符'
  if (name.startsWith('-')) return '分支名不能以 - 开头（会被 git 当作参数）'
  if (name.includes('..')) return '分支名不能包含 ..'
  if (name.includes('@{')) return '分支名不能包含 @{'
  return null
}

const trimmedName = computed(() => newName.value.trim())
/** 当前输入的行内校验结论（null = 通过；空输入不算错误）。 */
const nameError = computed(() => validateBranchName(trimmedName.value))
const canCreate = computed(() => trimmedName.value.length > 0 && !nameError.value && busy.value === '')

/** 创建区提示（禁用要说原因；行内错误另有提示，不重复）。 */
const createHint = computed(() => {
  if (busy.value === 'create') return '创建中…'
  if (!trimmedName.value) return '输入分支名后可创建'
  return ''
})

/**
 * 总闸原因文案（随 busy 类型变化）。
 * 用途：被禁用的按钮必须有**可见**原因（全局规则 2「禁用要说原因」），
 * 否则其它行的按钮会变成「无声禁用」。
 */
const gateReason = computed(() => {
  if (busy.value === 'create') return '正在创建分支，其它操作暂不可用'
  if (busy.value.startsWith('switch:')) {
    return `正在切换分支「${busy.value.slice('switch:'.length)}」，其它操作暂不可用`
  }
  if (busy.value.startsWith('delete:')) {
    return `正在删除分支「${busy.value.slice('delete:'.length)}」（等待确认或执行中），其它操作暂不可用`
  }
  if (loading.value) return '正在刷新分支列表…'
  return ''
})

/** 刷新按钮的悬浮说明（禁用时说明原因）。 */
const refreshHint = computed(() => gateReason.value || '刷新分支列表')

/** 项目切换撞上写操作时记一笔：写操作结束后补刷（否则新项目的列表不加载）。 */
let refreshAfterBusy = false

/**
 * 刷新分支列表。
 * - **写操作进行中不刷新**：写后读解耦，写操作返回值才是最新真相；此时刷新只会读到旧态。
 * - **世代守卫**：请求带世代号；写操作打断刷新后，迟到的刷新响应落地前世代不匹配 → 丢弃，
 *   不会把界面回退成旧的「当前」分支（S7 · 竞态）。
 */
async function refresh() {
  const project = p.value
  if (!project) return
  if (busy.value) {
    refreshAfterBusy = true
    return
  }
  const gen = ++listGen
  const seq = ++refreshSeq
  loading.value = true
  loadError.value = null
  unavailable.value = null
  resetCommits()
  try {
    const result = await getGitBranches(project.id)
    if (gen !== listGen) return
    if (result.available && result.data) {
      data.value = result.data
    } else {
      data.value = null
      unavailable.value = result.reason ?? 'Git 分支不可用'
    }
  } catch (e) {
    if (gen !== listGen) return
    data.value = null
    loadError.value = errorMessage(e)
  } finally {
    if (seq === refreshSeq) loading.value = false
  }
}

watch(() => p.value?.id, () => { void refresh() }, { immediate: true })

/** 结束写操作：清闸 + 补刷（项目切换撞上写操作时，新项目的列表不能不加载）。 */
function endWrite() {
  busy.value = ''
  if (refreshAfterBusy) {
    refreshAfterBusy = false
    void refresh()
  }
}

/**
 * 写操作「已提交但状态刷新失败」的统一处理（S4 写与读解耦）。
 *
 * 后端语义：写命令**已落地**（success=true），只是操作后的列表回读失败 →
 * 返回的 branches 是**兜底空列表**。若界面直接铺上去，用户会看到「0 个分支」，
 * 误以为分支没建上（真正的缺陷：用户因此去重试 → 拿 409「分支已存在」）。
 *
 * 这里做两件事：
 * 1. toast 明确告知「已提交，但状态刷新失败：<原因>」；
 * 2. **单独再触发一次**列表刷新（GET /git/branches）——用真实列表覆盖兜底空列表。
 *
 * 注：调用时写操作的 busy 闸还没放，故 refresh() 会记下 refreshAfterBusy，
 * 由 endWrite() 在闸放开后真正发出（写后读解耦：不在写操作中途并发刷新）。
 *
 * @param result 写操作返回的列表数据
 * @param action 文案里的动作名（如「创建分支」）
 */
function handleRefreshFailed(result: GitBranchListData | undefined, action: string): boolean {
  if (!refreshFailedOf(result)) return false
  const reason = refreshMessageOf(result, '请手动刷新分支列表后确认。')
  showToast(`${action}已提交，但状态刷新失败：${reason}`, 'warning')
  // 兜底空列表不可信 → 单独再取一次真实列表
  void refresh()
  return true
}

async function create() {
  const project = p.value
  const name = trimmedName.value
  if (!project || !name || busy.value) return
  if (nameError.value) return   // 行内校验拦下：非法名**不发请求**
  busy.value = 'create'
  const gen = ++listGen            // 打断在途刷新：迟到的刷新响应作废
  opError.value = null
  opErrorRaw.value = null
  opRetry.value = () => { void create() }
  try {
    const result = await createGitBranch(project.id, name, checkoutAfter.value)
    if (gen !== listGen) return
    data.value = result
    resetCommits()
    opRetry.value = null
    if (handleRefreshFailed(result, '创建分支')) {
      // 回读失败：result 只是兜底空列表，已提示 + 单独刷新；不再铺「成功」文案
    } else {
      showToast(checkoutAfter.value ? `已创建并切换到分支「${name}」` : `已创建分支「${name}」`, 'success')
    }
    newName.value = ''
  } catch (e) {
    opError.value = `创建分支「${name}」失败：${errorMessage(e)}`
    opErrorRaw.value = e
    showToast(`创建分支失败：${errorMessage(e)}`, 'error')
  } finally {
    endWrite()
  }
}

async function switchTo(branch: GitBranchInfo) {
  const project = p.value
  if (!project || busy.value) return
  busy.value = `switch:${branch.name}`
  const gen = ++listGen
  opError.value = null
  opErrorRaw.value = null
  opRetry.value = () => { void switchTo(branch) }
  try {
    const result = await switchGitBranch(project.id, branch.name)
    if (gen !== listGen) return
    data.value = result
    resetCommits()
    opRetry.value = null
    if (!handleRefreshFailed(result, '切换分支')) {
      showToast(`已切换到分支「${branch.name}」`, 'success')
    }
  } catch (e) {
    opError.value = `切换分支「${branch.name}」失败：${errorMessage(e)}`
    opErrorRaw.value = e
    showToast(`切换分支失败：${errorMessage(e)}`, 'error')
  } finally {
    endWrite()
  }
}

/** 删除（先确认后请求，取消时一个请求都不发）。 */
async function removeBranch(branch: GitBranchInfo) {
  const project = p.value
  if (!project || busy.value) return
  busy.value = `delete:${branch.name}`
  const gen = ++listGen
  opError.value = null
  opErrorRaw.value = null
  opRetry.value = () => { void removeBranch(branch) }
  try {
    const result = await runWithConfirm({
      title: '删除分支',
      message: deleteBranchMessage(branch.name),
      confirm: (message, title) =>
        confirmDialog(message, title, { danger: true, confirmText: '确认删除' }),
      action: async () => {
        try {
          return await deleteGitBranch(project.id, branch.name)
        } catch (e) {
          opErrorRaw.value = e   // 留住原始异常（判 401 → 给「检查令牌」指引）
          throw e
        }
      },
    })
    if (result.outcome === 'done') {
      if (gen !== listGen) return
      const list = (result.data as GitBranchListData) ?? data.value
      data.value = list
      resetCommits()
      opRetry.value = null
      if (!handleRefreshFailed(list, '删除分支')) {
        showToast(`已删除分支「${branch.name}」`, 'success')
      }
    } else if (result.outcome === 'failed') {
      opError.value = `删除分支「${branch.name}」失败：${result.error ?? '删除分支失败'}`
      showToast(`删除分支失败：${result.error ?? '删除分支失败'}`, 'error')
    }
    // cancelled：不发请求也不留痕（用户自己的决定）
  } finally {
    endWrite()
  }
}

/** 关闭错误留痕（连带清掉重试落点与原始异常）。 */
function closeOpError() {
  opError.value = null
  opErrorRaw.value = null
  opRetry.value = null
}

/** 重试上一次失败的操作。 */
function runOpRetry() {
  opRetry.value?.()
}

function isBusy(op: string) { return busy.value !== '' && busy.value !== op }

defineExpose({ refresh, loading })
</script>

<template>
  <div class="proj-canvas">
    <div v-if="loading && !data" class="br-empty" data-test="branch-loading">读取分支列表中…</div>
    <div v-else-if="loadError" class="br-empty br-warn br-empty--action" data-test="branch-load-error">
      <span class="br-warn__text">读取失败：{{ loadError }}</span>
      <el-button size="small" text data-test="branch-load-retry" @click="refresh()">重试</el-button>
    </div>
    <div v-else-if="unavailable" class="br-empty" data-test="branch-unavailable">{{ unavailable }}</div>

    <template v-else-if="data">
      <div v-if="data.detached" class="br-detached" data-test="branch-detached">
        <span v-html="ic('info', 'sm')"></span>
        HEAD 处于游离态（未在任何分支上）；切换任一分支即可回到分支态。
      </div>

      <!-- 创建分支 -->
      <div class="br-create">
        <el-input v-model="newName" data-test="branch-name-input" placeholder="新分支名，如 feature/login"
                  :disabled="busy === 'create'" :maxlength="BRANCH_NAME_MAX"
                  :aria-invalid="nameError ? 'true' : undefined" clearable @keyup.enter="create()" />
        <el-checkbox v-model="checkoutAfter" data-test="branch-checkout-checkbox" :disabled="busy === 'create'">
          创建后立即切换
        </el-checkbox>
        <el-button type="primary" data-test="branch-create-btn"
                   :disabled="!canCreate" :loading="busy === 'create'" @click="create()">
          创建分支
        </el-button>
      </div>
      <div v-if="createHint" class="br-hint" data-test="branch-create-hint">{{ createHint }}</div>
      <!-- 分支名行内校验（前端只拦明显非法；完整规则以后端为准） -->
      <div v-if="nameError" class="br-field-error" data-test="branch-name-error" role="alert">{{ nameError }}</div>

      <!-- 写操作失败留痕（常驻，可关闭；带「重试」入口 → 错误可恢复） -->
      <div v-if="opError" class="br-error" data-test="branch-op-error">
        <span class="br-error__text">{{ opError }}</span>
        <el-button v-if="opRetry" size="small" text data-test="branch-op-retry" @click="runOpRetry">重试</el-button>
        <el-button text class="br-error__close" aria-label="关闭错误提示" @click="closeOpError">
          <span v-html="ic('close', 'sm')"></span>
        </el-button>
      </div>
      <!-- 401 专门指引（此前退化成「请求失败(401): 未知错误」）：给可执行的下一步 -->
      <div v-if="opError && isUnauthorizedError(opErrorRaw)" class="br-hint" data-test="branch-op-error-401">
        请到宿主「设置 → 安全」检查 API 令牌，或重新登录后再点「重试」。
      </div>

      <!-- 分支列表 -->
      <div class="br-list-head">
        <span class="br-list-title">本地分支</span>
        <span class="br-list-count">{{ data.branches.length }}</span>
        <el-button text class="btn-icon" aria-label="刷新" data-test="branch-refresh-btn"
                   :disabled="loading || busy !== ''" :title="refreshHint" @click="refresh()">
          <span v-html="ic('refresh', loading ? 'spin' : '')"></span>
        </el-button>
      </div>
      <!-- 总闸原因（随 busy 类型变化）：禁用必须有可见原因，不做「无声禁用」 -->
      <div v-if="gateReason" class="br-hint" data-test="branch-busy-hint" role="status">{{ gateReason }}</div>

      <div v-if="data.branches.length === 0" class="br-empty" data-test="branch-empty">
        该仓库还没有本地分支——首次提交后 git 会自动创建初始分支，或直接输入分支名创建。
      </div>
      <ul v-else class="br-list" data-test="branch-list">
        <li v-for="b in data.branches" :key="b.name" class="br-item" :data-test="`branch-row:${b.name}`">
          <div class="br-row" :class="{ 'is-current': b.current }">
            <!-- 展开/收起提交列表（需求 04 追加）：首次展开拉第一页 50 条 -->
            <button class="br-expand" :data-test="`branch-toggle:${b.name}`"
                    :aria-expanded="cs(b.name).open" :aria-label="cs(b.name).open ? '收起提交' : '展开提交'"
                    @click="toggleCommits(b)">
              <span class="br-chevron" :class="{ 'is-open': cs(b.name).open }" v-html="ic('chevron', 'sm')"></span>
            </button>
            <span class="br-row__icon"><span v-html="ic('branch', 'sm')"></span></span>
            <span class="br-row__name" :title="b.name">{{ b.name }}</span>
            <span v-if="b.current" class="br-row__badge" data-test="branch-current-badge">当前</span>
            <span v-if="b.head" class="br-row__head">{{ b.head }}</span>
            <span class="br-row__ops">
              <template v-if="b.current">
                <!-- 禁用/不可用状态必须可见原因（§3.4.8）：当前分支不给「切换」空按钮 -->
                <span class="br-row__reason" data-test="branch-current-reason">已在该分支</span>
                <span class="br-row__reason" data-test="branch-delete-blocked">当前分支不可删除</span>
              </template>
              <template v-else>
                <el-button size="small" data-test="branch-switch-btn"
                           :disabled="isBusy(`switch:${b.name}`)"
                           :title="isBusy(`switch:${b.name}`) ? gateReason : undefined"
                           :loading="busy === `switch:${b.name}`" @click="switchTo(b)">
                  切换
                </el-button>
                <el-button size="small" type="danger" plain data-test="branch-delete-btn"
                           :disabled="busy !== '' && busy !== `delete:${b.name}`"
                           :title="busy !== '' && busy !== `delete:${b.name}` ? gateReason : undefined"
                           :loading="busy === `delete:${b.name}`" @click="removeBranch(b)">
                  删除
                </el-button>
              </template>
            </span>
          </div>

          <!-- 提交列表（GitHub 分页范式：每批 50，hasMore → 「更多」） -->
          <div v-if="cs(b.name).open" class="br-commits" :data-test="`commits-panel:${b.name}`">
            <div v-if="cs(b.name).loading" class="br-commits__state" :data-test="`commits-loading:${b.name}`">
              <span class="br-spinner" v-html="ic('refresh', 'spin')"></span> 读取提交中…
            </div>
            <template v-else>
              <div v-if="cs(b.name).error && cs(b.name).commits.length === 0" class="br-commits__error"
                   :data-test="`commits-error:${b.name}`">
                <span class="br-commits__error-text">{{ cs(b.name).error }}</span>
                <el-button size="small" text @click="loadCommits(b, 0)">重试</el-button>
              </div>
              <div v-else-if="cs(b.name).commits.length === 0" class="br-commits__state"
                   :data-test="`commits-empty:${b.name}`">该分支暂无提交记录。</div>
              <template v-else>
                <ol class="br-commit-list">
                  <li v-for="c in cs(b.name).commits" :key="c.sha" class="br-commit" :data-test="`commit-row:${c.sha}`">
                    <span class="br-commit__sha">{{ c.sha }}</span>
                    <span class="br-commit__subject" :title="c.subject">{{ c.subject }}</span>
                    <span class="br-commit__meta">
                      <span class="br-commit__author" :title="c.author">{{ c.author }}</span>
                      <span class="br-commit__time" :title="c.date ?? ''">{{ formatCommitTime(c.date) }}</span>
                    </span>
                  </li>
                </ol>
                <div v-if="cs(b.name).error" class="br-commits__error" :data-test="`commits-more-error:${b.name}`">
                  <span class="br-commits__error-text">{{ cs(b.name).error }}</span>
                  <el-button size="small" text @click="loadCommits(b, cs(b.name).commits.length)">重试</el-button>
                </div>
                <!-- 「更多」仅在 hasMore 时出现（条件显示）；到底后给显式结束态 -->
                <el-button v-if="cs(b.name).hasMore" text class="br-commit-more"
                           :loading="cs(b.name).moreLoading" :data-test="`commits-more:${b.name}`"
                           @click="loadMoreCommits(b)">
                  更多
                </el-button>
                <div v-else class="br-commits__state" :data-test="`commits-end:${b.name}`">
                  已加载全部 {{ cs(b.name).commits.length }} 条提交。
                </div>
              </template>
            </template>
          </div>
        </li>
      </ul>
    </template>
  </div>
</template>

<style scoped>
/* 排版口径（DESIGN.md 字号阶梯）：label-sm 12px/1.35、mono-small 11px/1.55、正文 13-14px/1.55；
   圆角取主题刻度（--radius-md = chip），禁胶囊（999px）。 */
.br-empty { color: var(--el-text-color-primary); opacity: .65; padding: 14px 0; line-height: 1.55; }
.br-warn { color: var(--el-color-danger); opacity: 1; }
/* 错误块 + 「重试」按钮同一行（文案占满剩余宽度，按钮不被挤掉） */
.br-empty--action { display: flex; align-items: center; gap: 8px; }
.br-warn__text { flex: 1; word-break: break-all; }
/* 行内校验提示（12px label-sm，danger 实色；与 .br-hint 同字号口径） */
.br-field-error { font-size: 12px; line-height: 1.35; color: var(--el-color-danger); margin: -2px 0 10px; }
.br-detached {
  display: flex; align-items: center; gap: 6px; margin-bottom: 12px;
  padding: 8px 10px; border-radius: 6px; font-size: 12px; line-height: 1.35;
  background: color-mix(in srgb, var(--el-color-warning) 10%, transparent);
}
.br-create { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 4px; }
.br-create :deep(.el-input) { max-width: 320px; }
/* 禁用态主按钮（2026-12-13 S6 实测修）：EP 默认「白字 + --el-color-primary-light-5 底」在亮暗两态都不到 4.5:1
   （亮 3.19 / 暗 2.39；暗色另受 element-plus/theme-chalk/dark/css-vars.css 的
   `html.dark .el-button{--el-button-disabled-text-color:#ffffff80}` 影响）。
   → 改既有 token 的中性禁用外观：文字 --el-text-color-secondary、底 --el-fill-color-light
     （亮 5.75:1 / 暗 4.83:1）。禁用原因由同行 .br-hint 说明（全局规则 2「禁用要说原因」）。
   注：设计说明写的 --el-text-color-placeholder 在本主题浅色面上最高只有 3.45:1，达不到 4.5，故用 secondary。 */
.br-create :deep(.el-button--primary.is-disabled) {
  --el-button-disabled-text-color: var(--el-text-color-secondary);
  --el-button-disabled-bg-color: var(--el-fill-color-light);
  --el-button-disabled-border-color: var(--el-border-color-light);
}
/* 勾选框标签：EP 勾选态取 --el-color-primary 当文字色，浅色下 4.34:1 不足 4.5
   → 改实色 --el-text-color-regular（亮 8.25:1 / 暗 8.79:1）；勾选框本体仍是 primary 色，状态不丢。
   选择器必须带上 .el-checkbox__input.is-checked（EP 同特异性 (0,3,0) 的
   `.el-checkbox__input.is-checked+.el-checkbox__label` 在宿主样式表里靠后加载会赢）→ 本规则 (0,5,0)。 */
.br-create :deep(.el-checkbox__label),
.br-create :deep(.el-checkbox__input.is-checked + .el-checkbox__label) { color: var(--el-text-color-regular); }
.br-hint { font-size: 12px; line-height: 1.35; color: var(--el-text-color-secondary); margin-bottom: 10px; }
.br-error {
  display: flex; align-items: flex-start; gap: 8px; margin: 10px 0;
  padding: 8px 10px; border-radius: 6px; font-size: 13px; line-height: 1.55;
  background: color-mix(in srgb, var(--el-color-danger) 8%, transparent);
  color: var(--el-color-danger);
}
.br-error__text { flex: 1; white-space: pre-wrap; word-break: break-all; }
.br-error__close { color: var(--el-color-danger); min-height: 20px; height: 20px; }
.br-list-head { display: flex; align-items: center; gap: 8px; margin: 14px 0 6px; }
.br-list-title { font-weight: 600; }
.br-list-count {
  min-width: 20px; text-align: center; border-radius: var(--radius-md);
  background: var(--gold-tint); font-size: 12px; line-height: 1.35; padding: 1px 7px;
}
.br-list { list-style: none; margin: 0; padding: 0; border: 1px solid var(--el-border-color); border-radius: 8px; overflow: hidden; }
.br-item + .br-item { border-top: 1px solid var(--el-border-color-lighter); }
.br-row { display: flex; align-items: center; gap: 8px; min-height: 36px; padding: 0 10px; font-size: 13px; line-height: 1.55; }
.br-row.is-current { background: var(--gold-tint); }
.br-expand {
  display: inline-flex; align-items: center; justify-content: center;
  width: 22px; height: 22px; padding: 0; border: none; background: none;
  cursor: pointer; color: var(--el-text-color-secondary); border-radius: 4px;
}
.br-expand:hover { background: var(--el-fill-color-lighter); color: var(--el-text-color-primary); }
.br-chevron { display: inline-flex; transition: transform .15s ease; transform: rotate(-90deg); }
.br-chevron.is-open { transform: rotate(0deg); }
.br-row__icon { display: inline-flex; opacity: .6; }
.br-row__name { font-family: ui-monospace, monospace; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.br-row__badge {
  font-size: 11px; line-height: 1.55; padding: 1px 6px; border-radius: var(--radius-md);
  background: var(--el-color-primary); color: var(--el-bg-color);
}
.br-row__head { color: var(--el-text-color-secondary); font-family: ui-monospace, monospace; font-size: 12px; line-height: 1.35; }
.br-row__ops { margin-left: auto; display: inline-flex; align-items: center; gap: 8px; }
.br-row__reason { font-size: 12px; line-height: 1.35; color: var(--el-text-color-secondary); }
.br-commits {
  border-top: 1px dashed var(--el-border-color-lighter);
  background: var(--el-fill-color-lighter);
  padding: 4px 12px 8px 42px;
  line-height: 1.35;
}
.br-commits__state { font-size: 12px; color: var(--el-text-color-regular); padding: 6px 0; display: flex; align-items: center; gap: 6px; }
.br-commits__error { display: flex; align-items: center; gap: 6px; font-size: 12px; color: var(--el-color-danger); padding: 4px 0; }
.br-commits__error-text { flex: 1; word-break: break-all; }
.br-spinner { display: inline-flex; }
.br-commit-list { list-style: none; margin: 0; padding: 0; }
/* 提交面板统一 12px（label-sm），不再用非主题字号 12.5px */
.br-commit { display: flex; align-items: baseline; gap: 10px; padding: 4px 0; font-size: 12px; line-height: 1.35; }
.br-commit + .br-commit { border-top: 1px solid var(--el-border-color-extra-light); }
.br-commit__sha {
  font-family: ui-monospace, monospace; color: var(--el-text-color-regular);
  flex: none; cursor: default;
}
.br-commit__subject { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
/* 长作者名：限宽 + 省略号；父级 .br-list overflow:hidden 会把超长名静默切掉，title 悬浮显示全名 */
.br-commit__author {
  max-width: 120px; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap;
}
.br-commit__meta { flex: none; display: inline-flex; gap: 10px; color: var(--el-text-color-regular); }
/* 日期列定宽：>30 天切绝对日期（「2026年12月2日」）时宽度跳涨会把 subject 挤掉 */
.br-commit__time { width: 96px; flex: none; text-align: right; white-space: nowrap; }
.br-commit-more { font-size: 12px; line-height: 1.35; margin-top: 2px; }
/* 图标由 v-html 注入（ic() 生成的 <svg class="ic spin">），拿不到 scoped 的 data-v 属性
   → scoped 下的 .spin 会编译成 .spin[data-v-xxx]，永远匹配不到（2026-12-13 S6 实测：
   animationName=none、getAnimations().length=0）。必须用 :deep 命中注入的 svg。 */
:deep(svg.ic.spin) { animation: br-spin 1s linear infinite; }
@keyframes br-spin { to { transform: rotate(360deg); } }
/* 动效降级（2026-12-13 S6）：范式抄 DbAdmin/DbAdminView.vue 与 AgentHub/AgentHubConversation.vue */
@media (prefers-reduced-motion: reduce) {
  :deep(svg.ic.spin) { animation: none; }
  .br-chevron { transition: none; }
}
</style>
