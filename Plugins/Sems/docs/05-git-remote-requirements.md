---
title: Sems Git 远端同步需求文档（fetch / pull --ff-only / push + ↑↓ 待同步计数）
status: 已实现（随 sems 1.6.0 落地，2026-12-09）
last_updated: 2026-12-13
plugin: sems
plugin_version_at_writing: 1.6.0
---

# Sems Git 远端同步需求文档

## 0. 一句话与边界

「改动」页签头部补齐**远端视角**：分支名旁 `↑N ↓M`（待推送 / 待拉取）与「N 项待提交」聚合徽标；
工具行新增三操作：**获取（fetch，仅刷新远端认知）**、**拉取（pull --ff-only，仅快进合并）**、
**推送（push，二次确认；无上游自动 `-u` 首推，对标 VS Code publish）**。操作成功后用返回数据原地刷新，计数即时归零。
仍不做：stage/unstage/commit/discard、diff、merge/rebase 策略、远端管理（增删 remote）、MCP 工具（维持 main 现状 24 个不变）。

## 1. 与 03 / 04 的关系

- 03 非目标中「远端视角不做」由本需求**部分取代**（只读计数 + fetch/pull/push 三操作）；其余非目标继续成立。
- 03 的契约、解析器、上限 500、设计内不可用口径（HTTP 200 + success=false + 可读原因）**逐字不变**，本需求为纯加字段。
- 04 的页签结构不变，能力落在默认「改动」页签头部；无上游时获取/拉取禁用 + tooltip，推送保持可点（支持首推）。

## 2. 需求与验收标准（`R-FR*` / `R-AC*`）

**R-FR1** 状态契约携带远端信息（向后兼容，纯加字段）。

- R-AC1.1 `GitStatusData` 新增 `upstream:string?` / `ahead:int?` / `behind:int?`；来源 porcelain v2 头
  `# branch.upstream <name>` 与 `# branch.ab +<ahead> -<behind>`（无上游时 branch.ab 整行不出现）。
- R-AC1.2 无上游 / detached：三字段全 null；解析零新进程（同一 `git status --porcelain=v2 -z --branch` 输出）。
- R-AC1.3 既有字段（isGitRepo / branch / head / groups / truncated）逐字不变。

**R-FR2** 应展示待同步与待提交计数（VS Code 式）。

- R-AC2.1 upstream 非 null：分支名旁显示 `↑ahead ↓behind`；null 则不显示徽标。
- R-AC2.2 组头旁显示「N 项待提交」聚合徽标（更改 + 暂存合计）。
- R-AC2.3 计数与 `git status -sb` 一致（解析器单测覆盖有上游 / 无上游 / detached 三态）。

**R-FR3** 应支持获取（fetch）。

- R-AC3.1 `POST /api/projects/{id}/git/fetch` 成功返回刷新后的完整 `GitStatusData`。
- R-AC3.2 无远端 / 网络不可达 / 认证失败：success=false + 分类中文原因，不挂起
  （子进程注入 `GIT_TERMINAL_PROMPT=0`，超时 60s）。

**R-FR4** 应支持推送（push，二次确认）。

- R-AC4.1 前端走 confirmOps 二次确认（列分支与待推送数），取消零请求。
- R-AC4.2 `POST /api/projects/{id}/git/push`：裸 push 报「无上游」时自动重试 `git push -u origin HEAD` 首推。
- R-AC4.3 non-fast-forward 被拒 → 「远端有新提交，请先拉取」；认证 / 网络 / 无远端分类中文；超时 120s（网络放宽）。

**R-FR5** 应支持安全拉取（pull --ff-only）。

- R-AC5.1 `POST /api/projects/{id}/git/pull` 仅快进；成功 ↓N 归零并返回刷新状态。
- R-AC5.2 本地与远端分叉：git 拒绝 → 中文引导「请在终端处理（合并/变基）」，**不产生任何合并提交**。
- R-AC5.3 本地改动会被覆盖 → 复用 03 的 would-be-overwritten 分类口径。

## 3. 错误分类（`GitRemoteErrors.Classify`，全部可读中文）

| 类别 | 触发 | 引导 |
| --- | --- | --- |
| 分叉拒绝 | pull --ff-only 被 git 拒绝 | 请在终端处理（合并/变基）后再拉取 |
| 推送被拒 | push non-fast-forward | 远端有新提交，请先拉取 |
| 工作区会被覆盖 | pull 会覆盖未提交改动 | 先在「改动」页签提交或暂存 |
| 无远端或不可达 | `No configured push destination` / 网络失败 | 检查远端仓库配置与网络 |
| 认证失败 | `Authentication failed` / 凭据被拒 | 检查凭据（GCM / SSH）后重试 |
| 无上游 | push 无上游且自动首推不可用 | 先推送设置上游，或手动 `-u` |
| 其余 | 未识别 stderr | 原始 stderr 兜底透出（GitUnavailable 口径） |

## 4. 实现落点（一图流）

