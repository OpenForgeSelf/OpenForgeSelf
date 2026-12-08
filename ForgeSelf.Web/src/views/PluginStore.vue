<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import PageHead from '@/components/PageHead.vue'
import EmptyState from '@/components/EmptyState.vue'
import GithubBindDialog from '@/components/github/GithubBindDialog.vue'
import PluginSourcePanel from '@/components/plugins/PluginSourcePanel.vue'
import { githubAccountApi } from '@/services/githubAccountApi'
import { usePluginStore } from '@/stores/plugin'
import { usePluginManifestStore } from '@/stores/pluginManifest'
import { useOpenPage } from '@/composables/useOpenPage'
import { lucideIconSvg } from '@/data/featureIcons'
import type { PluginInfo, PluginCategory, PluginVersionInfo } from '@/types/plugin'
import { PluginState } from '@/types/plugin'
import { ElMessage, ElMessageBox } from 'element-plus'

const { openPage } = useOpenPage()
const pluginStore = usePluginStore()
const manifestStore = usePluginManifestStore()

/** PageHead 动态标题：随 tab / 分类切换。 */
const headerTitle = computed(() => {
  if (activeTab.value === 'recommended') return '推荐插件'
  if (activeTab.value === 'popular') return '热门插件'
  if (activeTab.value === 'installed') return '已安装插件'
  return selectedCategory.value === 'all' ? '全部插件' : selectedCategory.value
})

/** 插件 id → 前端页面 route（来自插件清单 frontend.route；未声明页面则无入口）。 */
const routeById = computed<Map<string, string>>(() => {
  const m = new Map<string, string>()
  for (const it of manifestStore.manifest) {
    const route = it.frontend?.route
    if (route) m.set(it.id, route)
  }
  return m
})

/** 打开插件自身页面；仅当插件已启用且声明了 route 时可达。 */
function openPluginPage(plugin: PluginInfo): void {
  const route = routeById.value.get(plugin.id)
  if (route) openPage(route, plugin.name)
}

/** 插件图标：iconUrl 优先；无则从清单 frontend.icon 映射 lucide（剥 fa- 前缀）；再无则名称首字兜底。 */
/** 插件图标：iconUrl 优先；无则从清单 frontend.icon 映射 lucide（剥 fa- 前缀）；再无则名称首字兜底。 */
const iconErrorIds = ref<Set<string>>(new Set())

function onIconError(plugin: PluginInfo): void {
  iconErrorIds.value = new Set(iconErrorIds.value).add(plugin.id)
}

function pluginIconSvg(plugin: PluginInfo): string {
  const raw = manifestStore.manifest.find((m) => m.id === plugin.id)?.frontend?.icon ?? ''
  return lucideIconSvg(raw.replace(/^fa-/, ''))
}

/** 状态徽标 CSS 类名：后端 state 是数字枚举（0-10），反查名后小写（running/stopped/error/notloaded…）。 */
function pluginStateClass(state: PluginState): string {
  return PluginState[state]?.toLowerCase() ?? 'unknown'
}

/** 状态徽标中文文案。 */
function pluginStateLabel(state: PluginState): string {
  switch (state) {
    case PluginState.NotLoaded:
      return '未加载'
    case PluginState.Loaded:
      return '已加载'
    case PluginState.Initializing:
      return '初始化中'
    case PluginState.Initialized:
      return '已初始化'
    case PluginState.Starting:
      return '启动中'
    case PluginState.Running:
      return '运行中'
    case PluginState.Stopping:
      return '停止中'
    case PluginState.Stopped:
      return '已停止'
    case PluginState.Destroying:
      return '销毁中'
    case PluginState.Destroyed:
      return '已销毁'
    case PluginState.Error:
      return '错误'
    default:
      return '未知'
  }
}

const activeTab = ref<'all' | 'recommended' | 'popular' | 'installed'>('all')
const searchKeyword = ref('')
const selectedCategory = ref<string>('all')
const sortBy = ref<'installs' | 'updated' | 'name'>('installs')
const debounceTimer = ref<number | null>(null)

const categories = computed<PluginCategory[]>(() => pluginStore.categories)

const sortOptions = [
  { value: 'installs', label: '安装量' },
  { value: 'updated', label: '更新时间' },
  { value: 'name', label: '名称' }
]

const filteredPlugins = computed(() => {
  let result = [...pluginStore.plugins]

  if (activeTab.value === 'installed') {
    result = result.filter(p => p.state !== PluginState.NotLoaded)
  }

  if (searchKeyword.value.trim()) {
    const keyword = searchKeyword.value.toLowerCase().trim()
    result = result.filter(p =>
      p.name.toLowerCase().includes(keyword) ||
      p.description.toLowerCase().includes(keyword) ||
      p.author.toLowerCase().includes(keyword) ||
      p.tags.some(t => t.toLowerCase().includes(keyword))
    )
  }

  if (selectedCategory.value !== 'all') {
    result = result.filter(p => p.category === selectedCategory.value)
  }

  switch (sortBy.value) {
    case 'installs':
      result.sort((a, b) => b.installCount - a.installCount)
      break
    case 'updated':
      result.sort((a, b) => {
        const aTime = a.updatedAt ? new Date(a.updatedAt).getTime() : 0
        const bTime = b.updatedAt ? new Date(b.updatedAt).getTime() : 0
        return bTime - aTime
      })
      break
    case 'name':
      result.sort((a, b) => a.name.localeCompare(b.name, 'zh-CN'))
      break
  }

  return result
})

