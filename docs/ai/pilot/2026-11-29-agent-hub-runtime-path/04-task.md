---
task_id: agent-hub-runtime-path
task_kind: defect
feature: "032"
risk: { level: L2, triggers: ["Plugins/AgentHub/**", "ForgeSelf.Api.Tests/Plugins/AgentHub/**", "ForgeSelf.Web/e2e/plugins/agent-hub/**"], raised_by_agent: false }
gate1: approved
gate2: pending
gate3: pending
expected_files:
  - Plugins/AgentHub/web/src/runtimePresent.ts
  - Plugins/AgentHub/web/src/AgentHubView.vue
  - Plugins/AgentHub/Services/DelegationRuntime.cs
  - Plugins/AgentHub/Services/OarTransport.cs
  - Plugins/AgentHub/Services/AgentHubRuntimeProvider.cs
  - Plugins/AgentHub/docs/ui-design-brief.md
  - Plugins/AgentHub/Services/AgentJsonPayloadTruncation.cs
  - Plugins/AgentHub/Services/AgentRegistry.cs
  - Plugins/AgentHub/Services/AgentRuntimeEventStore.cs
  - Plugins/AgentHub/Services/OarWorkerClient.cs
  - Plugins/AgentHub/Controllers/AgentHubSessionsController.cs
  - Plugins/AgentHub/Controllers/AgentHubTasksController.cs
  - Plugins/AgentHub/Models/AgentEvent.cs
  - Plugins/AgentHub/RuntimeWorker/package.json
  - Plugins/AgentHub/RuntimeWorker/tsconfig.json
  - Plugins/AgentHub/RuntimeWorker/src/handlers.ts
  - Plugins/AgentHub/RuntimeWorker/src/stdio.ts
  - Plugins/AgentHub/RuntimeWorker/src/stdio.test.ts
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubDelegationRuntimeTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRegistryTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRuntimeEventStoreTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRuntimeProviderTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubTransportRoutingTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs
rollback: git 中逐文件恢复本任务改动；不触碰用户运行进程
writeback:
  - Plugins/AgentHub/docs/ui-design-brief.md
  - docs/02-features/032-agent-hub.md
  - docs/feature-map/agent-hub.md
---

# 04 Task

## Objective
修复 Agent 中枢本机 Agent 主路径 13 项缺陷，并保证显式模型选择真实进入会话。

## Scope / Allowed
- AgentHub 插件前后端、对应测试、功能与设计文档。
- 同一 RuntimeId 的安装探测、默认 OAR 口与委派一致性修复。
- 可读事件投影和关闭态控制。

## Forbidden
- 提交/推送/打 tag。
- 停止、启动、杀死宿主。
- 安装或删除真实 Agent。
- 新增 Copilot CLI 假卡片。
- 改实体列、放宽门禁、伪造浏览器或测试证据。

## Acceptance Criteria
- 用户 13 项逐条满足并留证据。
- 模型从卡片到 Worker 会话一致。
- 委派候选与卡片安装态一致。
- 默认可读、原文可展开、关闭态不可操作。
- 真源文档同步。

## Expected Files
见 front-matter；测试与问题类归档文件按实际需要增加。

## Verification Commands
- `pnpm run test`（AgentHub web）
- `pnpm run build`（AgentHub web）
- `dotnet test ForgeSelf.Api.Tests --filter "FullyQualifiedName~Plugins.AgentHub"`
- `pnpm run check`、`pnpm run test`、`pnpm run design:check`（ForgeSelf.Web）
- AgentHub Playwright 定向冒烟
- `node scripts/check-agent-trust.cjs`
- `pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/check-problem-classes.ps1`

## 闸门记录
闸门1：用户输入1明确列出 13 项修复及收口顺序并要求继续执行，范围与本工件一致，按已批准实施；不扩展其他待办。闸门2、3保持 pending，不提交。
