---
task_id: 2026-12-13-sems-handoff-remediation
feature: none                # 本批是缺陷修复批，不新增 docs/02-features 编号功能文档，故置 none 并跳过回写匹配
risk: { level: L2, triggers: ["Plugins/Sems/**", "ForgeSelf.Api/Plugins/Dev/**", "ForgeSelf.Web/src/utils/**", "ForgeSelf.Web/src/styles/**", "ForgeSelf.Web/e2e/**", "scripts/**", "Plugins/AgentHub/**"], raised_by_agent: true }
gate1: { mode: auto, at: 2026-12-13T09:30, ref: "用户指令「派子代理解决，逐个解决，先从简单到难」" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: 2026-12-13T12:10, ref: "用户明示「赶紧全部收尾搞完」" }
expected_files:
  - .agents/skills/design-system-verify/SKILL.md
  - .agents/skills/e2e-testing/SKILL.md
  - .agents/skills/plugin-compliance-audit/SKILL.md
  - .agents/skills/plugin-development/SKILL.md
  - .agents/skills/plugin-feature-review/SKILL.md
  - .agents/skills/plugin-frontend-scaffold/scripts/scaffold-plugin-frontend.ps1
  - .agents/skills/plugin-frontend-scaffold/SKILL.md
  - docs/02-features/036-design-system.md
  - docs/04-standards/agent-workflow/b-engineering-daily.md
  - docs/04-standards/agent-workflow/b-engineering-platform.md
  - docs/05-guides/plugin-frontend-development.md
  - docs/05-guides/plugin-hot-reload-limitations.md
  - docs/ai/pilot/2026-12-11-sems-gitstatus-maxdepth-fold/05-evidence.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/00-repository-understanding.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/01-intent.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/02-spec.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/03-plan.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/04-task.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/05-evidence.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/06-review.md
  - docs/ai/pilot/2026-12-13-sems-handoff-remediation/07-final-report.md
  - docs/feature-map/clock-badge.md
  - docs/feature-map/memory-system.md
  - ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs
  - ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs
  - ForgeSelf.Web/e2e/helpers/db-write-lock.ts
  - ForgeSelf.Web/e2e/helpers/mcp-rpc.ts
  - ForgeSelf.Web/e2e/helpers/sems.ts
  - ForgeSelf.Web/e2e/plugins/sems/git-branches.spec.ts
  - ForgeSelf.Web/e2e/plugins/sems/sems.spec.ts
  - ForgeSelf.Web/src/shared/agent-assistant/__tests__/loadAgentAssistant.style.test.ts
  - ForgeSelf.Web/src/shared/agent-assistant/loadAgentAssistant.ts
  - ForgeSelf.Web/src/styles/themes/workshop-forge.contrast.test.ts
  - ForgeSelf.Web/src/utils/__tests__/pluginViewLoader.cascade.test.ts
  - ForgeSelf.Web/src/utils/pluginViewLoader.ts
  - Plugins/AgentHub/AgentHub.csproj
  - Plugins/DbAdmin/docs/README.md
  - Plugins/DesignSystem/README.md
  - Plugins/Home/README.md
  - Plugins/Sems.Tests/GitBranchServiceIntegrationTests.cs
  - Plugins/Sems.Tests/GitErrorSanitizerTests.cs
  - Plugins/Sems.Tests/GitRemoteServiceTests.cs
  - Plugins/Sems.Tests/GitStatusParserTests.cs
  - Plugins/Sems.Tests/GitWriteReadDecouplingTests.cs
  - Plugins/Sems/Controllers/ProjectsController.cs
  - Plugins/Sems/docs/04-git-branches-requirements.md
  - Plugins/Sems/docs/05-git-remote-requirements.md
  - Plugins/Sems/docs/review-2026-12-05-handoff.md
  - Plugins/Sems/docs/review-2026-12-05.md
  - Plugins/Sems/docs/ui-design-brief.md
  - Plugins/Sems/Services/GitBranchService.cs
  - Plugins/Sems/Services/GitErrorSanitizer.cs
  - Plugins/Sems/Services/GitRemoteService.cs
  - Plugins/Sems/Services/GitStatusService.cs
  - Plugins/Sems/Services/ProjectService.cs
  - Plugins/Sems/TODO.md
  - Plugins/Sems/web/src/confirmOps.test.ts
  - Plugins/Sems/web/src/gitApi.sanitize.test.ts
  - Plugins/Sems/web/src/gitApi.ts
  - Plugins/Sems/web/src/http.error.test.ts
  - Plugins/Sems/web/src/http.ts
  - Plugins/Sems/web/src/SpecPanel.vue
  - Plugins/Sems/web/src/workbench/views/GitBranchesView.commit.test.ts
  - Plugins/Sems/web/src/workbench/views/GitBranchesView.race.test.ts
  - Plugins/Sems/web/src/workbench/views/GitBranchesView.refreshFailed.test.ts
  - Plugins/Sems/web/src/workbench/views/GitBranchesView.vue
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.refreshFailed.test.ts
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.tabs.test.ts
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.test.ts
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.vue
  - Plugins/SmartTerminal/docs/README.md
  - scripts/agent-trust/baseline.json
  - scripts/agent-trust/persistence-writers.json
  - scripts/check-agent-trust.cjs
  - scripts/check-plugin-bin-size.ps1
  - scripts/check-plugin-style-tokens.mjs
  - scripts/check-style-tokens.mjs
  - scripts/classify-risk.ps1
  - scripts/dev-stack.ps1
  - scripts/publish-plugin-full.ps1
  - scripts/release/publish-host.ps1
  - scripts/style-token-baseline.json
