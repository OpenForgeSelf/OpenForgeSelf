<script setup lang="ts">
import { onMounted, onUnmounted, ref, computed } from 'vue'
import { useRoute } from 'vue-router'
import { monitorPidFromQuery } from '@/services/runtimeDeepLink'
import PageHead from '@/components/PageHead.vue'
import { useSystemMonitorStore } from '@/stores/systemMonitor'
import { systemMonitorApi } from '@/services/systemMonitorApi'

const store = useSystemMonitorStore()
const route = useRoute()
const highlightPid = computed(() => monitorPidFromQuery(route.query as Record<string, unknown>))
const processKeyword = ref('')
const sortField = ref<'cpuUsage' | 'memoryUsage' | 'name' | 'pid'>('cpuUsage')
const sortDir = ref<'asc' | 'desc'>('desc')

const filteredProcesses = computed(() => {
  let list = [...(store.processes ?? [])]
  if (processKeyword.value) {
    const kw = processKeyword.value.toLowerCase()
    list = list.filter(p => p.name.toLowerCase().includes(kw))
  }
  list.sort((a, b) => {
    const dir = sortDir.value === 'desc' ? -1 : 1
    if (sortField.value === 'name') return a.name.localeCompare(b.name) * dir
    return (a[sortField.value] - b[sortField.value]) * dir
  })
  return list
})

function toggleSort(field: 'cpuUsage' | 'memoryUsage' | 'name' | 'pid') {
  if (sortField.value === field) {
    sortDir.value = sortDir.value === 'desc' ? 'asc' : 'desc'
  } else {
    sortField.value = field
    sortDir.value = 'desc'
  }
}

function sortIcon(field: string) {
  if (sortField.value !== field) return '↕'
  return sortDir.value === 'desc' ? '↓' : '↑'
}

// CPU gauge conic gradient style
function cpuGaugeStyle(pct: number) {
  const deg = (pct / 100) * 360
  return { background: `conic-gradient(var(--el-color-primary) ${deg}deg, var(--el-fill-color-light) ${deg}deg)` }
}

// Memory breakdown (approximate from overview)
const memoryBreakdown = computed(() => {
  const mem = store.overview?.memory
  if (!mem) return { system: 0, app: 0, cache: 0 }
  const systemBytes = mem.used * 0.5
  const appBytes = mem.used * 0.3
  const cacheBytes = mem.available
  return { system: systemBytes, app: appBytes, cache: cacheBytes }
})

const cpuHistoryLast12 = computed(() => {
  return store.cpuHistory.slice(-12)
})

function formatLastUpdate(timestamp: number): string {
  if (!timestamp) return '--'
  return new Date(timestamp).toLocaleTimeString('zh-CN')
}

async function handleKillProcess(pid: number): Promise<void> {
  await store.killProcess(pid)
}

onMounted(() => {
  store.connect()
  void store.loadProcesses().then(async () => {
    const pid = highlightPid.value
    if (pid <= 0 || store.processes.some((row) => row.pid === pid)) return
    const one = await systemMonitorApi.getProcess(pid)
    if (one && !store.processes.some((row) => row.pid === pid)) store.processes.unshift(one)
  })
})

onUnmounted(() => {
  store.disconnect()
})
</script>

