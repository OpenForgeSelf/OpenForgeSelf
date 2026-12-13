<script setup lang="ts">
/**
 * Git 视图（第六栏，需求 03-git-panel + 04-git-branches + 05-git-remote）：页签形式。
 * 「改动」页签（默认）：恰两组（更改 / 暂存的更改）+ 各自目录树（G-AC1.1）；目录节点显示 count（G-AC3.1）、
 * 首层默认展开（G-AC3.3）；非 git 仓库 / 未装 git / 超时是设计内结果：展示可读原因，不是报错
 * （G-AC1.2）；超上限 500 显示截断提示（G-AC9.4）。
 * 远端同步（05）：分支旁 ↑N ↓N 徽标（待推送 / 待拉取，无上游隐藏）+ 待提交徽标；
 * 获取（fetch）/ 拉取（pull --ff-only）/ 推送（push，确认弹窗），操作后回读刷新计数。
 * 「分支管理」页签：本地分支列表（标识当前）+ 创建 / 切换 / 安全删除（GitBranchesView）。
 */
import { computed, nextTick, ref, watch } from 'vue'
import { ic } from '../icons'
import { currentProject, go } from '../workbenchStore'
import {
  getGitStatus, fetchGitRemote, pushGitRemote, pullGitRemote,
  refreshFailedOf, refreshMessageOf,
  type GitStatusData, type GitTreeNode,
} from '../../gitApi'
import { confirmDialog } from '../../confirm'
import { errorMessage, pushBranchMessage, runWithConfirm } from '../../confirmOps'
import { showToast } from '../../toast'
import GitBranchesView from './GitBranchesView.vue'
import { ElButton } from 'element-plus'

type GitTab = 'changes' | 'branches'
/** 页签顺序（方向键循环切换用）。 */
const TABS: GitTab[] = ['changes', 'branches']
/** 默认显示「改动」页签（需求 04-git-branches B-FR1）。 */
const tab = ref<GitTab>('changes')
/** 页签容器：方向键切换后把焦点移到新选中页签。 */
const tabList = ref<HTMLElement | null>(null)

/**
 * 选中页签。roving tabindex：只有选中页签在 Tab 序内（未选中 tabindex=-1），
 * 配合 aria-controls 指向对应面板 id。
 */
function selectTab(t: GitTab, moveFocus = false): void {
  tab.value = t
  if (moveFocus) void nextTick(() => focusSelectedTab())
}

/** 焦点移到当前选中页签（方向键切换后保持焦点连续）。 */
function focusSelectedTab(): void {
  tabList.value?.querySelector<HTMLElement>('.git-tab[aria-selected="true"]')?.focus()
}

/**
 * 左右方向键在页签间循环切换并移动焦点
 * （WAI-ARIA tabs 模式；范式抄 Plugins/DesignSystem/web/src/shell/ModeBar.vue）。
 */
function moveTab(step: number): void {
  const i = TABS.indexOf(tab.value)
  selectTab(TABS[(i + step + TABS.length) % TABS.length], true)
}

const p = computed(() => currentProject())
const loading = ref(false)
const loadError = ref<string | null>(null)
const unavailable = ref<string | null>(null)
const data = ref<GitStatusData | null>(null)
const expanded = ref<Set<string>>(new Set())
const branchesView = ref<InstanceType<typeof GitBranchesView> | null>(null)

const unstaged = computed(() => data.value?.groups.find((g) => g.key === 'unstaged') ?? null)
const staged = computed(() => data.value?.groups.find((g) => g.key === 'staged') ?? null)

interface Row {
  node: GitTreeNode
  depth: number
  /** 目录的展开键：根不前缀，逐级 /name 拼接（与首层默认展开的 key 一致）。 */
  dirKey: string
}

function flatten(nodes: GitTreeNode[], depth: number, prefix: string): Row[] {
  const rows: Row[] = []
  for (const n of nodes) {
    const dirKey = prefix ? `${prefix}/${n.name}` : n.name
    rows.push({ node: n, depth, dirKey })
    if (n.type === 'dir' && expanded.value.has(dirKey)) {
      rows.push(...flatten(n.children ?? [], depth + 1, dirKey))
    }
  }
  return rows
}

