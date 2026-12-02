<script setup lang="ts">
/**
 * Git 分支管理面板（需求 04-git-branches，「分支管理」页签内容）。
 * 列出本地分支并标识当前分支；支持创建（可选立即切换）、切换、安全删除（git branch -d）。
 * 设计内不可用（非 git 仓库 / 未装 git / 超时）展示可读原因，不是报错（同 03-git-panel G-AC1.2）；
 * 写操作失败后端返回 400/409 + 中文原因，界面留痕展示（§3.4 成败可见）；
 * 删除为破坏性动作，走 runWithConfirm 二次确认（取消 → 一个请求都不发）。
 */
import { computed, reactive, ref, watch } from 'vue'
import { ElButton, ElCheckbox, ElInput, ElMessage, ElMessageBox } from 'element-plus'
import { ic } from '../icons'
import { currentProject } from '../workbenchStore'
import {
  createGitBranch, deleteGitBranch, formatCommitTime, getGitBranches, getGitBranchCommits,
  switchGitBranch, GIT_COMMIT_PAGE_SIZE,
  type GitBranchInfo, type GitBranchListData, type GitCommitInfo,
} from '../../gitApi'
import { deleteBranchMessage, errorMessage, runWithConfirm } from '../../confirmOps'

const p = computed(() => currentProject())
const loading = ref(false)
const loadError = ref<string | null>(null)
const unavailable = ref<string | null>(null)
const data = ref<GitBranchListData | null>(null)
/** 写操作进行中：'' | 'create' | `switch:${name}` | `delete:${name}`（其余按钮同步禁用防并发）。 */
const busy = ref('')
/** 最近一次写操作的失败原因（常驻留痕，直到下一次操作或手动关闭）。 */
const opError = ref<string | null>(null)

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

function resetCommits() {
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
  if (skip === 0) s.loading = true
  else s.moreLoading = true
  s.error = null
  try {
    const page = await getGitBranchCommits(project.id, branch.name, skip, GIT_COMMIT_PAGE_SIZE)
    if (skip === 0) s.commits = page.commits
    else s.commits.push(...page.commits)
    s.hasMore = page.hasMore
    s.loaded = true
  } catch (e) {
    s.error = errorMessage(e)
  } finally {
    s.loading = false
    s.moreLoading = false
  }
}

const newName = ref('')
const checkoutAfter = ref(true)

const trimmedName = computed(() => newName.value.trim())
const canCreate = computed(() => trimmedName.value.length > 0 && busy.value === '')

async function refresh() {
  const project = p.value
  if (!project) return
  loading.value = true
  loadError.value = null
  unavailable.value = null
  resetCommits()
  try {
    const result = await getGitBranches(project.id)
    if (result.available && result.data) {
      data.value = result.data
    } else {
      data.value = null
      unavailable.value = result.reason ?? 'Git 分支不可用'
    }
  } catch (e) {
    data.value = null
    loadError.value = errorMessage(e)
  } finally {
    loading.value = false
  }
}

watch(() => p.value?.id, () => { void refresh() }, { immediate: true })

async function create() {
  const project = p.value
  const name = trimmedName.value
  if (!project || !name || busy.value) return
  busy.value = 'create'
  opError.value = null
  try {
    data.value = await createGitBranch(project.id, name, checkoutAfter.value)
    resetCommits()
    ElMessage.success(checkoutAfter.value ? `已创建并切换到分支「${name}」` : `已创建分支「${name}」`)
    newName.value = ''
  } catch (e) {
    opError.value = errorMessage(e)
    ElMessage.error(`创建分支失败：${opError.value}`)
  } finally {
    busy.value = ''
  }
}