<template>
  <div class="system-monitor-view">
    <!-- Ambient glow -->
    <div class="ambient-glow" aria-hidden="true" />

    <div class="page-content">
      <!-- ===== PAGE HEADER（设计稿 PageHead 统一规格） ===== -->
      <PageHead
        eyebrow="System Monitor · 系统监控"
        title="资源 · 进程 · 日志"
      >
        <template #actions>
          <span class="live-badge">
            <span class="live-dot" />
            实时
          </span>
          <span class="refresh-hint">数据每 2 秒刷新</span>
          <div class="connection-status" :class="{ connected: store.isConnected }">
            <span class="status-dot" />
            <span class="status-text">{{ store.isConnected ? '已连接' : '已断开' }}</span>
          </div>
          <span class="update-time">{{ formatLastUpdate(store.lastUpdateTime) }}</span>
        </template>
      </PageHead>

      <!-- Error banner -->
      <div v-if="store.error" class="error-banner" role="alert">
        <span class="error-msg">{{ store.error }}</span>
        <el-button text circle class="error-close" @click="store.clearError()">✕</el-button>
      </div>

      <!-- ===== TOP STATS ROW (4 cards) ===== -->
      <div class="stats-grid">
        <!-- CPU -->
        <div class="stat-card">
          <div class="stat-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <rect
                x="4"
                y="4"
                width="16"
                height="16"
                rx="2"
              />
              <rect x="9" y="9" width="6" height="6" />
              <path d="M15 2v2M15 20v2M2 15h2M2 9h2M20 15h2M20 9h2M9 2v2M9 20v2" />
            </svg>
            <span class="stat-label">CPU 使用率</span>
          </div>
          <div class="stat-body">
            <div class="cpu-gauge" :style="cpuGaugeStyle(store.overview?.cpu.totalUsage || 0)">
              <span class="cpu-gauge-value">{{ (store.overview?.cpu.totalUsage || 0).toFixed(0) }}%</span>
            </div>
            <div class="stat-detail">
              <div class="stat-value">{{ (store.overview?.cpu.totalUsage || 0).toFixed(1) }}%</div>
              <div class="stat-sub">{{ store.overview?.cpu.perCoreUsage.length || '--' }} 核</div>
            </div>
          </div>
        </div>

        <!-- 内存 -->
        <div class="stat-card">
          <div class="stat-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <rect
                x="4"
                y="4"
                width="16"
                height="16"
                rx="2"
              />
              <path d="M9 4v16M15 4v16" />
            </svg>
            <span class="stat-label">内存</span>
          </div>
          <div class="stat-body-col">
            <div class="stat-value-row">
              <span class="stat-big">{{ store.overview?.memory ? systemMonitorApi.formatBytes(store.overview.memory.used, 1) : '--' }}</span>
              <span class="stat-divider">/</span>
              <span class="stat-dim">{{ store.overview?.memory ? systemMonitorApi.formatBytes(store.overview.memory.total, 1) : '--' }}</span>
            </div>
            <div class="h-bar-track">
              <div class="h-bar-fill" :style="{ width: (store.overview?.memory.usagePercent || 0) + '%', background: 'var(--el-color-info)' }" />
            </div>
            <div class="h-bar-labels">
              <span>{{ (store.overview?.memory.usagePercent || 0).toFixed(0) }}% 已用</span>
              <span style="color: var(--el-color-info);">{{ store.overview?.memory ? systemMonitorApi.formatBytes(store.overview.memory.available, 1) : '--' }} 可用</span>
            </div>
          </div>
        </div>

        <!-- 磁盘 -->
        <div class="stat-card">
          <div class="stat-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <line x1="22" y1="12" x2="2" y2="12" />
              <path d="M5.45 5.11L2 12v6a2 2 0 002 2h16a2 2 0 002-2v-6l-3.45-6.89A2 2 0 0016.76 4H7.24a2 2 0 00-1.79 1.11z" />
              <line x1="6" y1="16" x2="6.01" y2="16" />
              <line x1="10" y1="16" x2="10.01" y2="16" />
            </svg>
            <span class="stat-label">磁盘</span>
          </div>
          <div class="stat-body-col">
            <div class="stat-value-row">
              <span class="stat-big">{{ store.overview?.disks ? systemMonitorApi.formatBytes(store.overview.disks.reduce((s, d) => s + d.usedSpace, 0), 1) : '--' }}</span>
              <span class="stat-divider">/</span>
              <span class="stat-dim">{{ store.overview?.disks ? systemMonitorApi.formatBytes(store.overview.disks.reduce((s, d) => s + d.totalSize, 0), 1) : '--' }}</span>
            </div>
            <div class="h-bar-track">
              <div class="h-bar-fill" :style="{ width: Math.min(100, (store.overview?.disks?.reduce((s, d) => s + d.usedSpace, 0) || 0) / Math.max(1, (store.overview?.disks?.reduce((s, d) => s + d.totalSize, 0) || 1)) * 100) + '%', background: 'var(--el-color-success)' }" />
            </div>
            <div class="h-bar-labels">
              <span>{{ ((store.overview?.disks?.reduce((s, d) => s + d.usagePercent, 0) ?? 0) / Math.max(1, store.overview?.disks?.length ?? 1)).toFixed(1) }}% 已用</span>
              <span style="color: var(--el-color-success);">{{ store.overview?.disks ? systemMonitorApi.formatBytes(store.overview.disks.reduce((s, d) => s + d.freeSpace, 0), 1) : '--' }} 可用</span>
            </div>
          </div>
        </div>

        <!-- 网络 -->
        <div class="stat-card">
          <div class="stat-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <path d="M5 12.55a11 11 0 0114.08 0" />
              <path d="M1.42 9a16 16 0 0121.16 0" />
              <path d="M8.53 16.11a6 6 0 016.95 0" />
              <line x1="12" y1="20" x2="12.01" y2="20" />
            </svg>
            <span class="stat-label">网络</span>
          </div>
          <div class="stat-body-col">
            <div class="net-row">
              <span class="net-up-icon">
                <svg
                  width="12"
                  height="12"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.5"
                ><line x1="12" y1="19" x2="12" y2="5" /><polyline points="5 12 12 5 19 12" /></svg>
              </span>
              <span class="net-up-value">{{ store.overview?.network ? systemMonitorApi.formatSpeed(store.overview.network.uploadSpeed) : '--' }}</span>
            </div>
            <div class="net-row">
              <span class="net-down-icon">
                <svg
                  width="12"
                  height="12"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.5"
                ><line x1="12" y1="5" x2="12" y2="19" /><polyline points="19 12 12 19 5 12" /></svg>
              </span>
              <span class="net-down-value">{{ store.overview?.network ? systemMonitorApi.formatSpeed(store.overview.network.downloadSpeed) : '--' }}</span>
            </div>
          </div>
        </div>
      </div>

      <!-- ===== MIDDLE SECTION (2 columns) ===== -->
      <div class="middle-grid">
        <!-- CPU History Bar Chart -->
        <div class="section-card">
          <div class="section-card-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <line x1="18" y1="20" x2="18" y2="10" /><line x1="12" y1="20" x2="12" y2="4" /><line x1="6" y1="20" x2="6" y2="14" />
            </svg>
            <span class="section-card-title">CPU 历史</span>
            <span class="section-card-badge">最近 12 次</span>
          </div>
          <div class="bar-chart">
            <div
              v-for="(point, i) in cpuHistoryLast12"
              :key="i"
              class="bar"
              :class="{ 'bar-current': i === cpuHistoryLast12.length - 1 }"
              :style="{ height: Math.max(4, point.value) + '%' }"
              :title="point.value.toFixed(1) + '%'"
            />
          </div>
          <div class="bar-axis">
            <span>24s 前</span>
            <span style="color: var(--el-color-primary);">当前</span>
          </div>
        </div>

        <!-- Memory Breakdown Stacked Bar -->
        <div class="section-card">
          <div class="section-card-header">
            <svg
              width="14"
              height="14"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2"
              stroke-linecap="round"
              stroke-linejoin="round"
            >
              <path d="M21.21 15.89A10 10 0 118 2.83" />
              <path d="M22 12A10 10 0 0012 2v10z" />
            </svg>
            <span class="section-card-title">内存占用分布</span>
          </div>
          <div class="stacked-bar-track">
            <div
              class="stacked-bar-seg"
              :style="{ width: (memoryBreakdown.system / Math.max(1, (store.overview?.memory.total || 1)) * 100) + '%', background: 'var(--el-color-info)' }"
            >
              {{ systemMonitorApi.formatBytes(memoryBreakdown.system, 1) }}
            </div>
            <div
              class="stacked-bar-seg"
              :style="{ width: (memoryBreakdown.app / Math.max(1, (store.overview?.memory.total || 1)) * 100) + '%', background: 'var(--el-color-primary)' }"
            >
              {{ systemMonitorApi.formatBytes(memoryBreakdown.app, 1) }}
            </div>
            <div
              class="stacked-bar-seg seg-last"
              :style="{ width: (memoryBreakdown.cache / Math.max(1, (store.overview?.memory.total || 1)) * 100) + '%', background: 'var(--el-color-success)' }"
            >
              {{ systemMonitorApi.formatBytes(memoryBreakdown.cache, 1) }}
            </div>
          </div>
          <div class="legend">
            <div class="legend-item">
              <span class="legend-dot" style="background: var(--el-color-info);" />
              <span class="legend-label">系统</span>
              <span class="legend-value">{{ systemMonitorApi.formatBytes(memoryBreakdown.system, 1) }}</span>
            </div>
            <div class="legend-item">
              <span class="legend-dot" style="background: var(--el-color-primary);" />
              <span class="legend-label">应用</span>
              <span class="legend-value">{{ systemMonitorApi.formatBytes(memoryBreakdown.app, 1) }}</span>
            </div>
            <div class="legend-item">
              <span class="legend-dot" style="background: var(--el-color-success);" />
              <span class="legend-label">缓存</span>
              <span class="legend-value">{{ systemMonitorApi.formatBytes(memoryBreakdown.cache, 1) }}</span>
            </div>
          </div>
        </div>
      </div>

      <!-- ===== BOTTOM SECTION: Process Table ===== -->
      <div class="section-card">
        <div class="section-card-header">
          <svg
            width="14"
            height="14"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
            stroke-linejoin="round"
          >
            <line x1="8" y1="6" x2="21" y2="6" /><line x1="8" y1="12" x2="21" y2="12" /><line x1="8" y1="18" x2="21" y2="18" /><line x1="3" y1="6" x2="3.01" y2="6" /><line x1="3" y1="12" x2="3.01" y2="12" /><line x1="3" y1="18" x2="3.01" y2="18" />
          </svg>
          <span class="section-card-title">进程列表</span>
          <span class="section-card-badge">{{ filteredProcesses.length }} 个进程</span>
          <div class="process-search">
            <input
              v-model="processKeyword"
              class="search-input"
              type="text"
              placeholder="筛选进程..."
            />
          </div>
        </div>
        <div class="table-wrap">
          <table class="process-table">
            <thead>
              <tr>
                <th style="width: 32%;">
                  <el-button text size="small" class="th-btn" @click="toggleSort('name')">
                    进程名 <span class="sort-icon">{{ sortIcon('name') }}</span>
                  </el-button>
                </th>
                <th style="width: 14%;">
                  <el-button text size="small" class="th-btn" @click="toggleSort('pid')">
                    PID <span class="sort-icon">{{ sortIcon('pid') }}</span>
                  </el-button>
                </th>
                <th style="width: 14%;">
                  <el-button text size="small" class="th-btn" @click="toggleSort('cpuUsage')">
                    CPU% <span class="sort-icon">{{ sortIcon('cpuUsage') }}</span>
                  </el-button>
                </th>
                <th style="width: 18%;">
                  <el-button text size="small" class="th-btn" @click="toggleSort('memoryUsage')">
                    内存 <span class="sort-icon">{{ sortIcon('memoryUsage') }}</span>
                  </el-button>
                </th>
                <th style="width: 14%;">状态</th>
                <th style="width: 8%;" />
              </tr>
            </thead>
            <tbody>
              <tr v-for="proc in filteredProcesses" :key="proc.pid" :class="{ 'proc-focus': highlightPid === proc.pid }">
                <td class="cell-name">{{ proc.name }}</td>
                <td>{{ proc.pid }}</td>
                <td :class="{ 'cell-high': proc.cpuUsage > 5 }">{{ proc.cpuUsage.toFixed(1) }}</td>
                <td>{{ systemMonitorApi.formatBytes(proc.memoryBytes, 1) }}</td>
                <td>
                  <span class="status-badge">
                    <span class="status-dot-green" />
                    运行中
                  </span>
                </td>
                <td>
                  <el-button
                    size="small"
                    type="danger"
                    class="kill-btn"
                    title="结束进程"
                    @click="handleKillProcess(proc.pid)"
                  >
                    ✕
                  </el-button>
                </td>
              </tr>
              <tr v-if="filteredProcesses.length === 0">
                <td colspan="6" class="empty-cell">暂无进程数据</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="bottom-spacer" />
    </div>
  </div>
