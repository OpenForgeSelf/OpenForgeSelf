// 功能单一真源（Single Source of Truth）
// 所有「功能列表」展示（运行时「所有功能」页）与文档均派生自此文件。
// 新增功能时必须在此登记，并填写 signals（代码产物基础键），
// 否则 scripts/check-features.mjs 会在 CI 中报红。
//
// signals 说明（值为「代码产物的精确名称/目录名」，用于脚本自动校验）：
//   views:       前端页面对应 `src/views/<key>.vue`（注意文件名本身不统一，须写精确 stem）
//   controllers: 后端控制器对应 `Controllers/<key>Controller.cs`（或 UnifiedAI/ 子目录）
//   plugins:     后端插件对应 `Plugins/<key>/` 目录
// 注意：每个功能对象的 signals 必须放在最后一项，便于校验脚本正则解析。
//
// path:        功能主页面路由（「打开」按钮目标）。无独立页面（如仅后端插件）填 null。
// configPath:  功能配置页路由（「配置」按钮目标）。省略则回落到 path。

import type { PluginMenuContribution } from '@/types/plugin'

export type CategoryKey = 'tools' | 'ai' | 'system' | 'orchestration' | 'dev'

export interface FeatureSignals {
  views?: string[]
  controllers?: string[]
  plugins?: string[]
}

export interface FeatureItem {
  id: string
  name: string
  icon: string
  category: CategoryKey
  categoryLabel: string
  color: string
  bgColor: string
  description: string
  stats: string
  extraInfo?: string
  enabled: boolean
  path?: string | null
  configPath?: string
  signals: FeatureSignals
}

export const categories = [
  { key: 'all', label: '全部' },
  { key: 'tools', label: '工具类' },
  { key: 'ai', label: 'AI类' },
  { key: 'system', label: '系统类' },
  { key: 'orchestration', label: '编排类' },
  { key: 'dev', label: '开发类' },
] as const

