---
title: Sems Git 栏需求文档（状态分组 + 目录树）
status: 需求提案（关键决策已由用户拍板；实现另走 AI-Native 九阶段）
last_updated: 2026-11-27
plugin: sems
plugin_version_at_writing: 1.3.0
---

# Sems Git 栏需求文档

## 0. 一句话与边界

给项目工作台侧栏加第六栏「Git」，只读展示当前项目相对 Git 的变更：**先按暂存状态分两组，每组内按目录树组织文件**。本期不暂存、不提交、不展示 diff；对外新增 1 个只读工具 `sems_git_status`。

**已拍板决策**：树=状态分组+目录树；实现=git CLI（`status --porcelain=v2 -z`）；对外=新增 `sems_git_status`，入参 `root`（与 `sems_register_project` 同名，必须命中已登记档案）；变更展示上限=500。

本文件是 Git 栏的需求真源。实现前按 `AGENTS.md` §11 走 AI-Native 九阶段并产出 pilot 工件；本文编写本身不走工件链。

## 1. 借鉴了什么（调研结论）

| 工具 | 可借鉴点 | 明确不借鉴 |
| --- | --- | --- |
| VS Code Source Control | `git status --porcelain=v2` 实时解析、不自建状态缓存；「更改 / 暂存的更改」两组；同一文件可同时出现在两组；树/列表切换；状态字母 + 数量角标 | 暂存/提交/按行暂存、拖拽跨组、提交输入框 |
| lazygit | 状态面板分区（Files / Staged / Branches / Commits）；调用 git 二进制而非重实现 git 语义 | 键盘流、分屏、stash/rebase 等写操作 |
| tig | 极轻量、只读浏览的定位；大仓库启动快 | 日志浏览为主的状态模型、TUI 交互 |

出处：
- <https://code.visualstudio.com/docs/sourcecontrol/staging-commits>（两组划分、状态字母、树/列表切换、同文件两组并存的语义）
- <https://homelabcentral.net/software/version-control/lazygit>（lazygit 调 git 二进制、面板分区）
- <https://www.pistack.xyz/posts/2026-08-29-lazygit-vs-gitui-vs-tig-git-terminal-ui-comparison>（tig 轻量只读、大仓库性能对比）

**结论**：本期借鉴的是 VS Code 的信息组织（状态分组 + 目录树 + 状态字母），实现走 git CLI。不搬 TUI 的交互外壳。

## 2. 现状事实（已读代码，非提案）

| 事实 | 依据 |
| --- | --- |
| 项目内导航为五栏：概览 / 运行 / 规格 / 插件 / 设置 | `web/src/workbench/WorkbenchView.vue` 的 `NAV`、`docs/01-requirements.md` §2.2 |
| 项目 DTO 已有 `isGitRepo`、`pathExists`，仅作标记展示，无任何 git 内容 | `web/src/workbench/workbenchStore.ts`、`web/src/types.ts`、`ProjectCard.vue`、`ProjectDashboard.vue` |
| 管理端点统一挂 `ApiKeyPolicy`，返回 `{success, ...}` 封套 | `Controllers/ProjectsController.cs` |
| 已有用 `Process` 在项目根目录启动子进程的先例 | `Services/RunnerService.cs` |
| 项目档案数据经 `IProjectService` 落宿主 `IProjectRegistry`，插件不直连接缝 | `Controllers/ProjectsController.cs` 注释、`docs/requirements.md` §1 |
| 现有 22 个 `sems_*` 工具契约本轮不改；本期新增 1 个只读工具 `sems_git_status`（入参 `root`，必须已登记） | `docs/01-requirements.md` §2.4、`ToolExtensions.cs`（13 个工具实现） |
| 「AI 原生开发管理平台」方案不纳入本轮路线 | `docs/01-requirements.md` §2.3 |

## 3. 定位与信息架构

- **入口**：项目工作台侧栏新增第六栏「Git」，路由 `/git`。位置在「规格」之后、「插件」之前——与规格的「关联变更」属同一变更事实语境，且不挪动概览/运行/设置三个锚点。
- **显示前提**：仅项目态显示。未打开项目时不出现该栏。
- **数据对象**：当前项目的根目录，路径只从已登记档案取，不接收前端传入路径。
- **对外能力**：新增 1 个只读工具 `sems_git_status`，入参 `root`（目录绝对路径，必须命中已登记档案）。服务端由 root 解析到档案 id，与 HTTP 端点共用同一份服务，保证 UI 与 MCP 结果一致。
- **术语**：组 = 按暂存状态划分的顶层分区（两组）；树 = 组内按目录层级组织的变更文件；状态字母 = 单个文件的变更类型标记。

