---
title: Sems Git 分支管理页签需求文档（页签化 + 本地分支管理）
status: 已实现（2026-12-02，随 sems 1.4.0 落地）
last_updated: 2026-12-02
plugin: sems
plugin_version_at_writing: 1.4.0
---

# Sems Git 分支管理页签需求文档

## 0. 一句话与边界

把项目工作台的「Git」栏从单一「改动」视图改为**页签形式**：默认显示「改动」（内容与 03-git-panel 完全一致），
新增「分支管理」页签提供本地分支能力：**列出本地分支并标识当前分支、创建分支、切换分支、安全删除分支**。
仍不做：远端分支 / 推送拉取 / 暂存提交 / diff 视图 / 强制删除（`-D`）。

## 1. 与 03-git-panel 的关系

- 03 非目标中「不展示分支列表」「不签出」两条**由本需求取代**；其余非目标继续成立。
- 「改动」页签的契约、解析器、上限 500、设计内不可用口径（HTTP 200 + success=false + 可读原因）逐字不变。
- 对外工具数维持 23 个 `sems_*` 不变：本期分支能力**只开 HTTP 端点**（界面消费），
  不新增 MCP 工具——避免未拍板的对外写能力暴露；如需对外再按 03 G-AC1b 同型补工具。

## 2. 需求与验收标准（`B-FR*` / `B-AC*`）

**B-FR1** Git 栏应为页签形式，默认显示「改动」。

- B-AC1.1 进入 `/git` 首先看到「改动」页签内容（两组目录树），页签条含「改动」「分支管理」两项。
- B-AC1.2 切到「分支管理」再切回「改动」，改动数据不丢展开态的既有行为不受影响（组件重建后按 03 G-AC3.3 默认展开）。
- B-AC1.3 页签为视图内状态，不改 hash 路由（`/git` 仍是侧栏唯一入口，菜单/路由一致性回归不受影响）。

**B-FR2** 应列出本地分支并标识当前分支（`git for-each-ref refs/heads`，参数列表传递不经 shell，沿用 G-AC8.3 口径）。

- B-AC2.1 `GET /api/projects/{id}/git/branches` 返回 `data.branches=[{name,current,head}]`（按名升序，head 为 7 位短哈希）。
- B-AC2.2 当前分支恰有一条 `current=true`；HEAD 游离时 `detached=true` 且界面给出可读说明。
- B-AC2.3 空仓库（尚无分支）返回空列表，界面提示「首次提交后 git 会自动创建初始分支」，不伪装成错误。
- B-AC2.4 非 git 仓库 / 未装 git / 超时：HTTP 200 + success=false + 中文原因（与状态栏 G-AC1.2 同型）。

**B-FR3** 应支持创建分支（可选创建后立即切换）。

- B-AC3.1 分支名先经服务端纯函数校验（git check-ref-format 实用子集：空格/控制字符/`..`/`@{`/首尾 `/`/`.lock` 等），非法返回 400 + 中文原因，不执行 git。
- B-AC3.2 `checkout=true` 走 `git switch -c`（创建+切换原子完成）；`checkout=false` 走 `git branch`。
- B-AC3.3 重名返回 409 +「分支已存在」。
- B-AC3.4 成功返回刷新后的完整列表，界面即时反映当前分支变化。

**B-FR4** 应支持切换分支（`git switch`）。

- B-AC4.1 切换成功返回列表且目标分支 `current=true`；切到当前分支为无害成功。
- B-AC4.2 目标不存在返回 404；本地改动会被覆盖返回 409 + 引导（先提交/暂存，可去「改动」页签查看）。

**B-FR5** 应支持删除本地分支，仅安全删除（`git branch -d`）。

- B-AC5.1 删除当前分支返回 409 +「先切换再删除」；未合并分支返回 409 + 保留说明。不提供 `-D` 入口。
- B-AC5.2 界面删除必须二次确认（`runWithConfirm` + `ElMessageBox.confirm`），文案写明「安全删除、未合并会被 git 拒绝、不动工作区文件」；取消 → 一个请求都不发。

**B-FR6** 界面交互要求（对齐 §3.4 统一清单）。

- B-AC6.1 操作成败可见：成功 toast；失败 toast + 面板常驻留痕（可关闭），不允许「点了没反应」。
- B-AC6.2 写操作进行中按钮禁用防并发；每次操作后以服务端返回的最新列表为准刷新。
- B-AC6.3 禁用态可见原因：当前分支行不出现空按钮，而是常驻文案「已在该分支 / 当前分支不可删除」。
- B-AC6.4 加载/不可用/空分支三种空态文案分级（读取中… / 后端原因 / 尚无分支）。

## 3. 契约（HTTP）

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/projects/{id}/git/branches` | 列表：`{success,data:{branches:[{name,current,head}],detached}}` |
| POST | `/api/projects/{id}/git/branches` | 体 `{name, checkout?}`；成功返回最新列表 |
| POST | `/api/projects/{id}/git/branches/switch` | 体 `{name}`；成功返回最新列表 |
| DELETE | `/api/projects/{id}/git/branches?name=<urlencoded>` | 分支名可含 `/`，故走 query；成功返回最新列表 |

全部挂 `ApiKeyPolicy`（ProjectsController 类级既有）；失败封套 `{success:false,message}`，
状态码映射：Invalid→400、NotFound→404、Conflict→409、GitUnavailable→200（设计内不可用）。

## 4. 实现落点

- 后端：`Services/GitBranchService.cs`（`GitBranchNames` 校验 / `GitBranchListParser` 解析 / `GitBranchErrors` 分类均为纯函数）、
  `Controllers/ProjectsController.cs` 四端点、`SemsPlugin.Apply` 注册 `IGitBranchService`。
- 前端：`workbench/views/ProjectGitView.vue`（页签壳，默认「改动」）、`workbench/views/GitBranchesView.vue`（分支面板）、
  `gitApi.ts`（列表 available/reason + 写操作拆包抛错）、`confirmOps.ts`（`deleteBranchMessage`）。
- 测试：`Plugins/Sems.Tests/GitBranchNamesAndParserTests.cs`、`GitBranchServiceIntegrationTests.cs`（真实 git 全链路）；
  `ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs`（端点状态码矩阵）；
  `web/src/gitBranchApi.test.ts`（API 语义 + 取消不发请求）。

## 5. 已拍板 / 假设

| # | 问题 | 拍板 | 理由 |
| --- | --- | --- | --- |
| V1 | 删除是否提供强制 `-D` | 否，只 `-d` | 破坏性写操作在无人值守界面上应保守；git 拒绝文案已告知出路 |
| V2 | 是否新增 `sems_git_branches` 等对外工具 | 本期否 | 对外写能力需单独拍板；UI 与 MCP 结果一致性暂不受影响（无对应工具） |
| V3 | 页签是否入 hash | 否 | 与 03 的「进页拉一次 + 手动刷新」策略一致，视图内状态足够 |
| V4 | 操作后返回形态 | 一律返回刷新后的列表 | 前端一次拿全，避免二次请求竞态 |
