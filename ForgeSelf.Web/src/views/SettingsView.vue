<script setup lang="ts">
import { ref, markRaw, onMounted } from 'vue';
import type { Component } from 'vue';
import { useRoute } from 'vue-router';
import {
  Setting,
  Monitor,
  Grid,
  Connection,
  Link,
  Brush,
  Coin,
  InfoFilled,
  Key,
  Refresh,
  Rank,
  Lock,
  CreditCard
} from '@element-plus/icons-vue';
import PageHead from '@/components/PageHead.vue';
import GeneralPanel from '@/components/settings/GeneralPanel.vue';
import AiAgentPanel from '@/components/settings/AiAgentPanel.vue';
import PluginsPanel from '@/components/settings/PluginsPanel.vue';
import AiProvidersPanel from '@/components/settings/AiProvidersPanel.vue';
import ApiServerPanel from '@/components/settings/ApiServerPanel.vue';
import NetworkPanel from '@/components/settings/NetworkPanel.vue';
import ApiKeysPanel from '@/components/settings/ApiKeysPanel.vue';
import PermissionPolicyPanel from '@/components/settings/PermissionPolicyPanel.vue';
import AppearancePanel from '@/components/settings/AppearancePanel.vue';
import DataStoragePanel from '@/components/settings/DataStoragePanel.vue';
import UpdatePanel from '@/components/settings/UpdatePanel.vue';
import AboutPanel from '@/components/settings/AboutPanel.vue';
import GithubAccountPanel from '@/components/settings/GithubAccountPanel.vue';
import VaultPanel from '@/components/settings/VaultPanel.vue';

type SettingsCategory =
  | 'general'
  | 'ai-agent'
  | 'plugins'
  | 'ai-providers'
  | 'api-server'
  | 'network'
  | 'api-keys'
  | 'vault'
  | 'permission-policy'
  | 'appearance'
  | 'data'
  | 'github-account'
  | 'update'
  | 'about';

const activeCategory = ref<SettingsCategory>('general');

// 深链支持：/settings?cat=permission-policy 直达指定分类（B4 权限策略入口；非法值回落 general）
// 防御：测试环境无 router 时 useRoute() 返回 undefined，静默跳过深链（生产环境恒有 router）
const route = useRoute();
onMounted(() => {
  const cat = route?.query?.cat;
  if (typeof cat === 'string' && cat in pageHeadMap) {
    activeCategory.value = cat as SettingsCategory;
  }
});

const pageHeadMap: Record<SettingsCategory, { eyebrow: string; title: string }> = {
  general: { eyebrow: 'Settings · 通用设置', title: '配置应用的基本行为与偏好' },
  'ai-agent': { eyebrow: 'Settings · 智能体', title: '智能体工作台行为与偏好' },
  plugins: { eyebrow: 'Settings · 插件管理', title: '浏览与管理已安装插件' },
  'ai-providers': { eyebrow: 'Settings · AI 提供方', title: '配置大模型服务提供商' },
  'api-server': { eyebrow: 'Settings · API 服务器', title: '宿主 API 监听与端口' },
  network: { eyebrow: 'Settings · 网络设置', title: '模型请求的代理设置' },
  'api-keys': { eyebrow: 'Settings · API 密钥', title: '管理访问令牌与权限' },
  vault: { eyebrow: 'Settings · 机密保险库', title: '录入、轮换、授权与审计加密凭据' },
  'permission-policy': { eyebrow: 'Settings · 权限策略', title: 'Agent 工具执行策略与审计' },
  appearance: { eyebrow: 'Settings · 外观', title: '主题、配色与视觉偏好' },
  data: { eyebrow: 'Settings · 数据与存储', title: '数据目录与缓存管理' },
  'github-account': { eyebrow: 'Settings · GitHub 账号', title: '绑定 GitHub 账号，凭据加密留存' },
  update: { eyebrow: 'Settings · 版本更新', title: '检查更新与发布通道' },
  about: { eyebrow: 'Settings · 关于', title: '关于铸己匣' }
};

interface NavItem {
  key: SettingsCategory;
  label: string;
  icon: Component;
}