const unstagedRows = computed(() => (unstaged.value ? flatten(unstaged.value.tree, 0, '') : []))
const stagedRows = computed(() => (staged.value ? flatten(staged.value.tree, 0, '') : []))

/** 首层目录默认展开（G-AC3.3）：载入新数据后重建展开集，depth-0 目录全部展开。 */
function applyExpandDefaults(d: GitStatusData | null) {
  const next = new Set<string>()
  for (const g of d?.groups ?? []) {
    for (const n of g.tree) {
      if (n.type === 'dir') next.add(n.name)
    }
  }
  expanded.value = next
}

function toggle(row: Row) {
  // 折叠目录不展开：深层子目录后端不返回，无内容可展（2026-12-10 深目录折叠）
  if (row.node.type !== 'dir' || row.node.folded) return
  const next = new Set(expanded.value)
  if (next.has(row.dirKey)) next.delete(row.dirKey)
  else next.add(row.dirKey)
  expanded.value = next
}

async function refresh() {
  const project = p.value
  if (!project) return
  loading.value = true
  loadError.value = null
  unavailable.value = null
  try {
    const result = await getGitStatus(project.id)
    if (result.available && result.data) {
      data.value = result.data
      applyExpandDefaults(result.data)
    } else {
      data.value = null
      expanded.value = new Set()
      unavailable.value = result.reason ?? 'Git 状态不可用'
    }
  } catch (e) {
    data.value = null
    expanded.value = new Set()
    loadError.value = e instanceof Error ? e.message : String(e)
  } finally {
    loading.value = false
  }
}

/** 顶栏刷新按当前页签派发（改动页签刷新状态；分支页签委托子组件刷新列表）。 */
function refreshActive() {
  if (tab.value === 'changes') void refresh()
  else branchesView.value?.refresh()
}

const activeLoading = computed(() =>
  tab.value === 'changes' ? loading.value : branchesView.value?.loading === true)

watch(() => p.value?.id, () => { void refresh() }, { immediate: true })

const truncNote = computed(() =>
  data.value?.truncated
    ? '变更数超过上限 500，仅显示前 500 条（total 已按上限截断）'
    : '')

/* ---------- 远端同步（需求 05-git-remote） ---------- */

/** 待提交总数 = 更改 + 暂存（VS Code 式一枚徽标说清「有多少要提交」）。 */
const pendingCount = computed(() => (unstaged.value?.count ?? 0) + (staged.value?.count ?? 0))

/** 远端操作进行中（fetch/push/pull 共用互斥，避免并发网络操作）。 */
const opBusy = ref(false)
/**
 * 远端操作失败留痕（常驻，可关闭；§3.4「操作成败可见」）。
 * 成功走 toast —— 与同页分支管理（GitBranchesView）同一反馈范式，避免同一页两套反馈。
 */
const opError = ref<string | null>(null)

/** 把操作返回的刷新状态落回视图（与 refresh 同口径：重建首层展开）。 */
function applyFreshStatus(d: GitStatusData) {
  data.value = d
  applyExpandDefaults(d)
}

/**
 * 远端操作「已提交但状态刷新失败」的统一处理（S4 写与读解耦）。
 *
 * 后端语义：git 命令**已落地**（success=true），只是操作后的状态回读失败 →
 * 返回的是**兜底状态**（两组空分组、计数全空）。若界面直接铺上去，用户会看到
 * 「0 项待提交」「无变更」——误以为远端没推上去（真去重试 → 可能引发二次副作用）。
 *
 * 这里做两件事：
 * 1. toast 明确告知「已提交，但状态刷新失败：<原因>」；
 * 2. **单独再触发一次**状态刷新（GET /git/status）——用真实状态覆盖兜底值。
 *
 * @param d 写操作返回的状态数据
 * @param action 文案里的动作名（如「推送」）
 */
function handleRefreshFailed(d: GitStatusData | undefined, action: string): boolean {
  if (!refreshFailedOf(d)) return false
  const reason = refreshMessageOf(d, '请手动刷新 Git 状态后确认。')
  showToast(`${action}已提交，但状态刷新失败：${reason}`, 'warning')
  // 兜底状态不可信 → 单独再取一次真实状态
  void refresh()
  return true
}

