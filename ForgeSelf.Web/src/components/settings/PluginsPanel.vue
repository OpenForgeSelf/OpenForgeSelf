<script setup lang="ts">
import { getCurrentInstance, onMounted, ref } from 'vue'
import { getActivePinia } from 'pinia'
import { ElMessage } from 'element-plus'
import { pluginApi } from '@/services/pluginApi'
import { useOpenPage } from '@/composables/useOpenPage'
import type { PluginInfo } from '@/types/plugin'
import PluginSourcePanel from '@/components/plugins/PluginSourcePanel.vue'

const appRouter = getCurrentInstance()?.appContext.config.globalProperties.$router as
  | { push: (to: string) => Promise<unknown> }
  | undefined

const plugins = ref<PluginInfo[]>([])
const listError = ref('')
const listLoading = ref(false)
const togglingId = ref('')
const sourcePlugin = ref<PluginInfo | null>(null)

// ── 插件更新源（本地包目录，2026-09-28 输入27；与宿主「版本更新-更新源配置」分离） ──
const localDir = ref('')
const saving = ref(false)

async function loadUpdateSource(): Promise<void> {
  try {
    const settings = await pluginApi.fetchPluginUpdateSettings()
    localDir.value = settings.localDir ?? ''
  } catch (e) {
    ElMessage.error({ message: `加载插件更新源配置失败: ${e instanceof Error ? e.message : e}`, offset: 60 })
  }
}

async function onSaveUpdateSource(): Promise<void> {
  if (saving.value) return
  saving.value = true
  try {
    const saved = await pluginApi.updatePluginUpdateSettings({ localDir: localDir.value.trim() })
    localDir.value = saved.localDir ?? ''
    ElMessage.success({ message: saved.localDir ? '插件更新源已保存' : '插件更新源已停用（留空即停用）', offset: 60 })
  } catch (e) {
    ElMessage.error({ message: `保存插件更新源配置失败: ${e instanceof Error ? e.message : e}`, offset: 60 })
  } finally {
    saving.value = false
  }
}

async function loadPlugins(): Promise<void> {
  listLoading.value = true
  listError.value = ''
  try {
    plugins.value = await pluginApi.fetchPlugins()
  } catch (e) {
    plugins.value = []
    listError.value = e instanceof Error ? e.message : '加载插件列表失败'
    ElMessage.error({ message: listError.value, offset: 60 })
  } finally {
    listLoading.value = false
  }
}

async function togglePlugin(plugin: PluginInfo): Promise<void> {
  if (togglingId.value) return
  const enable = !plugin.isEnabled
  togglingId.value = plugin.id
  try {
    if (enable) await pluginApi.enablePlugin(plugin.id)
    else await pluginApi.disablePlugin(plugin.id)
    plugin.isEnabled = enable
    ElMessage.success({ message: enable ? `已启用「${plugin.name}」` : `已禁用「${plugin.name}」`, offset: 60 })
  } catch (e) {
    ElMessage.error({ message: e instanceof Error ? e.message : '切换插件状态失败', offset: 60 })
  } finally {
    togglingId.value = ''
  }
}

function openSource(plugin: PluginInfo): void {
  sourcePlugin.value = plugin
}

function go(path: string, label: string): void {
  try {
    if (getActivePinia()) {
      useOpenPage().openPage(path, label)
      return
    }
  } catch {
    /* 事件里拿不到注入时，改走应用上的 router */
  }
  if (appRouter) {
    void appRouter.push(path)
    return
  }
  ElMessage.info({ message: `请从侧栏打开「${label}」`, offset: 60 })
}

onMounted(() => {
  void loadUpdateSource()
  void loadPlugins()
})
</script>

<template>
  <div class="space-y-6">
    <!-- 插件更新源（本地包目录） -->
    <el-card shadow="never">
      <div class="flex items-center justify-between mb-3">
        <div>
          <div class="text-base font-medium text-text">插件更新源</div>
          <div class="text-xs text-text-secondary mt-1">
            配置插件本地包目录后，插件市场「检查更新」会扫描目录内 .zip 包并发现更高版本（与宿主更新互不影响）
          </div>
        </div>
      </div>
      <div class="flex items-start gap-3">
        <el-input
          v-model="localDir"
          placeholder="插件包目录，如 D:\plugin-packages；留空 = 停用插件更新源"
          :disabled="saving"
          style="flex: 1"
        />
        <el-button type="primary" :loading="saving" @click="onSaveUpdateSource">保存</el-button>
      </div>
    </el-card>

    <!-- 已安装插件 -->
    <el-card v-loading="listLoading" shadow="never">
      <div class="mb-3">
        <div class="text-base font-medium text-text">已安装插件</div>
        <div class="text-xs text-text-secondary mt-1">
          开关会立刻启用或禁用插件。源码用来保存 Git 地址并拉取代码，不会替换当前正在运行的版本包。
        </div>
      </div>
      <p v-if="listError" class="text-sm text-[var(--el-color-danger)]">
        {{ listError }}
        <el-button text type="primary" @click="loadPlugins">重试</el-button>
      </p>
      <p v-else-if="!listLoading && plugins.length === 0" class="text-sm text-text-secondary">
        还没有安装插件。可以去插件市场安装，或从导入导出页上传安装包。
      </p>
      <div
        v-for="plugin in plugins"
        :key="plugin.id"
        class="flex items-center justify-between gap-3 py-3 border-b border-border-light last:border-b-0"
      >
        <div class="min-w-0">
          <span class="text-sm font-medium text-text">{{ plugin.name }}</span>
          <p class="text-xs text-text-secondary mt-0.5 mb-0">v{{ plugin.version }}</p>
          <p v-if="plugin.error" class="text-xs text-[var(--el-color-danger)] mt-1 mb-0">{{ plugin.error }}</p>
        </div>
        <div class="flex items-center gap-2 shrink-0">
          <el-button text type="primary" @click="openSource(plugin)">源码</el-button>
          <el-switch
            :model-value="plugin.isEnabled"
            :loading="togglingId === plugin.id"
            :disabled="togglingId === plugin.id"
            @update:model-value="togglePlugin(plugin)"
          />
        </div>
      </div>
    </el-card>

    <div class="flex items-center gap-3">
      <el-button @click="go('/plugins', '插件市场')">打开插件市场</el-button>
      <el-button @click="go('/plugins/import-export', '导入导出')">导入导出</el-button>
    </div>

    <el-dialog
      :model-value="!!sourcePlugin"
      :title="sourcePlugin ? `源码仓库 · ${sourcePlugin.name}` : '源码仓库'"
      width="520px"
      append-to-body
      destroy-on-close
      @update:model-value="(open: boolean) => { if (!open) sourcePlugin = null }"
    >
      <PluginSourcePanel v-if="sourcePlugin" :plugin-id="sourcePlugin.id" />
    </el-dialog>
  </div>
</template>