</template>

<style scoped>
.system-monitor-view {
  position: relative;
  min-height: 100%;
  padding: 24px;
}

.ambient-glow {
  position: fixed;
  top: 60px;
  left: 40px;
  width: 600px;
  height: 500px;
  background: radial-gradient(ellipse at 30% 20%, color-mix(in srgb, var(--el-color-primary) 4%, transparent) 0%, transparent 70%);
  pointer-events: none;
  z-index: 0;
}

.page-content {
  position: relative;
  z-index: 1;
  max-width: 1200px;
  margin: 0 auto;
}

/* ===== PAGE HEADER ===== */
.page-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-bottom: 24px;
  flex-wrap: wrap;
  gap: 12px;
}

.header-left {
  display: flex;
  align-items: center;
  gap: 12px;
}

.header-icon {
  color: var(--el-color-primary);
  flex-shrink: 0;
}

.page-title {
  font-size: 1.75rem;
  font-weight: 700;
  color: var(--el-text-color-primary);
  margin: 0;
}

.live-badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 2px 8px;
  font-size: 0.75rem;
  font-weight: 500;
  color: var(--el-color-success);
  background: var(--el-color-success-light-9);
  border: 1px solid var(--el-color-success-light-8);
  border-radius: 999px;
}

.live-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--el-color-success);
  animation: pulse-green 2s ease-in-out infinite;
}