export const features: FeatureItem[] = [
  {
    id: 'ai-agent',
    name: '智能体',
    icon: 'bot',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-primary)',
    bgColor: 'var(--gold-tint-strong)',
    description: '智能体（执行中枢 MAF）：任务/Run 驱动，自然语言操控工具，开放任务与计划任务循环',
    stats: '50+ 工具函数',
    extraInfo: '支持多模型',
    enabled: true,
    path: '/ai-agent',
    configPath: '/settings',
    // 视图已迁移到 AIAgent 插件自带界面（Plugins/AIAgent/web/dist），
    // 宿主不再内置 AgentView.vue；该路径由插件清单 route 动态注册。
    signals: { plugins: ['AIAgent'], views: ['AgentAssistantPage'] },
  },
  {
    id: 'quick-links',
    name: '快捷链接',
    icon: 'link',
    category: 'tools',
    categoryLabel: '工具',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '一键打开常用网址，支持分组管理',
    stats: '12 个链接',
    enabled: true,
    path: '/quick-links',
    // 视图已迁移到 QuickLinks 插件自带界面（Plugins/QuickLinks/web/dist），
    // 宿主不再内置 QuickLinksView.vue；该路径由插件清单 route 动态注册。
    signals: { plugins: ['QuickLinks'], views: ['QuickLinksView'] },
  },
  {
    id: 'text-tools',
    name: '文本工具',
    icon: 'type',
    category: 'tools',
    categoryLabel: '工具',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '格式化、编码转换、哈希计算、文本统计等文本处理工具集',
    stats: '5 个工具',
    enabled: true,
    path: '/text-tools',
    signals: { plugins: ['DevTools'], views: ['TextToolsView'] },
  },
  {
    id: 'file-tools',
    name: '文件工具',
    icon: 'folder-open',
    category: 'tools',
    categoryLabel: '工具',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '批量重命名、清理、压缩解压等文件管理工具',
    stats: '5 个工具',
    enabled: true,
    path: '/file-tools',
    // 视图已迁移到 FileTools 插件自带界面（Plugins/FileTools/web/dist），
    // 宿主不再内置 FileToolsView.vue；该路径由插件清单 frontend.route 动态注册。
    signals: { plugins: ['FileTools'], views: ['FileToolsView'] },
  },
  {
    id: 'system-monitor',
    name: '系统监控',
    icon: 'monitor',
    category: 'system',
    categoryLabel: '系统',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: 'CPU、内存、磁盘实时监控，进程管理',
    stats: '5 个监控项',
    enabled: true,
    path: '/system-monitor',
    signals: { plugins: ['SystemMonitor'], views: ['SystemMonitorView'] },
  },
  {
    id: 'workflow',
    name: '工作流引擎',
    icon: 'git-branch',
    category: 'orchestration',
    categoryLabel: '编排',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '多工具编排，任务链自动执行，支持条件分支',
    stats: '12 个工作流',
    enabled: true,
    path: '/workflows',
    signals: { plugins: ['WorkflowEngine'], views: ['WorkflowLibrary'] },
  },
  {
    id: 'scheduler',
    name: '定时任务',
    icon: 'clock',
    category: 'orchestration',
    categoryLabel: '编排',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: 'Cron表达式管理，定时执行脚本和工作流',
    stats: '5 个任务',
    enabled: true,
    path: '/scheduler',
    signals: { plugins: ['Scheduler'], views: ['SchedulerStatusView'] },
  },
  {
    id: 'script-runner',
    name: '脚本运行器',
    icon: 'terminal',
    category: 'dev',
    categoryLabel: '开发',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: 'PowerShell/Python/Node脚本运行，支持AI生成',
    stats: '支持 3 种语言',
    enabled: true,
    path: '/script-runner',
    signals: { plugins: ['ScriptRunner'], views: ['ScriptLibrary'] },
  },
  {
    id: 'dev-tools',
    name: '开发者工具箱',
    icon: 'wrench',
    category: 'dev',
    categoryLabel: '开发',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: 'JSON/YAML/Base64/哈希/正则/时间戳等25+开发工具',
    stats: '25+ 工具',
    enabled: true,
    path: '/dev-tools',
    signals: { plugins: ['DevTools'], views: ['DevToolsView'] },
  },
  {
    id: 'chat',
    name: '核心聊天',
    icon: 'message-circle',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '多轮对话聊天页面，对接 AI 提供方实时流式回复',
    stats: '实时流式',
    enabled: true,
    path: '/chat',
    configPath: '/settings',
    signals: { views: ['ChatView'], controllers: ['Chat'] },
  },
  {
    id: 'chat-records',
    name: '聊天记录',
    icon: 'message-square',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '查看与管理历史对话记录，支持回顾与检索',
    stats: '持久化存储',
    enabled: true,
    path: '/chat-records',
    signals: { views: ['ChatRecordsView'], controllers: ['ChatRecords'] },
  },
  {
    id: 'prompts',
    name: '提示词',
    icon: 'file-text',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-error)',
    bgColor: 'var(--el-color-error-light-9)',
    description: '管理可复用的提示词模板',
    stats: '提示词库',
    enabled: true,
    path: '/prompts',
    configPath: '/settings',
    signals: { views: ['PromptsView'] },
  },
  {
    id: 'skills',
    name: '技能',
    icon: 'sparkles',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: '管理与编排 Agent 技能',
    stats: '技能中心',
    enabled: true,
    path: '/skills',
    configPath: '/settings',
    signals: { views: ['SkillsView'], controllers: ['Skills'] },
  },
  {
    id: 'mcp-center',
    name: 'MCP 中心',
    icon: 'connection',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '对外暴露 MCP 端口（单一万能工具转发宿主全部工具）+ 外部 MCP 服务器管理',
    stats: 'MCP 出入口',
    enabled: true,
    path: '/mcp-center',
    configPath: '/settings',
    // 视图已迁移到插件（034 v2.0.0：mcp-gateway 更名 MCP 中心，合并宿主 mcp-tools 管理面），
    // 宿主不再内置 McpToolsView；该路径由插件清单 route 动态注册。
    signals: { plugins: ['McpCenter'], controllers: ['Mcp', 'McpCenterConfig'] },
  },
  {
    id: 'memory',
    name: '记忆',
    icon: 'brain',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-info)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '长期记忆系统，跨会话沉淀知识与上下文',
    stats: '记忆系统',
    enabled: true,
    path: '/memory',
    configPath: '/settings',
    signals: { plugins: ['MemorySystem'], views: ['MemoryView'] },
  },
  {
    id: 'agents',
    name: '多 Agent 管理',
    icon: 'users',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-error)',
    bgColor: 'var(--el-color-error-light-9)',
    description: '管理多个专业 Agent 与其协作',
    stats: 'Agent 管理',
    enabled: true,
    path: '/agents',
    signals: { views: ['AgentsManageView'] },
  },
  {
    id: 'code-snippets',
    name: '代码片段库',
    icon: 'code',
    category: 'dev',
    categoryLabel: '开发',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: '个人代码片段管理与复用',
    stats: '代码片段',
    enabled: true,
    path: '/code-snippets',
    signals: { views: ['CodeSnippetsView'] },
  },
  {
    id: 'todo',
    name: '待办事项',
    icon: 'check-square',
    category: 'tools',
    categoryLabel: '工具',
    color: 'var(--el-color-primary)',
    bgColor: 'var(--el-color-info-light-9)',
    description: '可下发给 agent 的任务台账：工作单元字段 + 项目路径关联 + 工件组装正文 + 执行记录',
    stats: '待办跟踪',
    // 视图已随 PILOT-054 迁到插件自带 web/（Plugins/TodoTracker/web），故不再声明 views 信号，
    // 否则 scripts/check-features.mjs 的幽灵页门禁会要求宿主 src/views 下存在对应的待办视图文件。
    enabled: true,
    path: '/todo',
    signals: { plugins: ['TodoTracker'] },
  },
  {
    id: 'profile',
    name: '个人档案',
    icon: 'user',
    category: 'system',
    categoryLabel: '系统',
    color: 'var(--el-color-warning)',
    bgColor: 'var(--el-color-warning-light-9)',
    description: '个人能力画像与成长曲线，沉淀使用数据',
    stats: '能力沉淀',
    enabled: true,
    path: '/profile',
    signals: { views: ['ProfileView', 'PersonalLibraryView'] },
  },
  {
    id: 'plugins',
    name: '插件管理',
    icon: 'package',
    category: 'system',
    categoryLabel: '系统',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: '浏览、安装、更新与管理插件生态',
    stats: '插件生态',
    enabled: true,
    path: '/plugins',
    signals: {
      views: ['PluginStore', 'PluginUpdates', 'PluginImportExport', 'PluginScaffolder', 'PluginDetail'],
      controllers: ['Plugin'],
    },
  },
  {
    id: 'settings',
    name: '设置',
    icon: 'settings',
    category: 'system',
    categoryLabel: '系统',
    color: 'var(--el-text-color-secondary)',
    bgColor: 'var(--el-fill-color)',
    description: 'AI 提供方、API 服务、背景图与端口安全配置',
    stats: '系统设置',
    enabled: true,
    path: '/settings',
    configPath: '/settings',
    signals: {
      views: ['SettingsView'],
      controllers: ['AIProvider', 'AIModel', 'ApiServer', 'ApiKeys', 'PortConfiguration', 'Settings', 'GitHubAccount', 'Secrets'],
    },
  },
  {
    id: 'im-gateway',
    name: 'IM 网关',
    icon: 'message-circle',
    category: 'ai',
    categoryLabel: 'AI',
    color: 'var(--el-color-success)',
    bgColor: 'var(--el-color-success-light-9)',
    description: '多渠道 IM 网关：企业微信/公众号/飞书/钉钉消息统一接入 AI Agent',
    stats: '4 通道适配',
    extraInfo: '插件形态',
    enabled: true,
    path: '/im-gateway',
    // 视图由 ImGateway 插件自带界面承载（Plugins/ImGateway/web/dist），宿主无内置页面，
    // 故不登记 views 信号（登记了会触发 check-features 幻影失败）。
    signals: { plugins: ['ImGateway'] },
  },
  {
    id: 'task-center',
    name: '运行实况',
    icon: 'check-square',
    category: 'orchestration',
    categoryLabel: '编排',
    // 色值用 token 引用（design:check 棘轮禁止新增裸色值字符串）
    color: 'var(--el-color-primary)',
    bgColor: 'var(--gold-tint)',
    description: '要你处理的审批、要续跑的回合，以及当前工具里正在跑的任务和命令',
    stats: '全量在跑',
    enabled: true,
    path: '/task-center',
    signals: { views: ['TaskCenterView'], controllers: ['TasksOverview'], plugins: ['AIAgent'] },
  },
  {
    id: 'permission-policy',
    name: '权限策略',
    icon: 'lock',
    category: 'system',
    categoryLabel: '系统',
    color: 'var(--el-color-primary)',
    bgColor: 'var(--gold-tint)',
    description: 'Agent 工具执行策略：allow/ask/deny 矩阵、白名单与审计',
    stats: '策略+审计',
    enabled: true,
    path: '/settings?cat=permission-policy',
    signals: { views: ['SettingsView'], controllers: ['Permissions'] },
  },
  {
    id: 'browser-use',
    name: '浏览器',
    icon: 'globe',
    category: 'tools',
    categoryLabel: '工具',
    color: 'var(--gold-400)',
    bgColor: 'var(--gold-tint)',
    description: '浏览器单实例是否打开，以及当前地址。只读，不操作页面。',
    stats: '只读',
    enabled: true,
    path: '/browser-use',
    signals: { views: ['BrowserSessionView'], plugins: ['BrowserUse'] },
  },
]