/** 获取 / 拉取（无破坏性，不弹确认；无上游时按钮已禁用，这里兜底拦一道）。 */
async function runRemoteOp(kind: 'fetch' | 'pull') {
  const project = p.value
  if (!project || opBusy.value || !data.value?.upstream) return
  opBusy.value = true
  opError.value = null
  try {
    const fresh = kind === 'fetch' ? await fetchGitRemote(project.id) : await pullGitRemote(project.id)
    applyFreshStatus(fresh)
    if (!handleRefreshFailed(fresh, kind === 'fetch' ? '获取' : '拉取')) {
      showToast(kind === 'fetch' ? '已获取，↑↓ 计数已按远端刷新' : '已拉取并快进合并', 'success')
    }
  } catch (e) {
    opError.value = errorMessage(e)
    showToast(`${kind === 'fetch' ? '获取' : '拉取'}失败：${opError.value}`, 'error')
  } finally {
    opBusy.value = false
  }
}

/** 推送：对外写操作，走二次确认（取消 → 一个请求都不发）；未设置上游时文案明示首推建跟踪。 */
async function doPush() {
  const project = p.value
  if (!project || opBusy.value) return
  const result = await runWithConfirm({
    title: '推送',
    message: pushBranchMessage(data.value?.branch ?? '', data.value?.upstream ?? null, data.value?.ahead ?? 0),
    confirm: confirmDialog,
    action: () => pushGitRemote(project.id),
  })
  if (result.outcome === 'cancelled') return
  if (result.outcome === 'done') {
    const fresh = result.data as GitStatusData
    applyFreshStatus(fresh)
    if (!handleRefreshFailed(fresh, '推送')) {
      showToast('已推送，↑ 计数已归零', 'success')
    }
  } else {
    opError.value = result.error ?? '推送失败'
    showToast(`推送失败：${opError.value}`, 'error')
  }
}
</script>