const navItems: NavItem[] = [
  { key: 'general', label: '通用', icon: markRaw(Setting) },
  { key: 'ai-agent', label: '智能体', icon: markRaw(Monitor) },
  { key: 'plugins', label: '插件管理', icon: markRaw(Grid) },
  { key: 'ai-providers', label: 'AI 提供方', icon: markRaw(Connection) },
  { key: 'api-server', label: 'API 服务器', icon: markRaw(Link) },
  { key: 'network', label: '网络设置', icon: markRaw(Rank) },
  { key: 'api-keys', label: 'API 密钥', icon: markRaw(Key) },
  { key: 'vault', label: '机密保险库', icon: markRaw(CreditCard) },
  { key: 'permission-policy', label: '权限策略', icon: markRaw(Lock) },
  { key: 'appearance', label: '外观', icon: markRaw(Brush) },
  { key: 'data', label: '数据与存储', icon: markRaw(Coin) },
  { key: 'github-account', label: 'GitHub 账号', icon: markRaw(Link) },
  { key: 'update', label: '版本更新', icon: markRaw(Refresh) },
  { key: 'about', label: '关于', icon: markRaw(InfoFilled) }
];
</script>

<template>
  <div class="settings-view">
    <!-- ===== 页头（设计稿 PageHead 统一规格；与下方 settings-layout 同宽居中对齐） ===== -->
    <div class="settings-head-wrap">
      <PageHead :eyebrow="pageHeadMap[activeCategory].eyebrow" :title="pageHeadMap[activeCategory].title" />
    </div>

    <!-- 左右分栏：左分类玻璃栏 + 右内容玻璃卡（用全局 .glass 裸容器，避免 ForgeCard 恒带 role=button 与真实按钮 getByRole 冲突） -->
    <div class="settings-layout">
      <!-- 左侧导航（玻璃卡） -->
      <div class="glass settings-nav-card">
        <nav class="settings-cat-nav" aria-label="设置分类">
          <button
            v-for="item in navItems"
            :key="item.key"
            class="settings-cat-btn w-full flex items-center gap-3 px-3 py-2.5 text-left rounded-r-md border-l-[3px] transition-colors cursor-pointer bg-transparent border-none font-inherit"
            :class="
              activeCategory === item.key
                ? '!border-l-[var(--el-color-primary)] bg-primary/10 text-primary font-medium'
                : '!border-l-transparent text-text-regular hover:bg-fill hover:text-text'
            "
            @click="activeCategory = item.key"
          >
            <el-icon :size="18"><component :is="item.icon" /></el-icon>
            <span class="text-sm truncate">{{ item.label }}</span>
          </button>
        </nav>
      </div>

      <!-- 右侧面板（玻璃卡） -->
      <div class="glass settings-content-card">
        <GeneralPanel v-show="activeCategory === 'general'" />
        <AiAgentPanel v-show="activeCategory === 'ai-agent'" />
        <PluginsPanel v-show="activeCategory === 'plugins'" />
        <AiProvidersPanel v-show="activeCategory === 'ai-providers'" />
        <ApiServerPanel v-show="activeCategory === 'api-server'" />
        <NetworkPanel v-show="activeCategory === 'network'" />
        <ApiKeysPanel v-show="activeCategory === 'api-keys'" />
        <VaultPanel v-show="activeCategory === 'vault'" />
        <PermissionPolicyPanel v-show="activeCategory === 'permission-policy'" />
        <AppearancePanel v-show="activeCategory === 'appearance'" />
        <DataStoragePanel v-show="activeCategory === 'data'" />
        <GithubAccountPanel v-show="activeCategory === 'github-account'" />
        <UpdatePanel v-show="activeCategory === 'update'" />
        <AboutPanel v-show="activeCategory === 'about'" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.settings-view {
  height: 100%;
  min-height: 0;
  overflow-y: auto;
  padding: 24px;
}

.settings-layout {
  display: grid;
  grid-template-columns: 200px 1fr;
  gap: 24px;
  max-width: 1100px;
  margin: 0 auto;
  align-items: start;
}

/* 页头与内容同宽居中，保证标题左边界和卡片左边界对齐 */
.settings-head-wrap {
  max-width: 1100px;
  margin: 0 auto 24px;
}

/* 左分类栏：贴合内容高度，滚动时吸顶 */
.settings-nav-card {
  position: sticky;
  top: 0;
  padding: 8px;
}

.settings-content-card {
  padding: 20px;
}

/* 内容区内的 el-card 透明，透出外层 .glass 的半透明，避免白方块突兀 */
.settings-content-card :deep(.el-card) {
  background: transparent;
  border: none;
  box-shadow: none;
}
.settings-content-card :deep(.el-card__body) {
  padding: 0;
}

.settings-cat-nav {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.settings-cat-btn {
  font-family: inherit;
  font-size: 13px;
  transition:
    background-color var(--dur-fast) var(--ease-out),
    color var(--dur-fast) var(--ease-out),
    transform var(--dur-fast) var(--ease-out);
}

.settings-cat-btn:hover {
  transform: translateY(-1px);
}

/* 窄屏收为单列 */
@media (max-width: 720px) {
  .settings-layout {
    grid-template-columns: 1fr;
  }

  .settings-nav-card {
    position: static;
  }
}
</style>