function handleSearchInput(): void {
  if (debounceTimer.value) {
    clearTimeout(debounceTimer.value)
  }
  debounceTimer.value = window.setTimeout(() => {
    loadPlugins()
  }, 300)
}

function handleTabChange(tab: 'all' | 'recommended' | 'popular' | 'installed'): void {
  activeTab.value = tab
  if (tab === 'recommended') {
    pluginStore.loadRecommendedPlugins()
  } else if (tab === 'popular') {
    pluginStore.loadPopularPlugins()
  } else {
    loadPlugins()
  }
}

function handleCategoryChange(category: string): void {
  selectedCategory.value = category
}

function handleCardClick(plugin: PluginInfo): void {
  openPage(`/plugins/${plugin.id}`, plugin.name)
}

async function handleToggle(plugin: PluginInfo): Promise<void> {
  const enable = !plugin.isEnabled
  try {
    if (plugin.isEnabled) {
      await pluginStore.disablePlugin(plugin.id)
    } else {
      await pluginStore.enablePlugin(plugin.id)
    }
    ElMessage.success({ message: enable ? `已启用「${plugin.name}」` : `已禁用「${plugin.name}」`, offset: 60 })
  } catch (e) {
    ElMessage.error({ message: e instanceof Error ? e.message : '切换插件状态失败', offset: 60 })
  }
}

const sourceVisible = ref(false)
const sourcePlugin = ref<PluginInfo | null>(null)

function openSource(plugin: PluginInfo): void {
  sourcePlugin.value = plugin
  sourceVisible.value = true
}

const installGithub = ref('')
const installNuget = ref('')
const installZip = ref<File | null>(null)
const installDll = ref<File | null>(null)
const confirmActivate = ref(false)
const installBusy = ref(false)
const installError = ref('')

// ── GitHub 绑定前置检查（绑定 UX 二轮：install-precheck / armed-resume）──
// GitHub 源安装前先看绑定态：未绑定不直接打 404/401，而是武装本次安装并弹绑定框；绑定成功自动续装。
const bindDialogVisible = ref(false)
const githubBound = ref<boolean | null>(null) // null=尚未查询
const githubArmed = ref(false)
const githubPrecheckHint = ref('')

async function ensureGithubBindingChecked(): Promise<boolean> {
  if (githubBound.value !== null) return githubBound.value
  const res = await githubAccountApi.status()
  githubBound.value = !!(res.success && res.data?.bound)
  return githubBound.value
}

async function installSource(kind: 'github' | 'nuget'): Promise<void> {
  const locator = kind === 'github' ? installGithub.value.trim() : installNuget.value.trim()
  if (!locator) return
  installBusy.value = true
  installError.value = ''
  try {
    if (kind === 'github') {
      const bound = await ensureGithubBindingChecked()
      if (!bound) {
        // 武装备份：记住本次安装意图，引导先绑定；绑定成功后自动续装
        githubArmed.value = true
        githubPrecheckHint.value = '安装 GitHub 源插件需要先绑定 GitHub 账号（私有仓库凭据）'
        bindDialogVisible.value = true
        installBusy.value = false
        return
      }
    }
    await pluginStore.installFromSource(kind, locator, confirmActivate.value)
    ElMessage.success({ message: confirmActivate.value ? '已安装并激活' : '已暂存，可在版本历史里激活', offset: 60 })
  } catch (e) {
    const message = e instanceof Error ? e.message : String(e)
    installError.value = message
    ElMessage.error({ message, offset: 60 })
  } finally {
    installBusy.value = false
  }
}

/** 绑定成功：解除武装并自动续装（armed-resume） */
function onGithubBound(accountLogin: string): void {
  githubBound.value = true
  githubPrecheckHint.value = `已绑定 ${accountLogin}，继续安装中…`
  if (githubArmed.value && installGithub.value.trim()) {
    githubArmed.value = false
    void installSource('github')
  }
}

function resumeArmedGithubInstall(): void {
  githubArmed.value = false
  void installSource('github')
}

function onZipPicked(event: Event): void {
  const file = (event.target as HTMLInputElement).files?.[0] ?? null
  installError.value = ''
  if (file && !file.name.toLowerCase().endsWith('.zip')) {
    installError.value = '请选择 .zip 安装包'
    installZip.value = null
    ElMessage.warning({ message: '请选择 .zip 安装包', offset: 60 })
    return
  }
  installZip.value = file
}