<template>
  <div class="proj-header">
    <div class="proj-lead">
      <span class="wb-eyebrow">{{ p?.name }}</span>
      <h2>Git</h2>
    </div>
    <div class="proj-tools">
      <el-button text class="btn-icon" aria-label="刷新" :disabled="activeLoading" @click="refreshActive()">
        <span v-html="ic('refresh', activeLoading ? 'spin' : '')"></span>
      </el-button>
      <a class="link-btn" href="#/dashboard" @click.prevent="go('/dashboard')">
        返回概览 <span v-html="ic('external', 'sm')"></span>
      </a>
    </div>
  </div>

  <!-- 页签：改动（默认）/ 分支管理（WAI-ARIA tabs：aria-controls + roving tabindex + 方向键切换） -->
  <div ref="tabList" class="git-tabs" role="tablist" aria-label="Git 视图页签">
    <button id="git-tab-changes" type="button" class="git-tab" :class="{ selected: tab === 'changes' }"
            role="tab" data-test="git-tab-changes"
            :aria-selected="tab === 'changes'"
            aria-controls="git-panel-changes"
            :tabindex="tab === 'changes' ? 0 : -1"
            @click="selectTab('changes')"
            @keydown.left.prevent="moveTab(-1)"
            @keydown.right.prevent="moveTab(1)"
            @keydown.home.prevent="selectTab(TABS[0], true)"
            @keydown.end.prevent="selectTab(TABS[TABS.length - 1], true)">
      改动
    </button>
    <button id="git-tab-branches" type="button" class="git-tab" :class="{ selected: tab === 'branches' }"
            role="tab" data-test="git-tab-branches"
            :aria-selected="tab === 'branches'"
            aria-controls="git-panel-branches"
            :tabindex="tab === 'branches' ? 0 : -1"
            @click="selectTab('branches')"
            @keydown.left.prevent="moveTab(-1)"
            @keydown.right.prevent="moveTab(1)"
            @keydown.home.prevent="selectTab(TABS[0], true)"
            @keydown.end.prevent="selectTab(TABS[TABS.length - 1], true)">
      分支管理
    </button>
  </div>

  <!-- 面板：两个 tabpanel 常驻 DOM（v-show 隐藏），保证 aria-controls 指向的 id 始终存在 -->
  <div v-show="tab === 'changes'" id="git-panel-changes" role="tabpanel" aria-labelledby="git-tab-changes"
       class="proj-canvas">
    <div v-if="loading && !data" class="git-empty">读取 Git 状态中…</div>
    <div v-else-if="loadError" class="git-empty git-warn">读取失败：{{ loadError }}</div>
    <div v-else-if="unavailable" class="git-empty">{{ unavailable }}</div>

    <template v-else-if="data">
      <div class="git-meta">
        <template v-if="data.branch">
          <span class="git-branch"><span v-html="ic('branch', 'sm')"></span>{{ data.branch }}</span>
          <span v-if="data.upstream" class="git-sync" data-test="git-sync-counts" :title="`上游 ${data.upstream}`">
            <span class="git-sync__up" title="待推送（本地领先上游）">↑{{ data.ahead ?? 0 }}</span>
            <span class="git-sync__down" title="待拉取（落后上游）">↓{{ data.behind ?? 0 }}</span>
          </span>
          <span v-else class="git-sync-none" title="未设置上游分支：推送会自动建立跟踪">未设置上游</span>
        </template>
        <span v-else class="git-branch git-branch--detached">未在任何分支上（detached）</span>
        <span v-if="data.head" class="git-head">{{ data.head }}</span>
        <span class="git-pending" data-test="git-pending-count"
              title="待提交 = 更改 + 暂存；操作「获取/拉取/推送」后自动刷新">
          {{ pendingCount }} 项待提交（更改 {{ unstaged?.count ?? 0 }} / 暂存 {{ staged?.count ?? 0 }}）
        </span>
        <span class="git-ops">
          <span class="git-ops__wrap" :title="data.upstream ? '' : '未设置上游分支'">
            <el-button size="small" :disabled="opBusy || !data.upstream" data-test="git-fetch-btn"
                       @click="runRemoteOp('fetch')">获取</el-button>
          </span>
          <span class="git-ops__wrap" :title="data.upstream ? '' : '未设置上游分支：请先推送建立跟踪'">
            <el-button size="small" :disabled="opBusy || !data.upstream" data-test="git-pull-btn"
                       @click="runRemoteOp('pull')">拉取</el-button>
          </span>
          <span class="git-ops__wrap" :title="opBusy ? '远端操作进行中' : ''">
            <el-button size="small" type="primary" plain :disabled="opBusy" data-test="git-push-btn"
                       @click="doPush()">推送</el-button>
          </span>
        </span>
      </div>

      <!-- 远端操作失败留痕（常驻，可关闭）；成功走 toast，与分支管理同一反馈范式 -->
      <div v-if="opError" class="git-op-error" data-test="git-op-error">
        <span class="git-op-error__text">{{ opError }}</span>
        <el-button text class="git-op-error__close" aria-label="关闭错误提示" @click="opError = null">
          <span v-html="ic('close', 'sm')"></span>
        </el-button>
      </div>

      <div v-if="truncNote" class="git-truncated">{{ truncNote }}</div>

      <div v-for="group in [unstaged, staged]" :key="group?.key" class="git-group">
        <div class="git-group__head">
          <span class="git-group__label">{{ group?.label }}</span>
          <span class="git-group__count">{{ group?.count ?? 0 }}</span>
        </div>
        <div v-if="!group || group.tree.length === 0" class="git-empty git-empty--inset">无变更</div>
        <ul v-else class="git-tree">
          <li v-for="(row, i) in (group.key === 'unstaged' ? unstagedRows : stagedRows)"
              :key="group.key + i + row.dirKey"
              class="git-row"
              :class="{ 'git-row--dir': row.node.type === 'dir', 'is-open': row.node.type === 'dir' && expanded.has(row.dirKey), 'is-folded': row.node.folded }"
              :style="{ paddingLeft: 10 + row.depth * 16 + 'px' }"
              :role="row.node.type === 'dir' && !row.node.folded ? 'button' : undefined"
              :tabindex="row.node.type === 'dir' && !row.node.folded ? 0 : undefined"
              @click="toggle(row)"
              @keydown.enter.prevent="toggle(row)">
            <span class="git-row__chev" aria-hidden="true"><span v-html="ic('chevron', 'sm')"></span></span>
            <span class="git-row__name" :title="row.node.oldPath ? `${row.node.oldPath} → ${row.node.name}` : row.node.name">
              {{ row.node.name }}
            </span>
            <span v-if="row.node.oldPath" class="git-row__old">{{ row.node.oldPath }} →</span>
            <!-- 深目录折叠提示（2026-12-10）：层级达上限的目录，深层条目不返回 -->
            <span v-if="row.node.folded" class="git-row__folded" data-test="git-folded-badge"
                  :title="`目录层级过深，深层 ${row.node.foldedCount ?? 0} 项已折叠`">
              深层 {{ row.node.foldedCount ?? 0 }} 项已折叠
            </span>
            <span v-if="row.node.type === 'dir'" class="git-row__count">{{ row.node.count ?? 0 }}</span>
            <span v-else class="git-row__status" :class="'st-' + (row.node.status ?? '?')">{{ row.node.status }}</span>
          </li>
        </ul>
      </div>
    </template>
  </div>

  <!-- 分支管理面板：外壳常驻（aria-controls 目标 id），子组件仍按需挂载（不预取分支数据） -->
  <div v-show="tab === 'branches'" id="git-panel-branches" role="tabpanel" aria-labelledby="git-tab-branches"
       class="git-panel">
    <GitBranchesView v-if="tab === 'branches'" ref="branchesView" />
  </div>
