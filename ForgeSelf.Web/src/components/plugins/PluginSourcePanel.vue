<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { pluginApi } from '@/services/pluginApi'
import { githubAccountApi } from '@/services/githubAccountApi'
import GithubBindDialog from '@/components/github/GithubBindDialog.vue'
import { useOpenPage } from '@/composables/useOpenPage'
import type { GitHubBindingStatus } from '@/types/githubAccount'

const props = defineProps<{ pluginId: string }>()

const { openPage } = useOpenPage()
const loading = ref(false)
const saving = ref(false)
const pulling = ref(false)
const loadError = ref('')
const url = ref('')
const savedUrl = ref('')
const suggestedUrl = ref('')
const cloned = ref(false)
const github = ref<GitHubBindingStatus | null>(null)
const githubError = ref('')
const bindVisible = ref(false)
const pullAfterBind = ref(false)

const dirty = computed(() => url.value.trim() !== savedUrl.value)

const isGithub = computed(() => {
  try {
    return new URL(url.value.trim()).hostname.toLowerCase() === 'github.com'
  } catch {
    return false
  }
})

const githubHint = computed(() => {
  if (!url.value.trim()) return '先填写 https 仓库地址并保存。拉取只更新这个插件的源码目录，不会替换当前已安装的版本。'
  if (!isGithub.value) return '非 GitHub 地址不使用账号凭据。保存后即可拉取；公开仓库不需要登录。'
  if (githubError.value) return `GitHub 绑定状态暂时读不到（${githubError.value}）。公开仓库仍可尝试拉取。`
  if (!github.value) return '正在确认 GitHub 绑定状态…'
  if (!github.value.bound) return '这是 GitHub 地址，尚未绑定账号。公开仓库可以直接拉取；私有仓库会因为没有凭据失败。'
  if (!github.value.autoAttachToken) return `已绑定 ${github.value.accountLogin}，但「自动附凭据」是关的，拉取不会带上令牌。私有仓库请先到设置里打开。`
  return `已绑定 ${github.value.accountLogin}。拉取私有仓库会使用该账号的凭据；公开仓库同样可用。`
})

const repoState = computed(() => {
  if (!savedUrl.value) return '还没有保存仓库地址。'
  if (dirty.value) return '地址改过了，还没保存。先保存，再拉取。'
  if (cloned.value) return '源码目录已是 git 仓库。拉取只会快进，不会覆盖你的本地提交，也不会更换正在运行的版本。'
  return '尚未克隆。拉取会把仓库克隆到该插件的源码目录。'
})

async function load(): Promise<void> {
  if (!props.pluginId) return
  loading.value = true
  loadError.value = ''
  try {
    const data = await pluginApi.fetchPluginSource(props.pluginId)
    savedUrl.value = data.url ?? ''
    suggestedUrl.value = data.suggestedUrl ?? ''
    url.value = data.url || data.suggestedUrl || ''
    cloned.value = !!data.cloned
  } catch (e) {
    loadError.value = e instanceof Error ? e.message : '读取仓库地址失败'
  } finally {
    loading.value = false
  }
  try {
    const res = await githubAccountApi.status()
    if (res.success && res.data) {
      github.value = res.data
      githubError.value = ''
    } else {
      githubError.value = res.error || '获取 GitHub 绑定状态失败'
    }
  } catch (e) {
    githubError.value = e instanceof Error ? e.message : '获取 GitHub 绑定状态失败'
  }
}

function useSuggested(): void {
  if (!suggestedUrl.value) return
  url.value = suggestedUrl.value
}

async function save(): Promise<void> {
  if (!dirty.value || saving.value) return
  saving.value = true
  try {
    const data = await pluginApi.savePluginSource(props.pluginId, url.value.trim())
    savedUrl.value = data.url ?? ''
    url.value = data.url ?? ''
    cloned.value = !!data.cloned
    ElMessage.success({ message: data.message || (savedUrl.value ? '已保存仓库地址' : '已清除仓库地址'), offset: 60 })
  } catch (e) {
    ElMessage.error({ message: e instanceof Error ? e.message : '保存仓库地址失败', offset: 60 })
  } finally {
    saving.value = false
  }
}

