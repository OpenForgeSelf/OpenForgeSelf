---
title: Sems Git 分支管理页签需求文档（页签化 + 本地分支管理 + 提交分页）
status: 已实现（分支管理 2026-12-02 随 sems 1.4.0 落地；提交分页随 sems 1.5.0 落地）
last_updated: 2026-12-13
plugin: sems
plugin_version_at_writing: 1.5.0
---

# Sems Git 分支管理页签需求文档

## 0. 一句话与边界

把项目工作台的「Git」栏从单一「改动」视图改为**页签形式**：默认显示「改动」（内容与 03-git-panel 完全一致），
新增「分支管理」页签提供本地分支能力：**列出本地分支并标识当前分支、创建分支、切换分支、安全删除分支**。
追加（1.5.0）：分支管理每行可**展开该分支的提交历史**，从新到旧分页加载（每批 50 条，「更多」续载直到到底）。
仍不做：远端分支 / 推送拉取 / 暂存提交 / diff 视图 / 强制删除（`-D`）/ 提交详情（正文、改动文件、cherry-pick 等）。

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
| GET | `/api/projects/{id}/git/branches/commits?name=<urlencoded>&skip=<n>&take=<n>` | 提交分页（1.5.0）：`{success,data:{commits:[{sha,author,date,subject}],hasMore}}` |

全部挂 `ApiKeyPolicy`（ProjectsController 类级既有）；失败封套 `{success:false,message}`，
状态码映射：Invalid→400、NotFound→404、Conflict→409、GitUnavailable→200（设计内不可用）。

## 3b. 提交分页需求与验收标准（`C-FR*` / `C-AC*`，1.5.0 追加）

竞品口径（承 docs/03 结论）：信息组织学 **VS Code**（分支可展开其提交历史，每行 = 短哈希 + 标题 + 作者 +
相对时间）；分页学 **GitHub commits**（从新到旧、按批追加「更多/Older」按钮，到底显式结束态）。
每批 **50 条**（用户 2026-12-02 拍板，替代 GitHub 的 35）。

**C-FR1** 每个分支行应可点开展开该分支的提交历史（`git log <name>`，参数列表传递不经 shell）。

- C-AC1.1 展开首屏加载最新 50 条；行内展示：7 位短哈希（等宽字体）、标题（超长省略 + title 悬浮全文）、作者、相对时间。
- C-AC1.2 相对时间口径：刚刚 / x 分钟前 / x 小时前 / x 天内显示「x 天前」，更早显示绝对日期「YYYY年M月D日」（GitHub 口径）。
- C-AC1.3 提交日期后端输出 `%aI`（严格 ISO 8601 含时区），界面负责格式化；异常缺省 `date=null` 时时间位留空不报错。
- C-AC1.4 中文作者/标题不被转义或破坏（`core.quotepath=false` + NUL 分隔解析；单测覆盖 tab/中文/冒号标题）。

**C-FR2** 分页：`hasMore=true` 时显示「更多」，点击续载下一批 50 条，直到加载完。

- C-AC2.1 后端 `--max-count=take+1` 探测（多取一条判断是否还有），返回恰好 `take` 条 + `hasMore`；**不多显示幽灵条目、不足量不误报 hasMore**。
- C-AC2.2 「更多」仅在 `hasMore=true` 时出现（条件显示）；到底后替换为显式结束态「已加载全部 N 条提交」。
- C-AC2.3 `skip` 为已加载条数偏移；`take` 上限 200 钳制，`take<=0` 回退默认 50。
- C-AC2.4 加载中：行内 spinner 文案（首屏）/「更多」按钮 loading（续载），不允许「点了没反应」。
- C-AC2.5 分页读取失败行内留痕 + 重试按钮，不影响分支行其余操作；已成功加载的页保留。

**C-FR3** 状态与边界。

- C-AC3.1 空态：分支无提交显示「该分支暂无提交记录。」。
- C-AC3.2 展开态按分支名缓存，切收再开不重复请求；分支列表刷新或任何写操作（建/切/删）成功后整体重置
  （分支头可能已变，旧提交页视为过期）。
- C-AC3.3 分支不存在 → 404 + 中文原因（git stderr `unknown revision / ambiguous argument / invalid reference` 归入 NotFound）；
  非法名 → 400（复用 `GitBranchNames.Validate`）；非 git 仓库等 → HTTP 200 + success=false（设计内不可用口径不变）。
- C-AC3.4 skip 超出历史长度返回空列表 + `hasMore=false`（git 原生行为，非错误）。

## 3c. 视觉与明暗态验收（`B-VIS*`，2026-12-12 回填）

> **为什么补这一节**：本节之前，本文档 grep「对比度/视觉/暗色/WCAG/色差」= **0 命中** → **色差与明暗态从未进入验收定义**，
> 这是「分支管理」pilot 证据全 Verified 却在**定义上就不覆盖色差**的根因。本节把色差写成**可测阈值**：阈值缺失即视为未验收。

**B-VIS1** 分支管理界面在**亮/暗两态**均须满足可测对比度阈值。

- B-VIS1.1 **正文与次要文字**：亮/暗两态对比度 **≥4.5:1**（WCAG AA）。**取值口径**：`getComputedStyle` 取实际计算色（含 `opacity` 合成后的实际呈现色）后实算对比度，**禁止目测估算**。
- B-VIS1.2 **实测数值必须进证据**：每次改动本界面样式后，亮/暗两态各取一次实算数值，写入对应 pilot 的 `05-evidence.md`，并注明**实测基线提交号**；未写数值的样式改动按**未验收**处理。
- B-VIS1.3 **数值基线过期即失效**：基线提交变更后，上一版实测数值视为「已过期」，不得沿用；须在新基线上重测并整表替换。
- B-VIS1.4 **UI 组件/图形类**（徽标底色、边框、禁用态）：对比度 **≥3:1**。
- B-VIS1.5 **禁用态可读**：禁用主按钮文字对比度 **≥4.5:1**，且禁用必须同时给出可读原因（承接 B-AC6.3）。

