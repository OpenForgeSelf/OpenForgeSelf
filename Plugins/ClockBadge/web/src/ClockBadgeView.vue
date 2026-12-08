<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ElAlert, ElButton, ElCard, ElSkeleton, ElTag } from 'element-plus'
import { apiGet } from './http'
import type { ClockNowDto } from './http'

/** 显示用时间字符串（后端返回 yyyy-MM-dd HH:mm:ss）。 */
const time = ref('')
/** Unix 毫秒时间戳（原始值，界面同时展示原始值便于核对）。 */
const timestamp = ref<number | null>(null)
/** 请求状态文案（加载中 / 失败原因）。 */
const status = ref('')
const loading = ref(false)

/** 版本徽标（plugin-development 铁律 13：根视图标题旁必须展示自身版本号）。 */
const version = ref('')
async function loadPluginVersion(): Promise<void> {
  try {
    // 宿主 GET /api/plugin 的响应是 {data:[...], code, message, success} 信封，http.request 会自动解包
    const list = await apiGet<Array<{ id?: string; version?: string }>>('/api/plugin')
    const hit = Array.isArray(list) ? list.find((p) => p?.id === 'clock-badge') : undefined
    if (hit?.version) version.value = hit.version
  } catch {
    // 版本拉取失败不阻断主流程
  }
}

const hasData = computed(() => timestamp.value !== null)

async function refresh(): Promise<void> {
  if (loading.value) return
  loading.value = true
  status.value = ''
  try {
    const dto = await apiGet<ClockNowDto>('/api/clock-badge/now')
    if (dto) {
      time.value = dto.time
      timestamp.value = dto.timestamp
      status.value = ''
    } else {
      status.value = '响应为空，请重试'
    }
  } catch (e) {
    // 失败保留错误原文 + 重试入口（不吞错）
    status.value = e instanceof Error ? e.message : '未知错误'
  } finally {
    loading.value = false
  }
}

onMounted(() => {
  void refresh()
  void loadPluginVersion()
})
</script>

<template>
  <div class="cb cb-root">
    <header class="cb-header">
      <div class="cb-eyebrow">ClockBadge · 演示插件</div>
      <div class="cb-header__row">
        <div class="cb-title">时钟徽标</div>
        <ElTag
          v-if="version"
          size="small"
          type="info"
          effect="light"
          class="cb-version"
          :title="`插件版本（来自宿主 /api/plugin）`"
        >
          v{{ version }}
        </ElTag>
        <span class="cb-header__spacer"></span>
        <ElButton class="cb-refresh" size="small" plain :loading="loading" @click="refresh">
          刷新
        </ElButton>
      </div>
      <div class="cb-subtitle">演示 GET /api/clock-badge/now → { time, timestamp }。</div>
    </header>

    <ElCard class="cb-clock" shadow="never">
      <ElSkeleton v-if="loading && !hasData" animated :rows="2" class="cb-skel" />
      <template v-else-if="hasData">
        <div class="cb-clock__time">{{ time }}</div>
        <div class="cb-clock__meta">timestamp = {{ timestamp }}</div>
      </template>
      <ElAlert v-if="status" type="error" :title="status" show-icon :closable="false" class="cb-error" />
    </ElCard>
  </div>
</template>

<style>
/* 冻结模式：仅引用 --el-*（宿主级），版本由 ElTag 呈现（铁律 13）。 */
.cb-root {
  font-family: var(--el-font-family, system-ui, sans-serif);
  color: var(--el-text-color-primary);
  padding: 20px;
  max-width: 720px;
  margin: 0 auto;
  box-sizing: border-box;
  background: var(--el-bg-color);
  min-height: 100%;
  display: flex;
  flex-direction: column;
}
.cb-header {
  margin-bottom: 16px;
  flex-shrink: 0;
}
.cb-eyebrow {
  font-size: 10px;
  letter-spacing: 0.18em;
  text-transform: uppercase;
  color: var(--el-text-color-secondary);
  margin-bottom: 4px;
}
.cb-header__row {
  display: flex;
  align-items: center;
  gap: 10px;
  flex-wrap: wrap;
}
.cb-header__spacer {
  flex: 1;
  min-width: 8px;
}
.cb-title {
  font-size: 24px;
  font-weight: 700;
  line-height: 1.2;
  color: var(--el-text-color-primary);
}
.cb-version {
  flex-shrink: 0;
}
.cb-refresh {
  flex-shrink: 0;
}
.cb-subtitle {
  margin-top: 6px;
  font-size: 13px;
  color: var(--el-text-color-secondary);
  line-height: 1.5;
}
.cb-clock {
  border: 1px solid var(--el-border-color-light);
  border-radius: var(--el-border-radius-base, 4px);
  padding: 24px;
  text-align: center;
  flex-shrink: 0;
}
.cb-skel {
  max-width: 320px;
  margin: 0 auto;
}
.cb-clock__time {
  font-size: 32px;
  font-weight: 700;
  font-variant-numeric: tabular-nums;
  color: var(--el-text-color-primary);
}
.cb-clock__meta {
  margin-top: 8px;
  font-size: 12px;
  color: var(--el-text-color-secondary);
  font-variant-numeric: tabular-nums;
}
.cb-error {
  margin-top: 12px;
  font-size: 13px;
  color: var(--el-color-danger);
}
</style>