async function pull(): Promise<void> {
  if (pulling.value) return
  if (!savedUrl.value) {
    ElMessage.warning({ message: '请先保存仓库地址，再拉取代码', offset: 60 })
    return
  }
  if (dirty.value) {
    ElMessage.warning({ message: '地址已修改但还没保存。先点保存，再拉取。', offset: 60 })
    return
  }
  pulling.value = true
  try {
    const data = await pluginApi.pullPluginSource(props.pluginId)
    cloned.value = !!data.cloned
    ElMessage.success({ message: data.message || '插件代码已拉取', offset: 60 })
  } catch (e) {
    ElMessage.error({ message: e instanceof Error ? e.message : '拉取代码失败', offset: 60 })
  } finally {
    pulling.value = false
  }
}

function bindThenPull(): void {
  if (!savedUrl.value || dirty.value) {
    ElMessage.warning({ message: '请先保存仓库地址，再绑定并拉取', offset: 60 })
    bindVisible.value = true
    pullAfterBind.value = false
    return
  }
  pullAfterBind.value = true
  bindVisible.value = true
}

function onBound(login: string): void {
  github.value = {
    bound: true,
    accountLogin: login,
    scopes: github.value?.scopes ?? '',
    boundAt: github.value?.boundAt ?? null,
    autoAttachToken: github.value?.autoAttachToken ?? true
  }
  ElMessage.success({ message: `已绑定 ${login}。私有仓库现在可以拉取。`, offset: 60 })
  if (pullAfterBind.value) {
    pullAfterBind.value = false
    void pull()
  }
}

function openGithubSettings(): void {
  openPage({ path: '/settings', query: { cat: 'github-account' } }, 'GitHub 账号')
}

onMounted(load)
watch(() => props.pluginId, () => { void load() })
</script>

<template>
  <div v-loading="loading" class="source-panel" data-test="plugin-source-panel">
    <p v-if="loadError" class="source-error" data-test="plugin-source-error">
      {{ loadError }}
      <el-button text type="primary" @click="load">重试</el-button>
    </p>

    <template v-else>
      <label class="source-label" for="plugin-source-url">仓库地址</label>
      <el-input
        id="plugin-source-url"
        v-model="url"
        placeholder="https://github.com/owner/repo"
        :disabled="saving || pulling"
        data-test="plugin-source-url"
      />
      <p v-if="suggestedUrl && suggestedUrl !== savedUrl" class="source-hint">
        清单里的仓库是 {{ suggestedUrl }}
        <el-button text type="primary" data-test="plugin-source-use-suggested" @click="useSuggested">填入</el-button>
      </p>
      <p class="source-hint" data-test="plugin-source-state">{{ repoState }}</p>
      <p class="source-hint" data-test="plugin-source-github">{{ githubHint }}</p>

      <div class="source-actions">
        <el-button
          type="primary"
          :disabled="!dirty || saving || pulling"
          :loading="saving"
          data-test="plugin-source-save"
          @click="save"
        >
          {{ url.trim() ? '保存地址' : '清除地址' }}
        </el-button>
        <el-button
          :disabled="!savedUrl || dirty || saving || pulling"
          :loading="pulling"
          :title="!savedUrl ? '请先保存仓库地址' : dirty ? '请先保存修改' : '把远程代码拉取到该插件的源码目录'"
          data-test="plugin-source-pull"
          @click="pull"
        >
          拉取代码
        </el-button>
        <el-button
          v-if="isGithub && github && !github.bound"
          data-test="plugin-source-bind"
          @click="bindThenPull"
        >
          绑定 GitHub 后拉取
        </el-button>
        <el-button
          v-if="isGithub && (!github || !github.bound || !github.autoAttachToken)"
          text
          type="primary"
          data-test="plugin-source-settings"
          @click="openGithubSettings"
        >
          打开 GitHub 账号设置
        </el-button>
      </div>
    </template>

    <GithubBindDialog v-model="bindVisible" @bound="onBound" />
  </div>
</template>

<style scoped>
.source-panel {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-height: 120px;
}

.source-label {
  font-size: 13px;
  font-weight: 600;
  color: var(--el-text-color-primary);
}

.source-hint {
  margin: 0;
  font-size: 12px;
  line-height: 1.5;
  color: var(--el-text-color-secondary);
}

.source-error {
  margin: 0;
  font-size: 13px;
  color: var(--el-color-danger);
}

.source-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  align-items: center;
}
</style>
