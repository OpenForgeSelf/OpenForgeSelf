<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElButton } from 'element-plus'
import { useFileToolsStore } from '../stores/fileTools'
import { useFolderScanStore } from '../stores/fileToolFolders'
import { scanIdFromSearch } from '../deepLink'
import type { FileToolTab } from '../types/fileTools'
import { fileToolsApi } from '../services/fileToolsApi'
import { fetchPluginVersion } from '../services/pluginMeta'
import RenamePanel from '../components/RenamePanel.vue'
import CleanupPanel from '../components/CleanupPanel.vue'
import ArchivePanel from '../components/ArchivePanel.vue'
import StatsPanel from '../components/StatsPanel.vue'
import FoldersPanel from '../components/FoldersPanel.vue'

const store = useFileToolsStore()
const folders = useFolderScanStore()

/** 铁律13：标题旁显示**已加载**版本，走查时不必去插件管理页就能确认更新有没有生效 */
const pluginVersion = ref('')

onMounted(async () => {
  pluginVersion.value = await fetchPluginVersion('file-tools')
  const scanId = scanIdFromSearch(window.location.search)
  if (scanId.trim()) {
    store.setTab('folders')
    await folders.focusScan(String(scanId))
  }
})

interface TabItem {
  key: FileToolTab
  label: string
  icon: string
}

const tabs: TabItem[] = [
  { key: 'rename', label: '批量重命名', icon: '📝' },
  { key: 'cleanup', label: '批量清理', icon: '🧹' },
  { key: 'archive', label: '压缩解压', icon: '📦' },
  { key: 'stats', label: '文件统计', icon: '📊' },
  { key: 'folders', label: '目录排行', icon: '🗂️' }
]

function handleTabChange(tab: FileToolTab): void {
  store.setTab(tab)
}
</script>

<template>
  <div class="file-tools-view">
    <header class="view-header">
      <div class="view-eyebrow">File Tools · 文件工具箱</div>
      <h1 class="view-title">
        文件工具箱
        <span v-if="pluginVersion" class="ft-version">v{{ pluginVersion }}</span>
      </h1>
      <p class="view-subtitle">批量重命名、文件清理、压缩解压、文件统计、目录大小排行等实用工具</p>
    </header>

    <div class="tool-tabs" role="tablist">
      <button
        v-for="tab in tabs"
        :key="tab.key"
        class="tab-item"
        :class="{ active: store.currentTab === tab.key }"
        role="tab"
        :aria-selected="store.currentTab === tab.key"
        @click="handleTabChange(tab.key)"
      >
        <span class="tab-icon">{{ tab.icon }}</span>
        <span class="tab-label">{{ tab.label }}</span>
      </button>
    </div>

    <div v-if="store.error" class="error-banner" role="alert">
      <span class="error-icon">⚠️</span>
      <span class="error-message">{{ store.error }}</span>
      <el-button text circle class="error-close" aria-label="关闭错误提示" @click="store.clearError()">
        ✕
      </el-button>
    </div>

    <div v-if="store.isProcessing" class="progress-bar">
      <div class="progress-fill" :style="{ width: store.progress + '%' }" />
    </div>

    <div class="tool-content">
      <RenamePanel v-if="store.currentTab === 'rename'" />
      <CleanupPanel v-else-if="store.currentTab === 'cleanup'" />
      <ArchivePanel v-else-if="store.currentTab === 'archive'" />
      <StatsPanel v-else-if="store.currentTab === 'stats'" />
      <FoldersPanel v-else-if="store.currentTab === 'folders'" />
    </div>

    <footer class="status-bar">
      <div class="status-left">
        <span v-if="store.currentTab === 'rename'" class="status-item">
          已选文件: {{ store.selectedFileCount }} 个
        </span>
        <span v-else-if="store.currentTab === 'cleanup'" class="status-item">
          待清理: {{ store.cleanupPreview.filter(i => i.selected).length }} 个
          ({{ fileToolsApi.formatFileSize(store.totalCleanupSize) }})
        </span>
        <span v-else-if="store.currentTab === 'stats' && store.statsData" class="status-item">
          文件总数: {{ store.statsData.fileCount }} 个
        </span>
      </div>
      <div class="status-right">
        <span v-if="store.isProcessing" class="status-processing">处理中...</span>
      </div>
    </footer>
  </div>
