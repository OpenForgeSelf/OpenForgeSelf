# mini-task：2026-11-28-sems-git-panel（轻量工件链，Intent/Spec/Plan/Task 合并）

- feature: sems-git-panel（需求真源 = `Plugins/Sems/docs/03-git-panel-requirements.md`，拍板决策齐备）
- 日期：2026-11-28
- 闸门1：用户微信明示「那你现在实现那个 git 那个功能吧，文档已经写好了，实现一下」——需求文档即 Spec，本文件直接进入实现。

## Intent（承接需求文档 §1-§2）
Sems 工作台项目外壳现有五栏（概览/运行/规格/插件/设置），缺「Git 工作区状态」视角；外部 Agent 也无法只读地问一句"这个项目现在 git 什么状态"。本任务交付：工作台第六栏「Git」只读展示 + 第 23 个对外工具 `sems_git_status`，同一份服务（IProjectService 解析档案，git CLI 取状态），HTTP 与 MCP 两个消费面一处实现。

## Spec（引用需求文档 §G-AC 全集，真源不复制）
Spec = `03-git-panel-requirements.md` §G-AC1–G-AC11。落点映射：

| AC | 落点 |
|---|---|
| G-AC1 第六栏 | WorkbenchView.vue NAV + views/ProjectGitView.vue + WbRoute `/git` |
| G-AC2 只读 | 全链路仅 `git status --porcelain=v2 -z --branch --untracked-files=all` 一条命令（ArgumentList 传参），零写操作；`-uall` 为实测必要项（`?` 记录默认折叠目录，无法按树组织） |
| G-AC3 非 Git 仓库不报错 | `SemsOpStatus.GitUnavailable` → HTTP 200 + success=false + 可读中文原因（设计内结果，非调用方错误，G-AC1.2） |
| G-AC4 恰两组 + 目录树 | GitStatusParser.Parse + BuildTree（unstaged=「更改」含 `?` 未跟踪与 `U` 冲突；staged=「暂存的更改」，G-FR4/G-AC1.1） |
| G-AC5 错误态 | 进程超时 kill（默认 5s，构造可注入，G-AC9.3）、git CLI 缺失固定文案（G-AC9.1）、git 报错 → reason + 中文文案 |
| G-AC6 上限 500 | Parse 截断 + truncated/limit（G-AC9.4） |
| G-AC7 MCP 工具 | ToolExtensions.cs `SemsGitStatusToolFunction`（root 必填→解析已登记项目） |
| G-AC8 HTTP 端点 | ProjectsController `GET api/projects/{id}/git/status`（ApiKeyPolicy）；响应键 `data` 与工具输出逐字段一致（G-AC1b.1） |
| G-AC9 目录树 | ProjectGitView.vue 扁平化渲染 + expanded 集合；目录节点 count（G-AC3.1）、首层默认展开（G-AC3.3） |
| G-AC10 刷新不轮询 | watch 项目切换 + 手动刷新按钮，无定时器 |
| G-AC11 单测 | Plugins/Sems.Tests/GitStatusParserTests.cs（19）+ GitStatusServiceIntegrationTests.cs（4，真实 git 进程）+ web/src/gitApi.spec.ts（5） |

## Plan
1. `Services/GitStatusService.cs`：DTO（JsonPropertyName camelCase，HTTP 与工具共用单一契约）+ `GitStatusParser`（porcelain v2 -z 纯解析：1/2/u/? 记录、重命名 origPath、同文件两组、#branch 头）+ `GitStatusService`（id/root 双入口、进程 5s 超时、失败分类）
2. `Plugins/Sems.Tests/`（新测试项目，xunit+Moq，注册进 ForgeSelf.slnx）：解析单测 + 真实 git 进程集成测试
3. `SemsPlugin.cs` 注册服务 + 第 23 个工具；`ToolExtensions.cs` 增 `SemsGitStatusToolFunction`；`ProjectsController.cs` 增端点
4. 前端：`gitApi.ts`（新）+ `gitApi.spec.ts`（新）+ `views/ProjectGitView.vue`（新）+ `workbenchStore.ts`（WbRoute + isProjectRoute）+ `WorkbenchView.vue`（NAV+路由分支）+ `icons.ts`（i-branch）
5. 构建 + `dotnet test` + `vitest run` + 卫生/设计门禁 + verify-pilot-artifacts + 提交

## 改动面
- 后端：`Plugins/Sems/Services/GitStatusService.cs`（新）、`Plugins/Sems/Services/ProjectService.cs`（GitUnavailable + 200 映射）、`Plugins/Sems/ToolExtensions.cs`、`Plugins/Sems/SemsPlugin.cs`、`Plugins/Sems/Controllers/ProjectsController.cs`
- 测试：`Plugins/Sems.Tests/Sems.Tests.csproj`、`GitStatusParserTests.cs`、`GitStatusServiceIntegrationTests.cs`（均新）、`ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs`（构造器补 IGitStatusService）
- 前端：`Plugins/Sems/web/src/gitApi.ts`、`gitApi.spec.ts`、`workbench/WorkbenchView.vue`、`workbench/workbenchStore.ts`、`workbench/icons.ts`、`workbench/views/ProjectGitView.vue`
- 工件：`docs/ai/pilot/2026-11-28-sems-git-panel/*`

## 缺陷修复 D1：双重解包（2026-11-29，e2e 实测抓出）
- 现象：UI 第六栏报「读取失败：后端未返回 data」，同刻 API 直调 200+data。
- 根因：`http.ts request()` 解封后 `getGitStatus` 仍按 envelope 判定（实现与头注释矛盾，spec mock 错形状掩盖）。
- 修复：`gitApi.ts` 按 groups 判定 + success=false 分支 + envelope 兜底；`gitApi.spec.ts` mock 同步 + 兼容用例。证据见 05-evidence.md 传感器 6。

## Allowed paths
仅上述文件；不触碰宿主（ForgeSelf.Api/Core/Abstractions）、McpCenter 与其他插件。

## 交互设计（Interaction Design，实际落地版）
- 入口：项目外壳侧栏第六项「Git」（图标 i-branch，位于「规格」与「插件」之间，G-AC5.1），selected 高亮 + go()。
- watch 项目切换重拉 + 顶部「刷新」按钮；**无自动轮询**。
- 读取中显示进行态文案；网络/解析异常给错误行。
- 非 Git 仓库 / 未装 git / 超时：空态文案（后端可读原因），不报红错（G-AC1.2）。
- 变更按恰两组分区（更改/暂存的更改，G-AC1.1），组头带计数；组空显示「无变更」。
- 目录树行可点击折叠/展开（caret 旋转），文件行带状态徽标；重命名显示「旧 →」+ title。
- 截断时黄条提示超过上限 500。
- 状态徽标配色：A 绿 / M 金 / D 红 / R cinnabar / U 紫 / ? 金灰 —— 复用既有 token（--gold-tint/--cinnabar-tint/--gold-400 等），零新增硬编码色（先例已核实）。

## 遗留与边界（预先声明）
- 分页/懒加载不做（500 上限封顶，超出明确标注）。
- 无本地缓存（每次进页重拉，只读轻量定位）。
- 解析器兼容 Y 位 R/C（git 现状不产生，防御性保留）。