function onDllPicked(event: Event): void {
  const file = (event.target as HTMLInputElement).files?.[0] ?? null
  installError.value = ''
  if (file && !file.name.toLowerCase().endsWith('.dll')) {
    installError.value = '请选择带内嵌清单的 .dll'
    installDll.value = null
    ElMessage.warning({ message: '请选择带内嵌清单的 .dll', offset: 60 })
    return
  }
  installDll.value = file
}

async function uploadPackage(file: File | null): Promise<void> {
  if (!file) return
  installBusy.value = true
  installError.value = ''
  try {
    await pluginStore.installPlugin(file)
    ElMessage.success({ message: '安装包已处理', offset: 60 })
  } catch (e) {
    const message = e instanceof Error ? e.message : String(e)
    installError.value = message
    ElMessage.error({ message, offset: 60 })
  } finally {
    installBusy.value = false
  }
}

async function handleActivate(plugin: PluginInfo, version: string): Promise<void> {
  try {
    await ElMessageBox.confirm(`确定将「${plugin.name}」激活为 v${version}？`, '激活此版本', {
      confirmButtonText: '激活',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return
  }
  try {
    await pluginStore.activatePlugin(plugin.id, version)
    ElMessage.success({ message: `已激活 v${version}`, offset: 60 })
    versionsVisible.value = false
    await loadPlugins()
  } catch (e) {
    ElMessage.error({ message: `激活失败: ${e instanceof Error ? e.message : String(e)}`, offset: 60 })
  }
}
const versionsVisible = ref(false)
const versionsLoading = ref(false)
const activeVersions = ref<PluginVersionInfo[]>([])
const activePlugin = ref<PluginInfo | null>(null)

async function openVersions(plugin: PluginInfo): Promise<void> {
  activePlugin.value = plugin
  versionsVisible.value = true
  versionsLoading.value = true
  try {
    await pluginStore.loadPluginVersions(plugin.id)
    if (pluginStore.error) {
      ElMessage.error({ message: pluginStore.error, offset: 60 })
      activeVersions.value = []
    } else {
      activeVersions.value = [...pluginStore.versions]
    }
  } catch (e) {
    ElMessage.error({ message: `获取版本历史失败: ${e instanceof Error ? e.message : String(e)}`, offset: 60 })
    activeVersions.value = []
  } finally {
    versionsLoading.value = false
  }
}

async function handleUpdate(plugin: PluginInfo): Promise<void> {
  try {
    await ElMessageBox.confirm(`确定将「${plugin.name}」更新到最新版本？更新后可在版本历史中回滚。`, '更新插件', {
      confirmButtonText: '更新',
      cancelButtonText: '取消',
      type: 'warning'
    })
  } catch {
    return // 用户取消：不发请求
  }
  try {
    await pluginStore.updatePlugin(plugin.id)
    ElMessage.success({ message: '插件更新成功', offset: 60 })
    await loadPlugins()
  } catch (e) {
    ElMessage.error({ message: `更新失败: ${e instanceof Error ? e.message : String(e)}`, offset: 60 })
  }
}

async function loadPlugins(): Promise<void> {
  const params: { keyword?: string; category?: string } = {}

  if (searchKeyword.value.trim()) {
    params.keyword = searchKeyword.value.trim()
  }
  if (selectedCategory.value !== 'all') {
    params.category = selectedCategory.value
  }

  await pluginStore.loadPlugins(params)
}

onMounted(() => {
  pluginStore.loadCategories()
  loadPlugins()
  if (!manifestStore.loaded) {
    manifestStore.loadManifest()
  }
})
</script>

<template>
  <div class="plugin-store-page">
    <aside class="sidebar">
      <div class="sidebar-header">
        <h2 class="sidebar-title">插件市场</h2>
      </div>

      <div class="sidebar-section">
        <h3 class="section-title">分类</h3>
        <div class="category-list">
          <button
            class="category-item"
            :class="{ active: selectedCategory === 'all' }"
            @click="handleCategoryChange('all')"
          >
            <span class="category-icon">📦</span>
            <span class="category-name">全部插件</span>
            <span class="category-count">{{ pluginStore.plugins.length }}</span>
          </button>
          <button
            v-for="cat in categories"
            :key="cat.name"
            class="category-item"
            :class="{ active: selectedCategory === cat.name }"
            @click="handleCategoryChange(cat.name)"
          >
            <span class="category-icon">{{ cat.icon }}</span>
            <span class="category-name">{{ cat.name }}</span>
            <span class="category-count">{{ cat.count }}</span>
          </button>
        </div>
      </div>

      <div class="sidebar-section">
        <h3 class="section-title">管理</h3>
        <div class="nav-list">
          <router-link to="/plugins/updates" class="nav-item">
            <span class="nav-icon">🔄</span>
            <span class="nav-name">可更新</span>
            <span v-if="pluginStore.updates.length > 0" class="nav-badge">
              {{ pluginStore.updates.length }}
            </span>
          </router-link>
          <router-link to="/plugins/import-export" class="nav-item">
            <span class="nav-icon">📥</span>
            <span class="nav-name">导入导出</span>
          </router-link>
          <router-link to="/plugins/scaffolder" class="nav-item">
            <span class="nav-icon">🛠️</span>
            <span class="nav-name">开发脚手架</span>
          </router-link>
        </div>
      </div>

      <div class="sidebar-section">
        <h3 class="section-title">安装</h3>
        <div class="install-box">
          <label class="install-label">GitHub 仓库</label>
          <input v-model="installGithub" class="install-input" type="url" placeholder="https://github.com/owner/repo" />
          <p class="install-hint">这里安装的是 Release 包。要克隆源码，请在插件卡片上点「源码」。</p>
          <el-button
            type="primary"
            class="install-btn"
            :disabled="installBusy || !installGithub.trim()"
            :title="installGithub.trim() ? '下载该仓库最新 Release 并安装' : '先填写仓库地址'"
            data-test="install-github-btn"
            @click="installSource('github')"
          >
            从 GitHub 安装
          </el-button>
          <p v-if="githubPrecheckHint" class="install-hint" data-test="github-precheck-hint">{{ githubPrecheckHint }}</p>
          <el-button
            v-if="githubArmed"
            type="primary"
            class="install-btn"
            data-test="resume-github-install"
            @click="resumeArmedGithubInstall"
          >
            已绑定 GitHub 账号，继续安装
          </el-button>
          <label class="install-label">NuGet 包名</label>
          <input v-model="installNuget" class="install-input" type="text" placeholder="HelloWorld 或 OpenForgeSelf.Plugin.HelloWorld" />
          <el-button type="primary" class="install-btn" :disabled="installBusy || !installNuget.trim()" @click="installSource('nuget')">
            从 NuGet 安装
          </el-button>
          <label class="install-check">
            <input v-model="confirmActivate" type="checkbox" />
            本次确认激活
          </label>
          <p v-if="!confirmActivate" class="install-hint">未勾选时只暂存，稍后在版本历史里激活。</p>
          <label class="install-label">本地 ZIP</label>
          <input class="install-input" type="file" accept=".zip" @change="onZipPicked" />
          <el-button type="primary" class="install-btn" :disabled="installBusy || !installZip" @click="uploadPackage(installZip)">上传 ZIP</el-button>
          <label class="install-label">本地 DLL</label>
          <input class="install-input" type="file" accept=".dll" @change="onDllPicked" />
          <el-button type="primary" class="install-btn" :disabled="installBusy || !installDll" @click="uploadPackage(installDll)">上传 DLL</el-button>
          <p v-if="installBusy" class="install-hint">正在提交…</p>
          <p v-if="installError" class="install-error">{{ installError }}</p>
          <p v-if="!installGithub && !installNuget && !installZip && !installDll && !installError" class="install-hint">填写地址或选择文件后再安装。</p>
        </div>
        <GithubBindDialog v-model="bindDialogVisible" @bound="onGithubBound" />
      </div>
    </aside>

    <main class="main-content">
      <PageHead eyebrow="Plugin Store · 插件市场" :title="headerTitle">
        <template #actions>
          <div class="sort-controls">
            <label class="sort-label">排序</label>
            <select v-model="sortBy" class="sort-select">
              <option v-for="opt in sortOptions" :key="opt.value" :value="opt.value">
                {{ opt.label }}
              </option>
            </select>
          </div>
        </template>
      </PageHead>

      <div class="tabs-bar">
        <el-button
          v-for="tab in [
            { value: 'all', label: '全部' },
            { value: 'recommended', label: '推荐' },
            { value: 'popular', label: '热门' },
            { value: 'installed', label: '已安装' }
          ]"
          :key="tab.value"
          text
          class="tab-btn"
          :class="{ active: activeTab === tab.value }"
          @click="handleTabChange(tab.value as any)"
        >
          {{ tab.label }}
        </el-button>
      </div>

      <div class="search-bar">
        <span class="search-icon">🔍</span>
        <input
          v-model="searchKeyword"
          type="text"
          class="search-input"
          placeholder="搜索插件名称、描述、标签或作者..."
          @input="handleSearchInput"
        />
        <el-button
          v-if="searchKeyword"
          size="small"
          class="clear-btn"
          @click="searchKeyword = ''; loadPlugins()"
        >
          ×
        </el-button>
      </div>

      <div class="results-info">
        <span v-if="!pluginStore.isLoading">
          共 {{ filteredPlugins.length }} 个插件
        </span>
      </div>

      <div v-if="pluginStore.isLoading" class="loading-state">
        <div class="loading-spinner" />
        <p>加载插件中...</p>
      </div>

      <EmptyState
        v-else-if="pluginStore.error && filteredPlugins.length === 0"
        title="插件列表没有加载出来"
        :sub="pluginStore.error"
      >
        <template #action>
          <el-button type="primary" @click="loadPlugins">重试</el-button>
        </template>
      </EmptyState>

      <EmptyState
        v-else-if="filteredPlugins.length === 0"
        icon=""
        :title="searchKeyword || selectedCategory !== 'all' ? '没有找到插件' : '暂无可用插件'"
        :sub="searchKeyword || selectedCategory !== 'all' ? '试试调整搜索条件或筛选条件' : '插件市场空空如也'"
      />

      <div v-else class="plugins-grid">
        <div
          v-for="plugin in filteredPlugins"
          :key="plugin.id"
          class="plugin-card glass"
          @click="handleCardClick(plugin)"
        >
          <div class="card-header-row">
            <div class="plugin-icon">
              <template v-if="plugin.iconUrl && !iconErrorIds.has(plugin.id)">
                <img :src="plugin.iconUrl" :alt="plugin.name" @error="onIconError(plugin)" />
              </template>
              <span v-else-if="pluginIconSvg(plugin)" class="plugin-icon-svg" v-html="pluginIconSvg(plugin)" />
              <span v-else class="icon-fallback">{{ plugin.name.charAt(0) }}</span>
            </div>
            <div class="plugin-title-group">
              <h3 class="plugin-name">{{ plugin.name }}</h3>
              <div class="title-badges">
                <span class="enabled-badge" :class="plugin.isEnabled ? 'on' : 'off'">
                  {{ plugin.isEnabled ? '已启用' : '已停用' }}
                </span>
                <span v-if="plugin.hasUpdate" class="update-chip">可更新</span>
              </div>
            </div>
            <div
              class="plugin-status-badge"
              :class="pluginStateClass(plugin.state)"
              :title="`运行状态：${pluginStateLabel(plugin.state)}（右上角）；启用状态见名称旁`"
            >
              {{ pluginStateLabel(plugin.state) }}
            </div>
          </div>

          <div class="card-body">
            <p class="plugin-desc">{{ plugin.description }}</p>
            <!-- 错误可见（PILOT-plugin-dev-experience FR-5.3）：Error 态插件直接展示失败原因，不再只有置灰按钮 -->
            <p
              v-if="plugin.error"
              class="plugin-error"
              :title="plugin.error"
            >
              ⚠ {{ plugin.error }}
            </p>
          </div>

          <div class="card-meta">
            <span class="meta-item">
              <span class="meta-icon">👤</span>
              <span>{{ plugin.author }}</span>
            </span>
            <span class="meta-item">
              <span class="meta-icon">⬇️</span>
              <span>{{ plugin.installCount }}</span>
            </span>
            <span class="meta-item">
              <span class="meta-icon">⭐</span>
              <span>{{ plugin.rating.toFixed(1) }}</span>
            </span>
          </div>

          <div class="card-footer">
            <div class="footer-left">
              <span class="plugin-version">v{{ plugin.version }}</span>
            </div>
            <div class="footer-actions">
              <el-button
                v-if="routeById.get(plugin.id)"
                size="small"
                
                class="open-page-btn"
                :disabled="!plugin.isEnabled"
                :title="plugin.isEnabled ? `打开 ${plugin.name} 页面` : '插件未启用，无法打开页面'"
                @click.stop="openPluginPage(plugin)"
              >
                打开页面
              </el-button>
              <el-button
                v-if="plugin.hasUpdate"
                size="small"
                class="update-btn"
                title="安装已暂存的更高版本。这不是拉取源码。"
                @click.stop="handleUpdate(plugin)"
              >
                更新版本
              </el-button>
              <el-button
                text
                size="small"
                class="source-btn"
                title="保存 Git 地址并拉取源码"
                data-test="plugin-source-btn"
                @click.stop="openSource(plugin)"
              >
                源码
              </el-button>
              <el-button
                size="small"
                class="toggle-btn"
                :class="{ active: plugin.isEnabled }"
                :disabled="plugin.state === PluginState.Error"
                :title="plugin.state === PluginState.Error ? (plugin.error || '插件处于错误状态，无法切换') : (plugin.isEnabled ? '禁用后页面入口会关闭' : '启用后可以打开插件页面')"
                @click.stop="handleToggle(plugin)"
              >
                {{ plugin.isEnabled ? '禁用' : '启用' }}
              </el-button>
              <el-button text size="small" class="version-btn" @click.stop="openVersions(plugin)">版本</el-button>
            </div>
          </div>
        </div>
      </div>
    </main>

    <ElDialog
      v-model="sourceVisible"
      :title="sourcePlugin ? `源码仓库 · ${sourcePlugin.name}` : '源码仓库'"
      width="520px"
      append-to-body
      destroy-on-close
    >
      <PluginSourcePanel v-if="sourcePlugin && sourceVisible" :plugin-id="sourcePlugin.id" />
    </ElDialog>

    <ElDialog v-model="versionsVisible" title="版本历史" width="560px" append-to-body>
      <div v-loading="versionsLoading" class="versions-body">
        <div v-if="!versionsLoading && activeVersions.length === 0" class="versions-empty">暂无版本历史。扁平目录安装的插件没有可切换的版本快照。</div>
        <div v-for="v in activeVersions" :key="v.version" class="version-row">
          <span class="version-tag">v{{ v.version }}</span>
          <span class="version-time">{{ v.releasedAt ?? '—' }}</span>
          <span class="version-notes">{{ v.releaseNotes || '无说明' }}</span>
          <el-button
            size="small"
            class="rollback-btn"
            :disabled="v.version === activePlugin?.version"
            @click="handleActivate(activePlugin!, v.version)"
          >
            {{ v.version === activePlugin?.version ? '当前版本' : '激活此版本' }}
          </el-button>
        </div>
      </div>
    </ElDialog>
  </div>
</template>

<style scoped>
.plugin-store-page {
  display: flex;
  min-height: 100%;
}

.sidebar {
  width: 260px;
  flex-shrink: 0;
  background: var(--el-bg-color-page);
  border-right: 1px solid var(--el-border-color);
  display: flex;
  flex-direction: column;
  overflow-y: auto;
}

.sidebar-header {
  padding: 20px 16px;
  border-bottom: 1px solid var(--el-border-color);
}

.sidebar-title {
  font-size: 18px;
  font-weight: 600;
  color: var(--el-text-color-primary);
  margin: 0;
}

.sidebar-section {
  padding: 16px;
  border-bottom: 1px solid var(--el-border-color);
}

.section-title {
  font-size: 12px;
  font-weight: 600;
  color: var(--el-text-color-secondary);
  text-transform: uppercase;
  letter-spacing: 0.5px;
  margin: 0 0 10px 0;
}

.category-list,
.nav-list {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.category-item {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 12px;
  border: none;
  background: none;
  border-radius: var(--el-border-radius-small);
  cursor: pointer;
  transition: all 150ms ease;
  text-align: left;
  width: 100%;
}

.category-item:hover {
  background: var(--el-fill-color);
}

.category-item.active {
  background: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
}

.category-icon {
  font-size: 18px;
  flex-shrink: 0;
}

.category-name {
  flex: 1;
  font-size: 14px;
  font-weight: 500;
}

.category-count {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-light);
  padding: 2px 8px;
  border-radius: 10px;
}

.category-item.active .category-count {
  background: var(--gold-tint-strong);
  color: var(--el-color-primary);
}

.nav-item {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 12px;
  border-radius: var(--el-border-radius-small);
  text-decoration: none;
  color: var(--el-text-color-regular);
  transition: all 150ms ease;
}

.nav-item:hover {
  background: var(--el-fill-color);
  color: var(--el-text-color-primary);
}

.nav-item.router-link-active {
  background: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
}

.nav-icon {
  font-size: 18px;
}

.nav-name {
  flex: 1;
  font-size: 14px;
  font-weight: 500;
}

.nav-badge {
  background: var(--el-color-danger);
  color: var(--el-color-white);
  font-size: 11px;
  font-weight: 600;
  padding: 2px 7px;
  border-radius: 10px;
  min-width: 18px;
  text-align: center;
}

.main-content {
  flex: 1;
  padding: 24px;
  overflow-y: auto;
  min-width: 0;
}

.content-header {
  margin-bottom: 20px;
}

.header-top {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  margin-bottom: 16px;
  flex-wrap: wrap;
  gap: 12px;
}

.page-title {
  font-size: 24px;
  font-weight: 600;
  color: var(--el-text-color-primary);
  margin: 0;
}

.sort-controls {
  display: flex;
  align-items: center;
  gap: 8px;
}

.sort-label {
  font-size: 13px;
  color: var(--el-text-color-secondary);
}

.sort-select {
  padding: 6px 10px;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-small);
  font-size: 13px;
  color: var(--el-text-color-primary);
  background: var(--el-bg-color);
  cursor: pointer;
}