</template>

<style scoped>
.proj-tools { display: flex; align-items: center; gap: 8px; }
/* 页签条：flex:none 防止在纵向 flex 列里被压缩（PC-019 家族） */
.git-tabs {
  display: flex; gap: 2px; padding: 0 24px; background: var(--el-bg-color);
  border-bottom: 1px solid var(--el-border-color);
  flex: none;
}
/* 分支管理面板外壳：透传高度/滚动（子组件自带 .proj-canvas） */
.git-panel { display: flex; flex-direction: column; flex: 1; min-height: 0; }
.git-tab {
  appearance: none; background: none; border: none; cursor: pointer;
  font: inherit; font-size: 13px; font-weight: 500; color: var(--el-text-color-secondary);
  padding: 8px 12px; border-radius: var(--el-border-radius-small) var(--el-border-radius-small) 0 0;
}
.git-tab:hover { background: var(--gold-tint); color: var(--el-text-color-primary); }
.git-tab.selected {
  color: var(--el-color-primary); background: var(--gold-tint); font-weight: 600;
  box-shadow: inset 0 -2px 0 var(--el-color-primary);
}
.git-empty { color: var(--el-text-color-primary); opacity: .65; padding: 14px 0; }
.git-empty--inset { padding: 8px 0; }
.git-warn { color: var(--el-color-danger); opacity: 1; }
.git-meta { display: flex; align-items: center; gap: 10px; margin-bottom: 10px; }
.git-branch { display: inline-flex; align-items: center; gap: 5px; font-weight: 600; }
.git-branch--detached { font-weight: 400; opacity: .7; }
.git-head { color: var(--el-text-color-secondary); font-family: ui-monospace, monospace; font-size: 12px; }
/* ↑↓ 同步徽标（需求 05）：↑ 待推送 / ↓ 待拉取；无上游显示占位说明 */
.git-sync { display: inline-flex; gap: 4px; }
.git-sync__up, .git-sync__down {
  min-width: 20px; text-align: center; border-radius: var(--radius-md);
  font-size: 12px; font-weight: 600; padding: 1px 7px;
}
.git-sync__up { background: var(--gold-tint); color: var(--gold-400); }
.git-sync__down {
  background: color-mix(in srgb, var(--el-color-primary) 12%, transparent);
  color: var(--el-color-primary);
}
.git-sync-none { font-size: 12px; color: var(--el-text-color-secondary); }
.git-pending { font-size: 12px; opacity: .65; }
.git-ops { margin-left: auto; display: inline-flex; gap: 8px; }
.git-ops__wrap { display: inline-flex; }
/* disabled 按钮吞鼠标事件会让 span 的 title 失效，pointer-events 交还父级 */
.git-ops__wrap .el-button.is-disabled { pointer-events: none; }
/* 远端失败留痕：与分支管理 .br-error 同一范式（页内常驻 + 可关闭） */
.git-op-error {
  display: flex; align-items: flex-start; gap: 8px; margin: 10px 0;
  padding: 8px 10px; border-radius: var(--radius-md); font-size: 13px; line-height: 1.55;
  background: color-mix(in srgb, var(--el-color-danger) 8%, transparent);
  color: var(--el-color-danger);
}
.git-op-error__text { flex: 1; white-space: pre-wrap; word-break: break-all; }
.git-op-error__close { color: var(--el-color-danger); min-height: 20px; height: 20px; }
.git-truncated {
  margin-bottom: 10px; padding: 6px 10px; border-radius: 6px;
  background: var(--gold-tint);
  font-size: 12px;
}
.git-group { margin-bottom: 16px; }
.git-group__head { display: flex; align-items: baseline; gap: 8px; margin-bottom: 6px; }
.git-group__label { font-weight: 600; }
.git-group__count {
  min-width: 20px; text-align: center; border-radius: var(--radius-md);
  background: var(--gold-tint);
  font-size: 12px; padding: 1px 7px;
}
.git-tree { list-style: none; margin: 0; padding: 0; border: 1px solid var(--el-border-color); border-radius: 8px; overflow: hidden; }
.git-row {
  display: flex; align-items: center; gap: 6px; min-height: 28px;
  padding-right: 10px; font-size: 13px;
}
.git-row + .git-row { border-top: 1px solid var(--el-border-color-lighter); }
.git-row--dir { cursor: pointer; user-select: none; }
.git-row__chev { display: inline-flex; width: 14px; color: var(--el-text-color-primary); opacity: .5; transition: transform .15s; }
.git-row:not(.git-row--dir) .git-row__chev { visibility: hidden; }
.git-row.is-open > .git-row__chev :deep(svg) { transform: rotate(180deg); }
.git-row__name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.git-row__old { color: var(--el-text-color-secondary); font-size: 12px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
.git-row__count { margin-left: auto; color: var(--el-text-color-secondary); font-size: 12px; }
/* 深目录折叠（2026-12-10）：折叠目录不可展开（深层不返回），徽标说明深层条目数 */
.git-row.is-folded { cursor: default; }
.git-row.is-folded .git-row__chev { visibility: hidden; }
.git-row__folded {
  margin-left: auto; font-size: 12px; border-radius: 4px;
  padding: 1px 6px; background: var(--gold-tint); color: var(--el-text-color-secondary);
}
.git-row.is-folded .git-row__count { margin-left: 0; }
.git-row__status {
  margin-left: auto; min-width: 18px; text-align: center; border-radius: 4px;
  font-family: ui-monospace, monospace; font-size: 12px; padding: 1px 4px;
}
.st-M { background: var(--gold-tint); color: var(--gold-400); }
.st-A { background: color-mix(in srgb, var(--el-color-success) 14%, transparent); color: var(--el-color-success); }
.st-D { background: color-mix(in srgb, var(--el-color-danger) 12%, transparent); color: var(--el-color-danger); }
.st-R { background: color-mix(in srgb, var(--cinnabar-400) 10%, transparent); color: var(--cinnabar-400); }
.st-U { background: color-mix(in srgb, var(--el-color-warning) 12%, transparent); color: var(--el-color-warning); }
.st-\? { background: var(--gold-tint); opacity: .8; }
/* 图标由 v-html 注入（ic() 生成的 <svg class="ic spin">），拿不到 scoped 的 data-v 属性
   → scoped 下的 .spin 会编译成 .spin[data-v-xxx]，永远匹配不到（2026-12-13 S6 实测：
   animationName=none、getAnimations().length=0）。必须用 :deep 命中注入的 svg。 */
:deep(svg.ic.spin) { animation: git-spin 1s linear infinite; }
@keyframes git-spin { to { transform: rotate(360deg); } }
/* 动效降级（2026-12-13 S6）：范式抄 DbAdmin/DbAdminView.vue 与 AgentHub/AgentHubConversation.vue */
@media (prefers-reduced-motion: reduce) {
  :deep(svg.ic.spin) { animation: none; }
  .git-row__chev { transition: none; }
}
</style>