@keyframes pulse-green {
  0%, 100% { box-shadow: 0 0 0 0 color-mix(in srgb, var(--el-color-success) 50%, transparent); }
  50% { box-shadow: 0 0 0 4px transparent; }
}

.refresh-hint {
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
  font-family: var(--font-mono);
}

.header-right {
  display: flex;
  align-items: center;
  gap: 16px;
}

.connection-status {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 4px 10px;
  background: var(--el-fill-color-light);
  border-radius: 999px;
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
}

.connection-status.connected {
  background: var(--el-color-success-light-9);
  color: var(--el-color-success);
}

.status-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: currentColor;
}

.update-time {
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
  font-family: var(--font-mono);
}

/* ===== ERROR BANNER ===== */
.error-banner {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 14px;
  background: var(--el-color-error-light-9);
  border: 1px solid var(--el-color-error-light-8);
  border-radius: var(--el-border-radius-base);
  color: var(--el-color-danger);
  margin-bottom: 16px;
  font-size: 0.875rem;
}

.error-msg { flex: 1; }

.error-close {
  background: none;
  border: none;
  color: var(--el-color-danger);
  cursor: pointer;
  opacity: 0.7;
  font-size: 14px;
  padding: 2px 6px;
}

.error-close:hover { opacity: 1; }