## 4. 需求与验收标准

编号 `G-FR*` / `G-AC*` 与现有 `F*` / `I*` 编号不冲突。「应」= 必须；「宜」= 建议。

### 4.1 后端数据获取

**G-FR1** 应提供一个只读端点，返回当前项目的 git 变更清单。

- G-AC1.1 给定已登记且为 git 仓库的项目 id，`GET /api/projects/{id}/git/status` 返回 200 且 `success=true`，`data.groups` 恰含 `unstaged`、`staged` 两组。
- G-AC1.2 给定非 git 仓库的项目 id，返回 200 + `success=false` + 明确消息，不返回 500、不返回空列表伪装成「无变更」。
- G-AC1.3 未带令牌访问该端点返回 401，与现有管理端点一致。
- G-AC1.4 该路径用 POST / PUT / DELETE 访问返回 405。

**G-FR1b** 应提供只读工具 `sems_git_status`，入参 `root`，与 HTTP 端点共用同一份服务。

- G-AC1b.1 传入已登记项目的 `root`，返回 `{success:true,data:{...}}`，`data` 结构与 HTTP 端点 `data` 逐字段一致。
- G-AC1b.2 传入未登记的目录路径，返回 `success=false` + 明确错误「目录未登记为项目，请先 sems_register_project」，不执行 git、不猜测路径。
- G-AC1b.3 缺 `root` 或 `root` 非字符串，返回可读错误；提示沿用现有 `MissingInt` 风格（引导先 `sems_list_projects`）。
- G-AC1b.4 工具注册后经 `list_tools` 可枚举到 `sems_git_status`，`parametersSchema.required` 含 `root`。
- G-AC1b.5 每次调用沿用 `SemsToolFunctionBase` 的 `{success,data|error}` 封套与用量上报，不改既有基类。

**G-FR2** 应以 git CLI 的 `status --porcelain=v2 -z` 为事实源，自行解析，不引入 LibGit2Sharp、不自行解读 `.git` 索引。

- G-AC2.1 给定文件名含空格或中文的变更，返回的相对路径逐字符无损。
- G-AC2.2 给定同一文件既有暂存改动又有未暂存改动，该文件在两组各出现一次（VS Code 语义）。
- G-AC2.3 给定重命名文件，状态为 `R` 且能区分旧路径与新路径。
- G-AC2.4 解析失败时返回可读错误，不把原始 CLI 输出直接抛给前端。

**G-FR3** 应把变更文件列表构建成目录树，路径分隔符统一为 `/`。

- G-AC3.1 给定 `a/b/c.ts` 与 `a/d.ts` 两个变更，树含目录节点 `a`（计数 2），其下有目录 `b`（计数 1，含 `c.ts`）与文件 `d.ts`。
- G-AC3.2 Windows 反斜杠路径在返回体中一律为正斜杠。
- G-AC3.3 目录节点显示其下变更文件总数，可折叠/展开；首次进入默认展开第一层，更深层折叠。
- G-AC3.4 文件节点显示文件名、状态字母；完整相对路径在悬停或展开时可看全，超长截断不破布局。

**G-FR4** 状态字母口径应固定并在界面给出图例：

| 字母 | 含义 | 归属组 |
| --- | --- | --- |
| `M` | 已修改 | 按 XY 分到对应组 |
| `A` | 新增（已暂存） | staged |
| `D` | 删除 | 按 XY 分到对应组 |
| `R` | 重命名 | 按 XY 分到对应组 |
| `U` | 冲突（未合并） | unstaged |
| `?` | 未跟踪 | unstaged |

> `?` 表示未跟踪；`U` 只表示冲突。不采用 VS Code 用 `U` 表示 untracked 的写法，避免与 git 原生 `U`（unmerged）混淆。

### 4.2 前端展示

**G-FR5** 工作台侧栏应新增第六栏「Git」，纳入项目路由与导航判定。

- G-AC5.1 `NAV` 含 `Git` 项，点击进入 `/git`；`WbRoute`、`isProjectRoute` 同步纳入。
- G-AC5.2 非项目态（项目列表/登记/导入）不显示该栏。
- G-AC5.3 原有五栏路由与行为无回归。

**G-FR6** Git 页应按两组展示目录树，并覆盖五种状态。

- G-AC6.1 页面显示「更改」（未暂存）与「暂存的更改」两个分组，组头带文件数。
- G-AC6.2 每组各自一棵树，折叠状态互不影响。
- G-AC6.3 某组为空时显示该组空态（如「没有暂存的更改」），不整页空态。
- G-AC6.4 加载、空、出错、无权限、正常五种状态都有明确呈现；错误态显示原因与「重试」入口。
- G-AC6.5 状态不只靠颜色区分，必须带字母/文字。