rollback: "git revert <commit>"
writeback: { feature_doc: none, reason: "缺陷修复批，不新增功能文档；结论回写 Plugins/Sems/docs/review-2026-12-05.md、Plugins/Sems/docs/review-2026-12-05-handoff.md、Plugins/Sems/TODO.md 与根 TODO.md" }
---

# Agent Task

> 本批任务：把《Sems 功能交付审查第三轮》的 15 张交接卡（`Plugins/Sems/docs/review-2026-12-05-handoff.md` 的 S1–S15）逐张落地。
> AC 见 `02-spec.md`（AC1–AC15），逐条证据见 `05-evidence.md`。

## 卡与落点

| 卡 | 优先级 | 落点 | 状态 |
|---|---|---|---|
| S1 宿主启动挂起 | P0 | `ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs` + `scripts/check-plugin-bin-size.ps1` | 已完成（AC1/AC14） |
| S2 csproj MSBuild 条件缺陷 | P0 | `Plugins/AgentHub/AgentHub.csproj` | 已完成（AC2） |
| S3 产物 `:root` 污染 | P0 | 加载层 `pluginViewLoader.ts` + 守卫 `check-plugin-style-tokens.mjs`（**产物层治本留用户**） | 加载层+守卫已完成（AC3/AC4） |
| S4 写成功却报失败 | P0 | `GitBranchService.cs` / `GitRemoteService.cs` + `http.ts` / `gitApi.ts` / 两视图 | 已完成（AC5/AC8b） |
| S5 e2e 整体失效 | P0 | `ForgeSelf.Web/e2e/plugins/sems/**` + `SpecPanel.vue` | 已完成（AC6） |
| S6 对比度 + spinner | P0 | `GitBranchesView.vue` / `ProjectGitView.vue` | 已完成（AC7） |
| S7 竞态与状态闸 | P1 | `GitBranchesView.vue` / `web/src/http.ts` | 已完成（AC8） |
| S8 后端健壮性 | P1 | `GitBranchService.cs` / `ProjectService.cs` | 已完成（AC5） |
| S9 MCP 默认无鉴权 | P1 | **留用户拍板**（只交思路） | 未实施 |
| S10 stderr 脱敏 | P1 | 新 `GitErrorSanitizer.cs` + 三个 Service + `gitApi.ts` | 已完成（AC9） |
| S11 测试覆盖缺口 | P1 | `GitStatusParserTests.cs` / `SemsControllerTests.cs` / 新 `*.test.ts` | 已完成（AC10） |
| S12 文档回填 + 归因修正 | P2 | 三份 Sems 文档 + `GitStatusService.cs` 注释 | 已完成（AC11） |
| S13 前端布局与可访问性 | P2 | `GitBranchesView.vue` / `ProjectGitView.vue` | 已完成（AC12） |
| S14 仓库级零散 | P2 | `scripts/*` + `docs/feature-map/*` + 构建文档通道同步 | 已完成（AC13） |
| S15 宿主 token 守卫盲区 | P2 | `workshop-forge.contrast.test.ts` | 已完成（AC4） |

## Allowed / Forbidden 边界

**Allowed（本批允许做）**

- 修 Sems 插件自身的功能缺陷、错误契约、交互与可访问性。
- 修宿主 **dev-only** 装载路径（`ForgeSelf.Api/Plugins/Dev/**`）与插件样式**注入顺序**（不涉及公共契约字段）。
- 新增**门禁脚本**（不改既有门禁的判定语义，除非有明确归属理由）。
- 改插件构建链的 staging 位置（dev 不带 / 发布带，装不上即 fail closed）。
- 在 `Plugins/Sems/docs/**` 与 pilot 证据里**补正**已证伪的结论（保留原文痕迹）。
- S14 构建通道文档同步（含 `docs/02-features/036-design-system.md` 第 379 行构建命令替换，不改功能语义）。

**Forbidden（本批明令不做）**

- 不改 `AGENTS.md`（五段工作契约 ⇒ 需 ADR）、不改 `DESIGN.md`（口径有歧义 ⇒ 需用户拍板）。
- 不新增 `docs/02-features/**` 功能文档、不修改功能规格语义（`feature: none`）。
- 不实现 S3-B 产物层治本、不实现 S9 宿主级鉴权策略变更。
- 不改 `plugin.json` 冻结字段（`Id / EntryAssembly / EntryType / Permissions / frontend.entry`）。
- 不停/启/杀用户运行中的宿主实例（`:51888`）、不删库/删目录、不删用户 `node_modules`。
- 不擅自改宿主 HTTP API 形状（新增端点需另立卡 + ADR）。

## 红线

不动用户运行中的宿主实例（`:51888`）；不删库/删目录；不删用户 `node_modules`；密钥不入库；PowerShell 一律 `pwsh`；取读数看日志正文不看 exit code；不擅自改 `AGENTS.md` / `DESIGN.md`（需 ADR 或用户拍板）。