async function switchTo(branch: GitBranchInfo) {
  const project = p.value
  if (!project || busy.value) return
  busy.value = `switch:${branch.name}`
  opError.value = null
  try {
    data.value = await switchGitBranch(project.id, branch.name)
    resetCommits()
    ElMessage.success(`已切换到分支「${branch.name}」`)
  } catch (e) {
    opError.value = errorMessage(e)
    ElMessage.error(`切换分支失败：${opError.value}`)
  } finally {
    busy.value = ''
  }
}

/** 删除（先确认后请求，取消时一个请求都不发）。 */
async function removeBranch(branch: GitBranchInfo) {
  const project = p.value
  if (!project || busy.value) return
  busy.value = `delete:${branch.name}`
  opError.value = null
  try {
    const result = await runWithConfirm({
      title: '删除分支',
      message: deleteBranchMessage(branch.name),
      confirm: async (message, title) => {
        try {
          await ElMessageBox.confirm(message, title, {
            type: 'warning',
            confirmButtonText: '确认删除',
            confirmButtonClass: 'el-button--danger sems-confirm-danger',
            cancelButtonText: '取消',
          })
          return true
        } catch {
          return false
        }
      },
      action: () => deleteGitBranch(project.id, branch.name),
    })
    if (result.outcome === 'done') {
      data.value = (result.data as GitBranchListData) ?? data.value
      resetCommits()
      ElMessage.success(`已删除分支「${branch.name}」`)
    } else if (result.outcome === 'failed') {
      opError.value = result.error ?? '删除分支失败'
      ElMessage.error(`删除分支失败：${opError.value}`)
    }
    // cancelled：不发请求也不留痕（用户自己的决定）
  } finally {
    busy.value = ''
  }
}

function isBusy(op: string) { return busy.value !== '' && busy.value !== op }

defineExpose({ refresh, loading })
</script>