**G-FR7** 应提供手动刷新，不做定时轮询。

- G-AC7.1 进入 Git 页自动拉取一次；点「刷新」重新拉取。
- G-AC7.2 刷新不整页闪、不丢滚动位置、不清空折叠状态。
- G-AC7.3 页面停留期间不发起周期性 git 查询。

### 4.3 只读保证与降级

**G-FR8** 本期为纯只读展示。

- G-AC8.1 Git 页无任何写操作入口（暂存、取消暂存、提交、放弃修改、签出）。
- G-AC8.2 后端只有 GET 端点；任何写语义都不随本期引入。
- G-AC8.3 git 子进程参数只用白名单固定参数 + 档案里的项目根目录，用参数列表传递，不经 shell 拼接；不接受前端传来的路径。

**G-FR9** 应对不可用时给出明确原因，不静默降级。

- G-AC9.1 本机未检测到 git：提示「未检测到 git，请安装后重试」，不显示空树。
- G-AC9.2 项目目录不可达：提示目录不可达，不尝试执行 git。
- G-AC9.3 git 命令超时：返回可读超时提示，请求不悬挂；超时上限可配置。
- G-AC9.4 变更条数超过 **500**（已拍板，实现时以常量配置）：返回 `truncated=true` 并提示「仅显示前 500 项」，不假装全量。

### 4.4 数据层与测试

**G-FR10** 前端请求与类型应归入既有数据层，页面不直接 `fetch`。

- G-AC10.1 新增 `web/src/gitApi.ts`（与 `specApi.ts` 并列），页面只调用其导出函数。
- G-AC10.2 响应与树节点类型定义在 `web/src/types.ts`。

**G-FR11** 应有单测与 e2e 覆盖。

- G-AC11.1 单测覆盖：porcelain v2 解析、中文/空格路径、重命名、同文件两组、树构建、各错误态。
- G-AC11.2 e2e 走真实后端 + 临时真实 git 仓库（造真实变更），零 mock；截图归档。
- G-AC11.3 e2e 覆盖无令牌 401 与非 git 项目提示。

## 5. 数据契约（建议，实现时细化）

`GET /api/projects/{id}/git/status`

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `success` | boolean | 与现有封套一致 |
| `data.isGitRepo` | boolean | 是否为 git 仓库 |
| `data.branch` | string? | 当前分支名，可空 |
| `data.head` | string? | 短提交哈希，可空 |
| `data.groups` | array | 恰两组：`unstaged`（更改）、`staged`（暂存的更改） |
| `data.groups[].key` | string | `unstaged` / `staged` |
| `data.groups[].label` | string | 界面文案 |
| `data.groups[].count` | number | 该组变更文件数 |
| `data.groups[].tree` | array | 目录树节点数组 |
| `data.truncated` | boolean | 是否因超限截断 |
| `message` | string? | `success=false` 时的可读原因 |

树节点 `GitTreeNode`：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `type` | `'dir' \| 'file'` | 节点类型 |
| `name` | string | 显示名（目录名或文件名） |
| `path` | string | 相对项目根的正斜杠路径 |
| `status` | string? | 仅文件节点有：`M/A/D/R/U/?` |
| `oldPath` | string? | 仅 `R` 有：重命名前路径 |
| `count` | number? | 仅目录节点有：其下变更文件数 |
| `children` | array? | 仅目录节点有：子节点 |

## 6. 决策与待决问题

### 6.1 已拍板

| 项 | 结论 | 理由 |
| --- | --- | --- |
| 树的组织维度 | 状态分组 + 目录树 | 用户 2026-11-27 明确选择；VS Code 范式成熟 |
| 入口位置 | 侧栏第六栏「Git」 | 用户说「加一栏」，Sems 语境「栏」= 侧栏导航项（见 `01-requirements.md` §2.2「五栏」） |
| 本期范围 | 纯只读展示 | 用户说「先做 git 展示」 |
| U1 实现 | git CLI `status --porcelain=v2 -z --untracked-files=all` | 用户 2026-11-27 拍板 `cli`；已有 `Process` 先例、`-z` 解决中文路径、无新依赖；`-uall` 为实测必要项：`?` 记录默认折叠目录（`? src/`），逐文件展开才能按目录树组织（VS Code 同款参数，2026-11-28 实测追加） |
| U4 对外工具 | 新增 `sems_git_status` | 用户 2026-11-27 拍板 `出 mcp`；现有 22 个工具契约不变，仅新增 1 个只读工具 |
| U5 变更上限 | 500 | 用户 2026-11-27 澄清「500 是 git 展示的变更上限」（原输入 509 为笔误） |
| U6 工具入参 | `root`，必须已登记 | 用户 2026-11-27 拍板「必须已登记（推荐）」；与 `sems_register_project` 同名，服务端解析到档案 id |

