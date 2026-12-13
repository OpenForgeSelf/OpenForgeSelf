# Plan

> 阶段：Stage 3｜计划与落点。Task ID：2026-12-13-sems-handoff-remediation

## 执行模型

**主代理（我）**：派单、拆卡、定义验收口径、复核每个子代理的读数、收口提交与登记。
**子代理**：单个有界卡片的实现者 + 自证者；只改自己那张卡的落点文件；**不许** commit / push / 建 pilot 目录。

并发上限 4 ⇒ 每批最多 4 个子代理同时跑；**同一批内文件所有权必须不重叠**，重叠的卡强制串行（S13→S6→S7 争 `GitBranchesView.vue`；S10→S4+S8 争 `GitRemoteService.cs` / `GitBranchService.cs`）。

## 各卡落点（按批次）

| 批次 | 卡 | 落点文件 | 关键约束 |
|---|---|---|---|
| W1 | S12 | `Plugins/Sems/docs/{ui-design-brief,04-git-branches-requirements,05-git-remote-requirements}.md`、`GitStatusService.cs`（**仅注释**） | 归因必须实测裁定，不许编造 |
| W1 | S14 b/d/e | `scripts/classify-risk.ps1`、`scripts/dev-stack.ps1`、`.agents/skills/e2e-testing/SKILL.md` 等 16 个文档 | `.ps1` 保 BOM+CRLF；dev-stack 相对路径绝对化 |
| W1 | S2 | `Plugins/AgentHub/AgentHub.csproj`（106-115 行） | 不删 Exec、不动其它 target |
| W1 | S1 深挖 | **只读** | 定位真实阻塞点，不改代码 |
| W2 | S1 修 | `ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs` + 新 `scripts/check-plugin-bin-size.ps1` | 只排 `node_modules` 目录名；保留 deps.json 与私有 dll |
| W2 | S10 | 新 `Plugins/Sems/Services/GitErrorSanitizer.cs`、`GitRemoteService.cs`、`GitBranchService.cs`、`web/src/gitApi.ts` | 单一实现点；不误伤普通信息 |
| W2 | S11 | `Plugins/Sems.Tests/GitStatusParserTests.cs`、`ForgeSelf.Api.Tests/.../SemsControllerTests.cs`、新 `*.test.ts` | 假阳性守卫必须**先红后绿反证** |
| W2 | S13 | `GitBranchesView.vue`、`ProjectGitView.vue` | 照抄仓内既有 ARIA/圆角范式，不自造 |
| W2 | S15+S3C | 新 `scripts/check-plugin-style-tokens.mjs`、`workshop-forge.contrast.test.ts` | 取完整 `:root{}` 块（不截断匹配） |
| W3 | S1b | `Plugins/AgentHub/AgentHub.csproj`、`scripts/release/publish-host.ps1` | dev 不带 / 发布带；装不上即 fail closed |
| W3 | S5 | `ForgeSelf.Web/e2e/plugins/sems/*.spec.ts`、新 `e2e/helpers/*` | 不改产品代码 |
| W3 | S3A | `ForgeSelf.Web/src/utils/pluginViewLoader.ts` | 生产态只有一个 bundle link ⇒ 只能「排在宿主样式之前」 |
| W3 | S4+S8 | `Plugins/Sems/Services/{GitBranchService,GitRemoteService,ProjectService}.cs` + 测试 | 不回退 S10 的脱敏改动 |
| W4 | S6 | `GitBranchesView.vue`、`ProjectGitView.vue`、`icons.ts`、`ui-design-brief.md` | 先重测再改；交「S3 vs 插件自身」拆分表 |
| W4 | 守卫收口 | `workshop-forge.contrast.test.ts`、`loadAgentAssistant.ts` | `it.fails` → 硬断言 |
| W4 | S14 a+c | `scripts/check-agent-trust.cjs`、`scripts/agent-trust/*.json`、`scripts/check-style-tokens.mjs`、`scripts/style-token-baseline.json`、`docs/feature-map/*.md` | 基线只可因有归属的修复而更新 |
| W5 | S7 | `GitBranchesView.vue`、`web/src/http.ts`、新 `*.test.ts` | 等 S6 释放文件 |
| W5 | S5 复跑 | 仅 e2e 用例（只跑不改） | 确认 6/6 全绿 |

## 主代理自办（不派子代理）

- 归因补正四处出处（报告 N-6/P2-10、交接卡 S12、`Plugins/Sems/TODO.md`、pilot `05-evidence.md`）。
- `GitStatusService.cs` 的 git-error 分支脱敏（S10 点名、无权改）。
- `SpecPanel.vue:91` 反查按钮补 `native-type="submit"`（S5 实测的真缺陷，一行）。
- 根 `TODO.md` 登记本轮新查出的 13 条待决项 + 15 张卡状态收口。
- pilot 工件链 00–07、四道机械门禁、提交与推送。

## 风险与应对

| 风险 | 应对 |
|---|---|
| 并发会话构建锁（MSB3027/MSB3021/MSB3231） | 等待重试；不杀他人进程；必要时改用未被占用的输出配置 |
| `dotnet test` 沙箱阻断 | 后端用例「写了但未执行」如实标注 + 给 CI 命令；用隔离探针直调 `[Fact]` 方法体取真实读数 |
| 宿主起不来（Wave1-2 期间真实存在） | 先做不依赖运行时的卡；运行时依赖的卡（S5/S6/S7/S3A）排在 S1 修好之后 |
| `edit` 工具改写整文件为 LF 且去 BOM | 写回后统一用 PowerShell 归一（CRLF + 相应 BOM）并复验 |
| `dev-stack.ps1` 会强杀状态文件里的**别人** PID | 子代理一律按同一套隔离契约自起实例（独立端口/数据根），teardown 只杀本次 PID |
| 门禁脚本行为变更属公共契约 | 在 05-evidence / 07-final-report 写明影响面 + 通知对象 + ADR 需求 |