</template>

<style scoped>
.file-tools-view {
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 20px;
  height: 100%;
  overflow: hidden;
  box-sizing: border-box;
}

.view-header {
  flex-shrink: 0;
}

.view-eyebrow {
  font-family: var(--font-mono, monospace);
  font-size: 10px;
  letter-spacing: 0.18em;
  text-transform: uppercase;
  color: var(--el-color-primary);
  margin-bottom: 4px;
}

.view-title {
  font-family: var(--font-display, serif);
  font-size: 26px;
  font-weight: 700;
  letter-spacing: 0.05em;
  line-height: 1.2;
  color: var(--el-text-color-primary);
  margin: 0 0 4px 0;
  display: flex;
  align-items: center;
  gap: 10px;
}

.ft-version {
  font-family: var(--font-mono, monospace);
  font-size: 11px;
  font-weight: 400;
  padding: 2px 8px;
  border-radius: var(--el-border-radius-small);
  background-color: var(--gold-tint);
  color: var(--el-color-primary);
}

.view-subtitle {
  font-size: 14px;
  color: var(--el-text-color-regular);
  margin: 0;
}

.tool-tabs {
  display: flex;
  gap: 4px;
  padding: 8px;
  background-color: var(--el-fill-color-light);
  border-radius: 8px;
  overflow-x: auto;
  flex-shrink: 0;
}

.tab-item {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 10px 16px;
  border: none;
  background: transparent;
  border-radius: 6px;
  color: var(--el-text-color-regular);
  font-size: 14px;
  white-space: nowrap;
  transition: all 0.2s ease;
  cursor: pointer;
}

.tab-item:hover {
  background-color: var(--el-fill-color);
  color: var(--el-text-color-primary);
}

.tab-item.active {
  background-color: var(--glass-strong-bg);
  color: var(--el-color-primary);
  box-shadow: var(--el-box-shadow-lighter);
  font-weight: 500;
}

.tab-icon {
  font-size: 16px;
}

.tab-label {
  font-size: 14px;
}

.error-banner {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 12px 16px;
  background: color-mix(in srgb, var(--el-color-error) 10%, transparent);
  border: 1px solid color-mix(in srgb, var(--el-color-error) 24%, transparent);
  border-radius: var(--el-border-radius-base);
  color: var(--el-color-error);
  flex-shrink: 0;
}

.error-icon {
  font-size: 18px;
  flex-shrink: 0;
}

.error-message {
  flex: 1;
  font-size: 14px;
}

.error-close {
  background: none;
  border: none;
  font-size: 16px;
  color: var(--el-color-warning);
  cursor: pointer;
  padding: 4px;
  line-height: 1;
  opacity: 0.7;
  transition: opacity 0.2s;
}

.error-close:hover {
  opacity: 1;
}

.progress-bar {
  height: 4px;
  background-color: var(--el-border-color);
  border-radius: 2px;
  overflow: hidden;
  flex-shrink: 0;
}

.progress-fill {
  height: 100%;
  background-color: var(--el-color-primary);
  border-radius: 2px;
  transition: width 0.3s ease;
}

.tool-content {
  flex: 1;
  min-height: 0;
  overflow: auto;
}

.status-bar {
  display: flex;
  justify-content: space-between;
  align-items: center;
  padding: 8px 16px;
  background-color: var(--el-bg-color-page);
  border-top: 1px solid var(--el-border-color);
  border-radius: 0 0 8px 8px;
  flex-shrink: 0;
  font-size: 13px;
  color: var(--el-text-color-secondary);
}

.status-left {
  display: flex;
  gap: 16px;
}

.status-item {
  display: flex;
  align-items: center;
  gap: 4px;
}

.status-processing {
  color: var(--el-color-primary);
  font-weight: 500;
}

@media (max-width: 640px) {
  .file-tools-view {
    padding: 12px;
    gap: 12px;
  }

  .view-title {
    font-size: 20px;
  }

  .view-subtitle {
    font-size: 13px;
  }

  .tab-label {
    display: none;
  }

  .tab-item {
    padding: 10px 12px;
  }
}
</style>