/**
 * 「内置特性 + 运行期清单补充」合并：
 * 以硬编码 features 为 fallback，把插件清单贡献出的菜单（未被内置特性覆盖的路由）
 * 追加为补充特性。若清单未就绪/为空（contributions 为空数组），等价于直接返回 features，
 * 从而不破坏现有界面。
 *
 * 去重依据是 path/route：插件清单 route 与内置 path 相同（如 /memory）时跳过，
 * 避免已硬编码的插件菜单重复出现。
 */
export function mergeFeatureList(contributions: PluginMenuContribution[]): FeatureItem[] {
  const existingPaths = new Set<string>(features.flatMap((f) => (f.path ? [f.path] : [])))

  const supplemental: FeatureItem[] = contributions
    .filter((c) => c.route != null && !existingPaths.has(c.route))
    .map((c) => ({
      id: c.id,
      name: c.menu,
      icon: c.icon ?? 'package',
      category: 'tools',
      categoryLabel: '插件',
      color: 'var(--el-color-info)',
      bgColor: 'var(--el-color-info-light-9)',
      description: '由插件清单贡献的功能',
      stats: '插件贡献',
      enabled: true,
      path: c.route,
      signals: { plugins: [c.id], views: c.views },
    }))

  return [...features, ...supplemental]
}
