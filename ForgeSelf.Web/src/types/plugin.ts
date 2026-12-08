/**
 * 插件类型定义
 */

/**
 * 插件状态枚举 —— 必须与后端 `PluginState`（数字枚举）顺序 + 值一致。
 * 后端 `PluginState.cs`（Plugins/Abstractions）为默认数字枚举，共 11 值 0-10：
 * 0=NotLoaded … 2=Initializing … 10=Error。
 * JSON 序列化后 `state` 为数字，前端用 `PluginState[state]` 反查名用于徽标 class/文案。
 * ⚠️ 旧版缺 `Initializing` 且自 `Initialized` 起整体错位一位（前端 Error=9 / 后端 Error=10），
 *    导致坏插件 state=10 被解析为 'unknown' 而非 'error'（2026-10-01 修正）。
 * 曾误用字符串枚举导致 `state.toLowerCase()` 渲染崩溃（2026-09-22 修复）。
 */
export enum PluginState {
  NotLoaded = 0,
  Loaded = 1,
  Initializing = 2,
  Initialized = 3,
  Starting = 4,
  Running = 5,
  Stopping = 6,
  Stopped = 7,
  Destroying = 8,
  Destroyed = 9,
  Error = 10
}

export enum PluginPermission {
  ReadSettings = 'read:settings',
  WriteSettings = 'write:settings',
  ReadData = 'read:data',
  WriteData = 'write:data',
  NetworkAccess = 'network:access',
  FileSystem = 'file:system',
  RegisterMenu = 'register:menu',
  RegisterTool = 'register:tool',
  RegisterRoute = 'register:route'
}

export enum PluginSortBy {
  Name = 'Name',
  InstallCount = 'InstallCount',
  UpdatedAt = 'UpdatedAt',
  Rating = 'Rating'
}

export interface PluginInfo {
  id: string
  name: string
  version: string
  author: string
  description: string
  iconUrl?: string
  state: PluginState
  /** 插件最近一次装载/注册/初始化失败的错误摘要（消息+类型）；无错误为 null/undefined */
  error?: string | null
  isEnabled: boolean
  category: string
  tags: string[]
  installCount: number
  rating: number
  updatedAt?: string
  hasUpdate?: boolean
}

export interface PluginDetail extends PluginInfo {
  dependencies: string[]
  permissions: string[]
  extensionPoints: string[]
  usageStats?: PluginUsageStats
  screenshots: string[]
  homepageUrl: string
  repositoryUrl: string
  license: string
  releaseNotes: string
  hasUpdate: boolean
  latestVersion?: string
}

export interface PluginExtension {
  type: 'menu' | 'tool' | 'route' | 'settings'
  count: number
}

export interface PluginUsageStats {
  totalUsage: number
  todayUsage: number
  averageDailyUsage: number
  lastUsedAt?: string
}

export interface PluginMenuItem {
  id: string
  name: string
  icon?: string
  path: string
  order: number
  parentId?: string
  pluginId: string
  children?: PluginMenuItem[]
}

export interface PluginToolFunction {
  id: string
  name: string
  description: string
  pluginId: string
  parametersSchema: Record<string, unknown>
}

export interface PluginCategory {
  name: string
  displayName: string
  count: number
  icon: string
}

export interface PluginSearchResult {
  items: PluginInfo[]
  total: number
  page: number
  pageSize: number
}

export interface PluginSearchParams {
  keyword?: string
  category?: string
  sortBy?: string
  page?: number
  pageSize?: number
}

export interface PluginVersionInfo {
  version: string
  releasedAt?: string
  releaseNotes: string
}

export interface PluginUpdateInfo {
  pluginId: string
  pluginName: string
  currentVersion: string
  latestVersion: string
  hasUpdate: boolean
  /** 更新来源：'staged'（versions/ 内已直落未生效版本，2026-09-28 输入31 去 _backups）或 'package'（插件更新源本地包目录，2026-09-28 输入27） */
  source?: string
}

/** 插件源码仓库。url 为空表示尚未保存；拉取只更新 src/，不替换已安装版本。 */
export interface PluginSourceGit {
  url: string
  suggestedUrl: string
  cloned: boolean
  message?: string
}

/** 插件更新源配置（2026-09-28，输入27）：localDir 空字符串 = 未配置/停用 */
export interface PluginUpdateSettings {
  localDir: string
  githubApiBase?: string
  nugetV3Index?: string
}

export interface PluginBackupInfo {
  backupId: string
  version: string
  createdAt: string
  size: number
}

export interface PluginTemplateInfo {
  id: string
  name: string
  description: string
  icon: string
  pluginType: string
  tags?: string[]
  files?: string[]
}

export interface ScaffoldRequest {
  name: string
  id?: string
  description?: string
  author?: string
  version?: string
  pluginType: string
}

export interface PluginListParams {
  keyword?: string
  isEnabled?: boolean
  category?: string
}

export interface PluginSettings {
  [key: string]: unknown
}

/**
 * 插件前端贡献协议（与后端 PluginMetadata.Frontend 对应）。
 * 声明插件希望前端渲染的视图、菜单、路由与图标。
 */
export interface FrontendContributes {
  views: string[]
  menu?: string
  route?: string
  icon?: string
  /**
   * 插件自带界面资源入口的相对路径（如 `frontend/index.js`），对应后端 Frontend.Entry。
   * 为空/undefined 表示插件不自带界面资源，前端走既有主包内组件映射（向后兼容）。
   */
  entry?: string
  /**
   * 插件贡献的 UI surface 类型（与后端 PluginSurfaces 对齐）。
   * 为空且声明了 route+views 时，宿主按既有约定视为 `['tab']`（向后兼容）。
   */
  surfaces?: PluginSurface[]
}

/**
 * 插件前端 surface 类型（Plugin-First 架构约定，DESIGN.md「Plugin-First 架构约定」）。
 * - tab: 顶栏/侧边栏独立页面路由（带 route+views）
 * - home-widget: 首页面板上的 slot，可被其他插件贡献/替换
 * - quick-action: 全局快捷动作（composer / 命令面板入口）
 * - status-badge: 状态栏（StatusBar）上的状态徽标
 */
export type PluginSurface = 'tab' | 'home-widget' | 'quick-action' | 'status-badge'

/**
 * 前端插件清单条目（对应 GET /api/plugin/frontend-manifest）。
 */
export interface PluginFrontendManifest {
  id: string
  name: string
  /**
   * 插件版本，用于界面资源 URL 的缓存标识（?v={version}）。
   * 为 010 新增字段，声明为可选以兼容既有清单消费方与测试夹具。
   */
  version?: string
  /**
   * 界面资源缓存标识（内容指纹）：后端基于 web/dist 入口与样式内容计算的短哈希。
   * 内容变化即变化，无需升版本即可让浏览器刷新取到新界面。
   * 前端拼装 JS/CSS 资源 URL 时优先用此值，回退到 {@link version}。
   */
  webVersion?: string
  frontend: FrontendContributes | null
  isEnabled: boolean
}

/**
 * 由清单归一化出的菜单贡献条目（store 的 menus getter 输出）。
 * 供 features.ts 做「内置特性 + 运行期清单补充」合并。
 */
export interface PluginMenuContribution {
  id: string
  name: string
  menu: string
  route: string | null
  icon: string | null
  views: string[]
}