**B-VIS2** 颜色与 token 用法。

- B-VIS2.1 **不写裸色值**：只用 `--el-*` 语义 token 与既有主题 token（`--gold-tint` / `--cinnabar-400` 等），亮暗两态由 token 自身切换。
- B-VIS2.2 **禁用 opacity 降级**：次要文案（`.br-hint` / `.br-row__head` / `.br-row__reason`）不得用 `opacity:.5~.55` 做「变淡」——opacity 降级不可测，且实测亮色对比度仅 2.80~3.18:1；改用**实色 secondary token**（`--el-text-color-secondary`）。
- B-VIS2.3 **禁用态文字色**：禁用主按钮文字用 `--el-text-color-placeholder`，不得用半透明白字。
- B-VIS2.4 **徽标底字成对取 token**：「当前」徽标 = `--el-color-primary` 底 + `--el-bg-color` 字。
- B-VIS2.5 **禁胶囊徽标**：`border-radius:999px` 违反 DESIGN.md，徽标圆角 **≤6px**。
- B-VIS2.6 **字号只用主题字号阶梯**：提交面板现混用 12 / 12.5 / 13px，其中 `12.5px` 非主题字号 → 统一到主题字号阶梯；同一组件必须写 `line-height`。
- B-VIS2.7 **状态不只靠颜色**：每个状态除颜色外必须带文字或图标。

**B-VIS3** 状态面完整。

- B-VIS3.1 分支管理须画出 **10 个状态**：loading / loadError / unavailable / empty / detached / opError / commits-loading / commits-error / commits-empty / 提交结束。
- B-VIS3.2 每个状态须有独立视觉表现（不得共用同一句文案或同一占位块），固定文案见 `ui-design-brief.md` 模块 22。

**B-VIS4** 基线声明。

- B-VIS4.1 当前实测基线见 `ui-design-brief.md` 模块 22 的对比度表（**基线 `8a75a011` 实测**；当前基线 `9e2a369b` **未复测**——宿主在该基线起不来，AgentHub 单独加载即挂）。
- B-VIS4.2 因此：**复测前不得宣称本节已验收**；复测须在宿主可启动的基线上完成，亮/暗两态各测一遍。

## 4. 实现落点

- 后端：`Services/GitBranchService.cs`（`GitBranchNames` 校验 / `GitBranchListParser` 解析 / `GitBranchErrors` 分类均为纯函数；
  1.5.0 追加 `GitCommits.DefaultPageSize=50` / `GitCommitListParser`（`%h%x00%an%x00%aI%x00%s` NUL 分隔；
  实证：log 的 pretty 语法 NUL 须写 `%x00`，`%00` 会原样输出——与 for-each-ref 不同）/
  `ListCommits`（take+1 探测、上限 200 钳制））、
  `Controllers/ProjectsController.cs` 五端点、`SemsPlugin.Apply` 注册 `IGitBranchService`。
- 前端：`workbench/views/ProjectGitView.vue`（页签壳，默认「改动」）、`workbench/views/GitBranchesView.vue`（分支面板；
  1.5.0 追加分支行展开提交列表：`reactive Map<branch, {open,loading,moreLoading,error,commits,hasMore,loaded}>`）、
  `gitApi.ts`（列表 available/reason + 写操作拆包抛错 + `getGitBranchCommits` + `formatCommitTime`）、
  `confirmOps.ts`（`deleteBranchMessage`）。
- 测试：`Plugins/Sems.Tests/GitBranchNamesAndParserTests.cs`（含 `GitCommitListParserTests`）、
  `GitBranchServiceIntegrationTests.cs`（真实 git 全链路，含 56 提交分页 / 越界 skip / 默认量 / 404 / 400）；
  `ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs`（端点状态码矩阵，含 commits 端点）；
  `web/src/gitBranchApi.test.ts`（API 语义 + 取消不发请求 + 分页拆包 + 相对时间边界）。

## 5. 已拍板 / 假设

| # | 问题 | 拍板 | 理由 |
| --- | --- | --- | --- |
| V1 | 删除是否提供强制 `-D` | 否，只 `-d` | 破坏性写操作在无人值守界面上应保守；git 拒绝文案已告知出路 |
| V2 | 是否新增 `sems_git_branches` 等对外工具 | 本期否 | 对外写能力需单独拍板；UI 与 MCP 结果一致性暂不受影响（无对应工具） |
| V3 | 页签是否入 hash | 否 | 与 03 的「进页拉一次 + 手动刷新」策略一致，视图内状态足够 |
| V4 | 操作后返回形态 | 一律返回刷新后的列表 | 前端一次拿全，避免二次请求竞态 |
| V5 | 提交分页批大小 | 50 条/批（用户 2026-12-02 拍板） | GitHub 竞品默认 35；50 更贴合本项目「上限从简」纪律（同状态栏 500 上限口径），后端仍钳制上限 200 防滥用 |
| V6 | 分页方向 | skip/take 偏移追加（非游标） | 本地 git log 顺序稳定、量级小；写操作成功后整体重置缓存，规避 HEAD 变化的陈旧问题 |
| V7 | 提交行是否可点进详情 | 本期否 | 无 diff/详情端点配套；展示信息按 VS Code 分支树口径已够用 |