/* ===== STATS GRID ===== */
.stats-grid {
  display: grid;
  grid-template-columns: repeat(4, 1fr);
  gap: 16px;
  margin-bottom: 24px;
}

.stat-card {
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color);
  border-radius: 12px;
  padding: 20px;
  transition: border-color 150ms ease, box-shadow 150ms ease;
}

.stat-card:hover {
  border-color: var(--el-color-primary);
  box-shadow: 0 0 16px color-mix(in srgb, var(--el-color-primary) 6%, transparent);
}

.stat-header {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 12px;
  color: var(--el-text-color-secondary);
}

.stat-label {
  font-size: 0.75rem;
  font-weight: 500;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  color: var(--el-text-color-regular);
}

.stat-body {
  display: flex;
  align-items: center;
  gap: 16px;
}

.stat-body-col {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.stat-detail {
  display: flex;
  flex-direction: column;
}

.stat-value {
  font-family: var(--font-mono);
  font-size: 1.25rem;
  font-weight: 700;
  color: var(--el-text-color-primary);
  line-height: 1;
}

.stat-sub {
  font-family: var(--font-mono);
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
  margin-top: 2px;
}

.stat-value-row {
  display: flex;
  align-items: baseline;
  gap: 6px;
}

.stat-big {
  font-family: var(--font-mono);
  font-size: 1.25rem;
  font-weight: 700;
  color: var(--el-text-color-primary);
}

.stat-divider {
  font-family: var(--font-mono);
  font-size: 0.875rem;
  color: var(--el-text-color-secondary);
}

.stat-dim {
  font-family: var(--font-mono);
  font-size: 0.875rem;
  color: var(--el-text-color-regular);
}

/* ===== CPU GAUGE ===== */
.cpu-gauge {
  width: 72px;
  height: 72px;
  border-radius: 50%;
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}

.cpu-gauge::after {
  content: '';
  width: 54px;
  height: 54px;
  border-radius: 50%;
  background: var(--el-bg-color);
  position: absolute;
}

.cpu-gauge-value {
  position: relative;
  z-index: 1;
  font-family: var(--font-mono);
  font-weight: 700;
  font-size: 1rem;
  color: var(--el-color-primary);
}

/* ===== HORIZONTAL BAR ===== */
.h-bar-track {
  width: 100%;
  height: 8px;
  border-radius: 999px;
  background: var(--el-fill-color-light);
  overflow: hidden;
}

.h-bar-fill {
  height: 100%;
  border-radius: 999px;
  transition: width 150ms ease;
}

.h-bar-labels {
  display: flex;
  justify-content: space-between;
  font-family: var(--font-mono);
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
}

/* ===== NETWORK ROWS ===== */
.net-row {
  display: flex;
  align-items: center;
  gap: 8px;
}

.net-up-icon { color: var(--el-color-primary); display: flex; }
.net-down-icon { color: var(--el-color-info); display: flex; }

.net-up-value {
  font-family: var(--font-mono);
  font-size: 1.125rem;
  font-weight: 700;
  color: var(--el-color-primary);
}

.net-down-value {
  font-family: var(--font-mono);
  font-size: 1.125rem;
  font-weight: 700;
  color: var(--el-color-info);
}

/* ===== MIDDLE GRID ===== */
.middle-grid {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 16px;
  margin-bottom: 24px;
}

.section-card {
  background: var(--el-bg-color);
  border: 1px solid var(--el-border-color);
  border-radius: 12px;
  padding: 20px;
}

.section-card-header {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 16px;
  color: var(--el-color-primary);
}

.section-card-title {
  font-size: 0.9375rem;
  font-weight: 600;
  color: var(--el-text-color-primary);
}

.section-card-badge {
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
  font-family: var(--font-mono);
  margin-left: auto;
}

/* ===== BAR CHART ===== */
.bar-chart {
  display: flex;
  align-items: flex-end;
  gap: 6px;
  height: 120px;
  padding-top: 8px;
}

.bar {
  flex: 1;
  min-width: 0;
  border-radius: 3px 3px 0 0;
  background: var(--el-color-primary);
  opacity: 0.6;
  transition: opacity 150ms ease, height 150ms ease;
  position: relative;
}

.bar:hover {
  opacity: 0.9;
}

.bar-current {
  opacity: 1;
  box-shadow: 0 0 10px color-mix(in srgb, var(--el-color-primary) 40%, transparent);
}

.bar-axis {
  display: flex;
  justify-content: space-between;
  margin-top: 8px;
  font-family: var(--font-mono);
  font-size: 0.75rem;
  color: var(--el-text-color-secondary);
}

/* ===== STACKED BAR ===== */
.stacked-bar-track {
  width: 100%;
  height: 20px;
  border-radius: var(--el-border-radius-small);
  background: var(--el-fill-color-light);
  overflow: hidden;
  display: flex;
  margin-bottom: 16px;
}

.stacked-bar-seg {
  height: 100%;
  transition: width 150ms ease;
  display: flex;
  align-items: center;
  justify-content: center;
  font-size: 0.75rem;
  font-family: var(--font-mono);
  font-weight: 500;
  color: var(--el-text-color-primary);
  border-radius: var(--el-border-radius-small) 0 0 var(--el-border-radius-small);
}

.seg-last {
  border-radius: 0 var(--el-border-radius-small) var(--el-border-radius-small) 0;
}

/* ===== LEGEND ===== */
.legend {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.legend-item {
  display: flex;
  align-items: center;
  gap: 8px;
}

.legend-dot {
  width: 10px;
  height: 10px;
  border-radius: 2px;
  flex-shrink: 0;
}

.legend-label {
  font-size: 0.875rem;
  color: var(--el-text-color-regular);
}

.legend-value {
  margin-left: auto;
  font-family: var(--font-mono);
  font-size: 0.875rem;
  font-weight: 500;
  color: var(--el-text-color-primary);
}

/* ===== PROCESS TABLE ===== */
.process-search {
  margin-left: auto;
}

.search-input {
  background: var(--el-fill-color-light);
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-small);
  padding: 4px 10px;
  font-size: 0.8125rem;
  color: var(--el-text-color-primary);
  width: 140px;
  outline: none;
  transition: border-color 150ms ease;
}

.search-input:focus {
  border-color: var(--el-color-primary);
}

.search-input::placeholder {
  color: var(--el-text-color-secondary);
}

.table-wrap {
  overflow-x: auto;
  border: 1px solid var(--el-border-color);
  border-radius: var(--el-border-radius-base);
}

.process-table {
  width: 100%;
  border-collapse: collapse;
  font-size: 0.875rem;
}

.process-table thead th {
  background: var(--el-fill-color-light);
  color: var(--el-text-color-regular);
  font-weight: 600;
  font-size: 0.75rem;
  text-transform: uppercase;
  letter-spacing: 0.05em;
  padding: 10px 14px;
  text-align: left;
  border-bottom: 1px solid var(--el-border-color);
}

.th-btn {
  background: none;
  border: none;
  color: inherit;
  font: inherit;
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  gap: 4px;
  padding: 0;
}

.th-btn:hover {
  color: var(--el-text-color-primary);
}

.sort-icon {
  font-size: 0.7rem;
  opacity: 0.6;
}

.process-table tbody td {
  padding: 10px 14px;
  border-bottom: 1px solid var(--el-border-color-light);
  font-family: var(--font-mono);
  font-size: 0.8125rem;
  color: var(--el-text-color-primary);
}

.process-table tbody td:first-child {
  font-family: var(--el-font-family);
}

.cell-name {
  max-width: 200px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.cell-high {
  color: var(--el-color-primary);
  font-weight: 600;
}

.process-table tbody tr:nth-child(even) {
  background: color-mix(in srgb, var(--el-color-white) 2%, transparent);
}

.process-table tbody tr.proc-focus {
  background: var(--gold-tint);
}

.process-table tbody tr:hover {  background: var(--el-color-primary-light-9);
}

/* ===== STATUS ===== */
.status-badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}

.status-dot-green {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--el-color-success);
  display: inline-block;
  flex-shrink: 0;
}

.kill-btn {
  background: none;
  border: none;
  color: var(--el-text-color-secondary);
  cursor: pointer;
  font-size: 13px;
  padding: 2px 6px;
  border-radius: var(--el-border-radius-small);
  transition: color 150ms ease, background 150ms ease;
  opacity: 0;
}

.process-table tbody tr:hover .kill-btn {
  opacity: 1;
}

.kill-btn:hover {
  color: var(--el-color-danger);
  background: var(--el-color-error-light-9);
}

.empty-cell {
  text-align: center;
  color: var(--el-text-color-secondary);
  padding: 32px 14px !important;
}

.bottom-spacer {
  height: 32px;
}

/* ===== RESPONSIVE ===== */
@media (max-width: 900px) {
  .stats-grid {
    grid-template-columns: repeat(2, 1fr);
  }
  .middle-grid {
    grid-template-columns: 1fr;
  }
}

@media (max-width: 600px) {
  .system-monitor-view {
    padding: 12px;
  }
  .stats-grid {
    grid-template-columns: 1fr;
  }
  .page-title {
    font-size: 1.375rem;
  }
}
</style>