.tabs-bar {
  display: flex;
  gap: 4px;
  margin-bottom: 16px;
  border-bottom: 2px solid var(--el-border-color);
}

.tab-btn {
  padding: 10px 18px;
  border: none;
  background: none;
  font-size: 14px;
  color: var(--el-text-color-secondary);
  cursor: pointer;
  border-bottom: 2px solid transparent;
  margin-bottom: -2px;
  transition: all 150ms ease;
  font-weight: 500;
}

.tab-btn:hover {
  color: var(--el-text-color-regular);
}

.tab-btn.active {
  color: var(--el-color-primary);
  border-bottom-color: var(--el-color-primary);
}

.search-bar {
  position: relative;
  display: flex;
  align-items: center;
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color);
  border-radius: 10px;
  padding: 0 12px;
  transition: border-color 150ms ease, box-shadow 150ms ease;
}

.search-bar:focus-within {
  border-color: var(--el-color-primary);
  box-shadow: 0 0 0 2px var(--gold-tint-strong);
}

.search-icon {
  font-size: 16px;
  margin-right: 10px;
}

.search-input {
  flex: 1;
  height: 40px;
  border: none;
  background: transparent;
  font-size: 14px;
  color: var(--el-text-color-primary);
}

.search-input::placeholder {
  color: var(--el-text-color-secondary);
}