### 6.2 待拍板（用户未明确表态，按推荐值执行；每项 ≥2 方案 + 推荐）

| 编号 | 问题 | 方案 A | 方案 B | 推荐与理由 |
| --- | --- | --- | --- | --- |
| U2 | 未检测到 git 时 | 明确提示「未检测到 git，请安装后重试」 | 静默显示空态 | **A**。静默空态会被误读为「没有改动」，违背「事实与未知分开」。用户未明确拍板，按推荐值执行 |
| U3 | 刷新策略 | 进页拉一次 + 手动刷新 | 定时轮询（如每 5 秒） | **A**。纯只读场景不值得持续开 git 进程；轮询会放大 CLI 的大仓库代价。用户未明确拍板，按推荐值执行 |
| U6 | `sems_git_status` 入参形态 | `root`（目录绝对路径，必须已登记），沿用 `sems_register_project` 命名；服务端解析到档案 id | `id`（整数，来自 `sems_list_projects`） | **A**（用户 2026-11-27 拍板：直接给目录、`root`、必须已登记）。少一次 list、符合 Agent 调用直觉；必须已登记保证不扩张安全边界、与 UI 结果一致 |

## 7. 非目标

- 不暂存、取消暂存、提交、推送、拉取、放弃修改、签出、stash、rebase。
- 不展示 diff 内容、不做文件对比视图。
- 不提供树/列表切换（本期固定树）。
- 不提供按文件名搜索过滤。
- 不展示提交历史、分支列表、远端 ahead/behind。（2026-12-02 更新：分支列表/创建/切换/安全删除已由 [04-git-branches-requirements.md](./04-git-branches-requirements.md) 落地为「分支管理」页签；提交历史与远端信息仍是非目标。）
- 不新增除 `sems_git_status` 以外的 `sems_*` 工具，不改现有 22 个工具契约。
- `sems_git_status` 不接收任意未登记目录（必须命中档案），不执行写操作。
- 本需求文档阶段不改代码（含 e2e 工具枚举断言 13→14）；实现获批后在 pilot 中处理。
- 不在登记/导入项目时初始化 git 仓库。
- 不做跨项目汇总；只看当前项目。

## 8. 用户验证清单

- [ ] 侧栏出现第六栏「Git」，位置在「规格」与「插件」之间；未打开项目时不显示。
- [ ] 打开一个真实 git 项目，能看到「更改」「暂存的更改」两组，组头数量正确。
- [ ] 造一个多级目录变更，目录树按层级折叠，目录角标数字正确。
- [ ] 造一个中文名 + 空格路径的变更，路径显示完整无损。
- [ ] 造一个同文件先暂存再改的变更，该文件在两组各出现一次。
- [ ] 造一个未跟踪文件和一个重命名文件，分别显示 `?` 与 `R`，图例能对上。
- [ ] 打开一个非 git 项目，显示明确提示而非空树。
- [ ] 在没装 git 的环境（或模拟 PATH 缺失）打开，显示「未检测到 git」。
- [ ] 点刷新后数据更新，滚动位置与折叠状态不丢。
- [ ] 页面上找不到任何写操作按钮；无令牌访问端点返回 401。
- [ ] 经 `list_tools` 能枚举到 `sems_git_status`，`required` 含 `root`；传已登记 `root` 的结果与 UI 逐字段一致。
- [ ] 传未登记目录时返回「目录未登记为项目」，且不执行 git。
- [ ] 造 501 个变更，界面与工具都返回 `truncated=true` 并提示「仅显示前 500 项」。
- [ ] 浅色/深色主题下状态字母可读，不靠颜色区分。
- [ ] 构建 + 单测 + 插件层 e2e 全绿，截图归档。

## 9. 与其它文档的关系

- 本文件是 Git 栏的需求真源；`docs/01-requirements.md`（v1.0.5）是工作台整体需求真源。
- `01-requirements.md` §2.4 已同步：工具契约从「22 个不改」改为「22 个不改 + 新增 1 个只读 `sems_git_status`」；§2.2 五栏→六栏、§1 定位补「看 git 变更」留到实现阶段，避免本次擅自扩大范围。
- `docs/ui-design-brief.md` 是 UI 交互真源；本文件第 4.2、5 节是 Git 页交互的输入，获批后回写该文。
- 实现按 `AGENTS.md` §11 另立 pilot；缺陷按 `problem-class-closure` 技能闭环。
