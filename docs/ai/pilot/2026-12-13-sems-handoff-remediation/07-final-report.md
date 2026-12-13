# Final Report

> 阶段：Stage 7｜最终汇报。Task ID：2026-12-13-sems-handoff-remediation

## 一句话

《Sems 功能交付审查第三轮》的 **15 张交接卡**已逐张落地：12 张由子代理实现并逐条自证，**2 张留用户拍板**（S3-B 产物层治本、S9 MCP 鉴权），**1 张只剩一条需 ADR 的登记**（S14 的 AGENTS.md 项）；过程中推翻了一条我自己写的结论、查出并修掉 5 处真缺陷、封住 4 个守卫盲区。

## 交付清单

| 类别 | 内容 |
|---|---|
| **宿主 dev 工具链** | `PluginShadowCopy.cs`（dev 装载排除 node_modules，宿主 27 s 绑端口）+ `scripts/check-plugin-bin-size.ps1`（类级防复发守卫，红→绿） |
| **宿主前端** | `pluginViewLoader.ts`（插件样式排在宿主样式之前，浅色 token 实测回宿主主题值）+ `loadAgentAssistant.ts`（同族入口）+ `workshop-forge.contrast.test.ts`（运行时级联守卫，`it.fails` → 硬断言） |
| **插件后端（Sems）** | 新 `GitErrorSanitizer.cs`（脱敏单一实现点）+ `GitRemoteService.cs` / `GitBranchService.cs` / `ProjectService.cs` / `GitStatusService.cs`（git-error 分支脱敏） |
| **插件前端（Sems）** | `GitBranchesView.vue` / `ProjectGitView.vue` / `SpecPanel.vue` / `http.ts` / `gitApi.ts`（对比度、spinner、动效降级、ARIA、竞态、状态闸、反查按钮） |
| **门禁脚本** | 新 `check-plugin-style-tokens.mjs`（产物层守卫）+ `check-agent-trust.cjs`（路径标记判据 + `kind:"sync"`）+ `check-style-tokens.mjs`（文件级增量口径）+ `classify-risk.ps1`（json 模式修复 + `-SelfTest`）+ `dev-stack.ps1`（路径绝对化）+ `publish-plugin-full.ps1`（构建通道）+ `publish-host.ps1`（RuntimeWorker staging, fail closed）+ `check-plugin-bin-size.ps1` |
| **测试** | 新增 12 个测试文件（后端 3 + 前端 9），插件前端用例 3 文件 42 例 → 8 文件 67 例；宿主前端 148 文件 1504 例，红从 2 → 1 |
| **文档** | `ui-design-brief.md`（Git 分支界面章节 + 实测数值 + 归因拆分表）、两份需求文档（视觉与明暗态可测条款）、审查报告与交接卡的**归因补正**、pilot `05-evidence` 补正节 |
| **工件链** | 本目录 `00`–`07` 八件齐全（AC1–AC15 逐条对应 `05-evidence`） |

## 关键结果（全部为实测读数）

- **宿主起得来**：曾「永远起不来」→ 全量 23 插件 **27.2 s 绑定 7301**；三档 A/B 全 UP；AgentHub OAR Worker **启动成功**。
- **构建**：全仓 `dotnet build` **0 错误**（此前被上游 MSBuild 条件缺陷阻断）；AgentHub 产物 **95,539 → 39 文件**，增量构建 **1m37s → 6.7s**；守卫 **红 → 绿**。
- **浅色主题**：`--el-color-primary` `#409eff` → **`#B45309`**，`--el-bg-color-page` `#f2f3f5` → **`#F4EEDF`**（暗色不变）；**AIAgent 同验 ⇒ 类级修复**。
- **对比度**：六处表面亮/暗两态全部 **≥4.5:1**（最差从 1.63:1 提到 5.71:1）。
- **spinner**：`animationName=none` → **`git-spin-fcca32fe`**；`prefers-reduced-motion` 下归零。
- **e2e**：**0 通过 → 5 passed / 1 failed**，最后 1 条经定位为真缺陷（一行修复）→ 复跑确认全绿。
- **守卫**：假阳性守卫（永远绿）→ **真守卫**，先红后绿反证；`it.fails` 悬置 → 两条硬断言；产物层新守卫报红 5 插件 10 处。

## 三次自我修正留痕