.clear-btn {
  width: 22px;
  height: 22px;
  border: none;
  background: var(--el-fill-color-light);
  border-radius: 50%;
  font-size: 14px;
  color: var(--el-text-color-secondary);
  cursor: pointer;
  display: flex;
  align-items: center;
  justify-content: center;
}

.clear-btn:hover {
  background: var(--el-fill-color-light);
}

.results-info {
  font-size: 13px;
  color: var(--el-text-color-secondary);
  margin-bottom: 16px;
}

.plugins-grid {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(280px, 1fr));
  gap: 16px;
}

.plugin-card {
  padding: 18px;
  cursor: pointer;
  transition: transform var(--dur-fast) var(--ease-out), box-shadow var(--dur-fast) var(--ease-out);
  position: relative;
  display: flex;
  flex-direction: column;
}

.plugin-card:hover {
  box-shadow: 0 0 0 1px var(--border-brand), 0 8px 24px color-mix(in srgb, var(--el-bg-color-page) 45%, transparent);
  transform: translateY(-1px);
}

.card-header-row {
  display: flex;
  align-items: flex-start;
  gap: 12px;
  margin-bottom: 12px;
}

.plugin-icon {
  width: 48px;
  height: 48px;
  border-radius: 10px;
  background: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  flex-shrink: 0;
}
.plugin-icon img {
  width: 28px;
  height: 28px;
  object-fit: contain;
}
.plugin-icon-svg {
  display: flex;
  align-items: center;
  justify-content: center;
}