- 解析：`GitStatusService.ParseHeader` 增 `branch.upstream` / `branch.ab` 两头（零新进程）。
- 服务：`GitRemoteService`（`IGitRemoteService`），统一 `SemsResult<GitStatusData>`，操作后回读 status，与分支服务「操作后回读列表」同型。
- 端点：`ProjectsController` 三个 POST；`SemsPlugin` 注册 scoped。
- 前端：`gitApi.ts` 三函数 + 新字段；`ProjectGitView.vue` 头部徽标与三按钮；`confirmOps.ts` push 文案。
- 版本：`plugin.json` / `web/package.json` 1.5.0 → 1.6.0。

## 5. 用户验证清单

- [ ] 有上游分支：↑↓ 计数与 `git status -sb` 一致；fetch 后 ↓N 变化可见。
- [ ] push 确认弹窗 → 成功后 ↑N 归零；远端领先被拒给中文引导先拉取。
- [ ] pull --ff-only：快进成功 ↓N 归零；分叉仓被拒且无合并提交产生。
- [ ] 无上游：↑↓ 隐藏、获取/拉取禁用；推送自动 `-u` 首推成功。
- [ ] 非 git 仓 / 未装 git / 无远端 / 凭据失败 / 超时：可读中文提示，不挂起不弹错误窗。
- [ ] MCP `list_tools` 维持 24 个（本特性零新增）。

## 6. 视觉与明暗态验收（`R-VIS*`，2026-12-12 回填）

> **为什么补这一节**：本节之前，本文档 grep「对比度/视觉/暗色/WCAG/色差」= **0 命中** → **色差与明暗态从未进入验收定义**，
> 这是「远端同步」pilot 证据全 Verified 却在**定义上就不覆盖色差**的根因。本节把色差写成**可测阈值**：阈值缺失即视为未验收。
> 口径与阈值与 `04-git-branches-requirements.md` 的 `B-VIS*` 一致（同一套 Git 页签，两份文档不得各写各的）。

**R-VIS1** 「改动」页签头部的远端徽标在**亮/暗两态**均须满足可测对比度阈值。

- R-VIS1.1 **正文与徽标文字**：亮/暗两态对比度 **≥4.5:1**（WCAG AA）。**取值口径**：`getComputedStyle` 取实际计算色（含 `opacity` 合成后的实际呈现色）后实算对比度，**禁止目测估算**。
- R-VIS1.2 **实测数值必须进证据**：每次改动本界面样式后，亮/暗两态各取一次实算数值，写入对应 pilot 的 `05-evidence.md`，并注明**实测基线提交号**；未写数值的样式改动按**未验收**处理。
- R-VIS1.3 **数值基线过期即失效**：基线提交变更后，上一版实测数值视为「已过期」，须在新基线上重测并整表替换。
- R-VIS1.4 **UI 组件/图形类**（徽标底色、边框、禁用态）：对比度 **≥3:1**。

**R-VIS2** 具体表面（当前实现中的问题点，逐条列出以免验收时漏看）。

- R-VIS2.1 **禁用 opacity 降级**：`.git-sync-none`（`opacity:.55`）与 `.git-pending`（`opacity:.65`）不得用 opacity 做「变淡」——opacity 降级不可测；改用**实色 secondary token**（`--el-text-color-secondary`）。
- R-VIS2.2 **金色徽标达标**：`.git-sync__up`（`--gold-400`）在近白底上实测约 **2:1**，不足 4.5:1 → 改用 `--el-color-warning` / `--el-color-primary`，或加深底色使前景文字达标。
- R-VIS2.3 **折叠徽标实色**：`.git-row__folded` 用 `--el-text-color-secondary` **实色**，不得再叠加 opacity 降级。
- R-VIS2.4 **计数徽标成对取 token**：↑↓ 待同步计数、「N 项待提交」聚合徽标的底色与文字色必须成对取自语义 token，且两态达标。
- R-VIS2.5 **禁胶囊徽标**：`border-radius:999px` 违反 DESIGN.md，徽标圆角 **≤6px**。

**R-VIS3** 三操作（获取/拉取/推送）按钮。

- R-VIS3.1 三个按钮在**亮/暗两态**文字对比度 **≥4.5:1**；禁用态（无上游时获取/拉取禁用）文字对比度同样 **≥4.5:1**，且 tooltip/悬停给出可读原因（承接 §1 第 2 条）。
- R-VIS3.2 推送为危险写操作，确认框底色与文字色沿用宿主确认框 token，**不得**自造裸色值。

**R-VIS4** 基线声明。

- R-VIS4.1 当前实测基线（分支管理侧）见 `ui-design-brief.md` 模块 22 的对比度表（**基线 `8a75a011` 实测**；当前基线 `9e2a369b` **未复测**——宿主在该基线起不来，AgentHub 单独加载即挂）。
- R-VIS4.2 远端同步侧（`.git-sync__up` / `.git-sync-none` / `.git-pending` 等）**尚无实测数值** → 复测须在宿主可启动的基线上补齐，亮/暗两态各测一遍，数值进 `05-evidence`。