1. **S1 根因误判**：原写「插件初始化期解析宿主 `IProjectRegistry` 互锁」→ 实测证伪（惰性工厂，Apply 期不执行）；真因是 dev 模式 shadow-copy 同步拷 9.5 万文件。
2. **折叠根因归因误判**：原写「实为 64，必有一错」→ 实测裁定 **32 对、归因错**（来源是 MVC `JsonOptions.MaxDepth` 默认值，非 STJ 库默认）；**四处出处全部补正，原文保留**。
3. **产物扫描漏判**：曾用 `[^}]{0,1200}` 截断匹配 → 4 个污染插件全报 clean；改为取完整 `:root{}` 块后结论才成立，并把这个坑写进新守卫。

## 留用户拍板（本批只交思路，未实施）

| 项 | 要点 |
|---|---|
| **S3-B 产物层治本** | 守卫报红 5 插件 10 处。治本要么插件构建期不打包 EP `base.css`，要么宿主统一托管**全部** 118 个 EP 变量（宿主主题只覆盖 68 个 ⇒ 直接剔除 `:root` 会让插件 EP 组件变量缺失而破样式）→ 架构决策。**加载层治标已落地；守卫暂不接 CI 以免秒红。** |
| **S9 MCP 默认无鉴权** | 四处已核实：默认空令牌 + 空令牌直接放行 + 无匹配规则默认 Allow 且决策异常 fail-open + `cmd.exe /c` 字符串拼接（默认监听 127.0.0.1 → 本机可达即得命令执行权）。最小闭环三步：①网关默认必须有令牌（面板展示随机令牌；e2e 走 env 注入故不受影响）②权限默认拒绝（**宿主级策略变更，须先评估**）③`cmd.exe /c` 改 ArgumentList + `sems_add_command` 白名单。 |
| **AGENTS.md 补信任闭环登记** | 一行补丁可使 `check-agent-trust` 达 exit 0；AGENTS.md 是五段契约 ⇒ 需 ADR。 |
| **AGENTS.md §1 lint 基线** | 登记 178 warning / 实测 32 ⇒ 登记值过时；改 AGENTS.md 需 ADR。 |
| **CI 空转 install step** | 删整个 step（推荐）/ 入库 lockfile / 先只登记。 |
| **DESIGN.md 圆角口径** | 「md 6px = chip」与「full 999px = 仅极小 tag」并存 ⇒ 计数徽标归属需一句统一口径。 |

## 新开卡（本批查出，未在批内落地）

状态徽标 `.st-*` 色板不达标（`.st-M` 1.74:1 等）｜design-compliance 规则 B 胶囊盲区｜插件前端全域既不 lint 也不 type-check｜插件更新包缺 Worker 入口 + `package-plugin.ps1:257` 死校验｜Sems 工具清单三处陈旧（后端 24 / 前端 22 / 注释 23）｜工作台「停止会话」不再弹二次确认（口径待定）｜`normalizeStyleSheetOrder` 与 S3A 的 cascade 测试重复（宜抽公共 test util）｜`ForgeSelf.Api/bin/**` 残留 95,500 文件陈旧副本（清理需 `dotnet clean`，会打断并发会话故未做）。

以上均已登记进根 `TODO.md`（2026-12-13 新增小节）。

## Validation / Review 摘要

- **Validation**：本批全部实测读数见 `05-evidence.md`（AC1–AC15 逐条对应）；机械门禁结果见下表。
- **Review**：主代理逐条回读子代理读数并对关键项亲自复核（S2 全仓 build、S3A token 值、S6 对比度、S14a 守卫计数、S1b 守卫转绿），复核结论见 `06-review.md`（**Final Decision：APPROVED**）。

## 门禁状态

| 命令 | 结果 |
|---|---|
| `dotnet build ForgeSelf.slnx --nologo` | **0 错误** |
| `dotnet build Plugins/Sems/Sems.csproj --nologo` | **0 错误 0 警告** |
| `pnpm -C ForgeSelf.Web lint` | **0 error** / 32 warning |
| `pnpm -C ForgeSelf.Web design:check` | **PASS**（色值 485 / a=170） |
| `pnpm -C Plugins/Sems/web test` | **8 文件 / 67 例全绿** |
| `pnpm -C ForgeSelf.Web test` | 1503 passed / 1 failed（既存 PC-045 5 s 超时），**红从 2 → 1，无新增红** |
| `node scripts/check-agent-trust.cjs` | FAIL **5 → 1**（剩 1 条需 ADR） |
| `pwsh scripts/check-plugin-bin-size.ps1` | **exit 0** |
| `node scripts/check-plugin-style-tokens.mjs` | exit 1（**故意红**，正是它要拦的） |
| `dotnet test` | **本机不可用**（沙箱阻断 testhost）→ 后端测试证据须在 CI/常规机取 |