.icon-fallback {
  font-size: 20px;
  font-weight: 600;
  color: var(--el-color-primary);
  line-height: 1;
}

.plugin-status-badge {
  font-size: 11px;
  padding: 3px 8px;
  border-radius: 10px;
  font-weight: 500;
}

.plugin-status-badge.running {
  background: color-mix(in srgb, var(--el-color-success) 15%, transparent);
  color: var(--el-color-success);
}

.plugin-status-badge.stopped {
  background: color-mix(in srgb, var(--el-text-color-disabled) 12%, transparent);
  color: var(--el-text-color-regular);
}

.plugin-status-badge.error {
  background: color-mix(in srgb, var(--el-color-danger) 15%, transparent);
  color: var(--el-color-danger);
}

.plugin-status-badge.notloaded {
  background: color-mix(in srgb, var(--el-text-color-disabled) 12%, transparent);
  color: var(--el-text-color-regular);
}

.card-body {
  flex: 1;
  margin-bottom: 14px;
}

.plugin-title-group {
  flex: 1;
  min-width: 0;
}
.plugin-name {
  font-size: 15px;
  font-weight: 600;
  color: var(--el-text-color-primary);
  margin: 0;
  line-height: 1.4;
}
.title-badges {
  display: flex;
  align-items: center;
  gap: 6px;
  margin-top: 5px;
  flex-wrap: wrap;
}
.update-chip {
  font-size: 11px;
  padding: 2px 8px;
  border-radius: 10px;
  font-weight: 500;
  white-space: nowrap;
  background: var(--el-color-warning-light-9);
  color: var(--el-color-warning);
}