<template>
  <div class="proj-canvas">
    <div v-if="loading && !data" class="br-empty" data-test="branch-loading">读取分支列表中…</div>
    <div v-else-if="loadError" class="br-empty br-warn" data-test="branch-load-error">读取失败：{{ loadError }}</div>
    <div v-else-if="unavailable" class="br-empty" data-test="branch-unavailable">{{ unavailable }}</div>

    <template v-else-if="data">
      <div v-if="data.detached" class="br-detached" data-test="branch-detached">
        <span v-html="ic('info', 'sm')"></span>
        HEAD 处于游离态（未在任何分支上）；切换任一分支即可回到分支态。
      </div>

      <!-- 创建分支 -->
      <div class="br-create">
        <el-input v-model="newName" data-test="branch-name-input" placeholder="新分支名，如 feature/login"
                  :disabled="busy === 'create'" clearable @keyup.enter="create()" />
        <el-checkbox v-model="checkoutAfter" data-test="branch-checkout-checkbox" :disabled="busy === 'create'">
          创建后立即切换
        </el-checkbox>
        <el-button type="primary" data-test="branch-create-btn"
                   :disabled="!canCreate" :loading="busy === 'create'" @click="create()">
          创建分支
        </el-button>
      </div>
      <div v-if="!canCreate && busy !== 'create'" class="br-hint" data-test="branch-create-hint">
        {{ busy === 'create' ? '创建中…' : '输入分支名后可创建' }}
      </div>

      <!-- 写操作失败留痕（常驻，可关闭） -->
      <div v-if="opError" class="br-error" data-test="branch-op-error">
        <span class="br-error__text">{{ opError }}</span>
        <el-button text class="br-error__close" aria-label="关闭错误提示" @click="opError = null">
          <span v-html="ic('close', 'sm')"></span>
        </el-button>
      </div>

      <!-- 分支列表 -->
      <div class="br-list-head">
        <span class="br-list-title">本地分支</span>
        <span class="br-list-count">{{ data.branches.length }}</span>
        <el-button text class="btn-icon" aria-label="刷新" :disabled="loading" @click="refresh()">
          <span v-html="ic('refresh', loading ? 'spin' : '')"></span>
        </el-button>
      </div>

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
                           :loading="busy === `switch:${b.name}`" @click="switchTo(b)">
                  切换
                </el-button>
                <el-button size="small" type="danger" plain data-test="branch-delete-btn"
                           :disabled="busy !== '' && busy !== `delete:${b.name}`"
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
                      <span class="br-commit__author">{{ c.author }}</span>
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
.br-empty { color: var(--el-text-color-primary); opacity: .65; padding: 14px 0; }
.br-warn { color: var(--el-color-danger); opacity: 1; }
.br-detached {
  display: flex; align-items: center; gap: 6px; margin-bottom: 12px;
  padding: 8px 10px; border-radius: 6px; font-size: 12px;
  background: color-mix(in srgb, var(--el-color-warning) 10%, transparent);
}
.br-create { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 4px; }
.br-create :deep(.el-input) { max-width: 320px; }
.br-hint { font-size: 12px; opacity: .55; margin-bottom: 10px; }
.br-error {
  display: flex; align-items: flex-start; gap: 8px; margin: 10px 0;
  padding: 8px 10px; border-radius: 6px; font-size: 13px;
  background: color-mix(in srgb, var(--el-color-danger) 8%, transparent);
  color: var(--el-color-danger);
}
.br-error__text { flex: 1; white-space: pre-wrap; word-break: break-all; }
.br-error__close { color: var(--el-color-danger); min-height: 20px; height: 20px; }
.br-list-head { display: flex; align-items: center; gap: 8px; margin: 14px 0 6px; }
.br-list-title { font-weight: 600; }
.br-list-count {
  min-width: 20px; text-align: center; border-radius: 999px;
  background: var(--gold-tint); font-size: 12px; padding: 1px 7px;
}
.br-list { list-style: none; margin: 0; padding: 0; border: 1px solid var(--el-border-color); border-radius: 8px; overflow: hidden; }
.br-item + .br-item { border-top: 1px solid var(--el-border-color-lighter); }
.br-row { display: flex; align-items: center; gap: 8px; min-height: 36px; padding: 0 10px; font-size: 13px; }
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
  font-size: 11px; padding: 1px 6px; border-radius: 999px;
  background: var(--el-color-primary); color: var(--el-bg-color);
}
.br-row__head { opacity: .5; font-family: ui-monospace, monospace; font-size: 12px; }
.br-row__ops { margin-left: auto; display: inline-flex; align-items: center; gap: 8px; }
.br-row__reason { font-size: 12px; opacity: .55; }
.br-commits {
  border-top: 1px dashed var(--el-border-color-lighter);
  background: var(--el-fill-color-lighter);
  padding: 4px 12px 8px 42px;
}
.br-commits__state { font-size: 12px; color: var(--el-text-color-secondary); padding: 6px 0; display: flex; align-items: center; gap: 6px; }
.br-commits__error { display: flex; align-items: center; gap: 6px; font-size: 12px; color: var(--el-color-danger); padding: 4px 0; }
.br-commits__error-text { flex: 1; word-break: break-all; }
.br-spinner { display: inline-flex; }
.br-commit-list { list-style: none; margin: 0; padding: 0; }
.br-commit { display: flex; align-items: baseline; gap: 10px; padding: 4px 0; font-size: 12.5px; }
.br-commit + .br-commit { border-top: 1px solid var(--el-border-color-extra-light); }
.br-commit__sha {
  font-family: ui-monospace, monospace; color: var(--el-text-color-secondary);
  flex: none; cursor: default;
}
.br-commit__subject { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.br-commit__meta { flex: none; display: inline-flex; gap: 10px; color: var(--el-text-color-secondary); }
.br-commit__time { min-width: 64px; text-align: right; }
.br-commit-more { font-size: 12.5px; margin-top: 2px; }
.spin { animation: br-spin 1s linear infinite; }
@keyframes br-spin { to { transform: rotate(360deg); } }
</style>