.plugin-desc {
  font-size: 13px;
  color: var(--el-text-color-regular);
  line-height: 1.5;
  margin: 0;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
}

/* 插件错误原因展示（0 自定义 token：仅 --el-* 变量） */
.plugin-error {
  font-size: 12px;
  color: var(--el-color-danger);
  background: color-mix(in srgb, var(--el-color-danger) 8%, transparent);
  border: 1px solid color-mix(in srgb, var(--el-color-danger) 30%, transparent);
  border-radius: 4px;
  padding: 4px 8px;
  margin: 8px 0 0;
  line-height: 1.4;
  display: -webkit-box;
  -webkit-line-clamp: 3;
  -webkit-box-orient: vertical;
  overflow: hidden;
  word-break: break-all;
}

.card-meta {
  display: flex;
  gap: 14px;
  margin-bottom: 14px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
}

.meta-item {
  display: flex;
  align-items: center;
  gap: 4px;
}

.meta-icon {
  font-size: 12px;
}

.card-footer {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding-top: 14px;
  border-top: 1px solid var(--el-border-color);
}

.footer-left {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}

.plugin-version {
  font-size: 13px;
  color: var(--el-text-color-secondary);
  font-weight: 500;
}

.enabled-badge {
  font-size: 11px;
  padding: 2px 8px;
  border-radius: 10px;
  font-weight: 500;
  white-space: nowrap;
}

.enabled-badge.on {
  background: color-mix(in srgb, var(--el-color-success) 15%, transparent);
  color: var(--el-color-success);
}

.enabled-badge.off {
  background: color-mix(in srgb, var(--el-text-color-disabled) 12%, transparent);
  color: var(--el-text-color-regular);
}

/* 卡片 footer 操作按钮：统一尺寸（高 28px、同字号/圆角/边框），仅按角色换色 */
.footer-actions button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  height: 28px;
  padding: 0 12px;
  border: 1px solid var(--el-border-color);
  border-radius: 6px;
  background: var(--el-bg-color);
  font-size: 12px;
  font-weight: 500;
  line-height: 1;
  white-space: nowrap;
  color: var(--el-text-color-regular);
  cursor: pointer;
  transition: all 150ms ease;
}

.footer-actions button:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}

.open-page-btn {
  background: var(--el-fill-color-light);
  color: var(--el-color-primary);
}
.open-page-btn:hover:not(:disabled) {
  border-color: var(--el-color-primary);
  background: var(--el-color-primary-light-9);
}

.update-btn {
  background: var(--el-bg-color);
  border-color: var(--el-color-warning);
  color: var(--el-color-warning);
}
.update-btn:hover:not(:disabled) {
  background: var(--el-color-warning);
  color: var(--el-color-white);
}

.toggle-btn:hover:not(:disabled) {
  border-color: var(--el-color-primary);
  color: var(--el-color-primary);
}
.toggle-btn.active {
  background: var(--el-fill-color-light);
  border-color: var(--el-color-danger);
  color: var(--el-color-danger);
}
.toggle-btn.active:hover {
  background: color-mix(in srgb, var(--el-color-danger) 10%, transparent);
}

.version-btn {
  background: var(--el-fill-color-light);
  color: var(--el-text-color-secondary);
}
.version-btn:hover {
  border-color: var(--el-color-primary);
  color: var(--el-color-primary);
}
.install-box {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 0 16px 16px;
}
.install-label {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.install-input {
  width: 100%;
  box-sizing: border-box;
  border: 1px solid var(--el-border-color);
  background: var(--el-bg-color);
  color: var(--el-text-color-primary);
  border-radius: 6px;
  padding: 6px 8px;
  font-size: 12px;
}
.install-btn {
  height: 28px;
  border: 1px solid var(--el-color-primary);
  background: var(--el-bg-color);
  color: var(--el-color-primary);
  border-radius: 6px;
  font-size: 12px;
  cursor: pointer;
}
.install-btn:disabled {
  opacity: 0.45;
  cursor: not-allowed;
}
.install-check,
.install-hint {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.install-error {
  font-size: 12px;
  color: var(--el-color-danger);
}
.versions-body {
  min-height: 60px;
}
.versions-empty {
  text-align: center;
  color: var(--el-text-color-secondary);
  padding: 24px 0;
  font-size: 13px;
}
.version-row {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 4px;
  border-bottom: 1px solid var(--el-border-color-lighter);
}
.version-row:last-child {
  border-bottom: none;
}
.version-tag {
  font-family: monospace;
  font-size: 13px;
  font-weight: 600;
  color: var(--el-color-primary);
  min-width: 72px;
}
.version-time {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  min-width: 130px;
}
.version-notes {
  flex: 1;
  font-size: 12px;
  color: var(--el-text-color-regular);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.rollback-btn {
  font-size: 12px;
  padding: 2px 10px;
  border-radius: 6px;
  border: 1px solid var(--el-color-danger);
  color: var(--el-color-danger);
  background: transparent;
  cursor: pointer;
}
.rollback-btn:hover:not(:disabled) {
  background: var(--el-color-danger);
  color: var(--el-color-white);
}
.rollback-btn:disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

.footer-actions {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
  flex-wrap: wrap;
  min-width: 0;
}

.loading-state,
.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  padding: 60px 20px;
  text-align: center;
}

.loading-spinner {
  width: 40px;
  height: 40px;
  border: 3px solid var(--el-border-color);
  border-top-color: var(--el-color-primary);
  border-radius: 50%;
  animation: spin 0.8s linear infinite;
  margin-bottom: 16px;
}

@keyframes spin {
  to { transform: rotate(360deg); }
}

.loading-state p {
  color: var(--el-text-color-secondary);
  margin: 0;
}

.empty-icon {
  font-size: 56px;
  margin-bottom: 16px;
}

.empty-state h3 {
  font-size: 18px;
  font-weight: 600;
  color: var(--el-text-color-primary);
  margin: 0 0 8px 0;
}

.empty-state p {
  color: var(--el-text-color-secondary);
  margin: 0;
}

@media (max-width: 1024px) {
  .sidebar {
    width: 220px;
  }
}

@media (max-width: 768px) {
  .sidebar {
    display: none;
  }

  .main-content {
    padding: 16px;
  }

  .plugins-grid {
    grid-template-columns: 1fr;
  }
}
</style>
