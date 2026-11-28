---
task_id: 2026-11-27-aiagent-session-persist
feature: none
risk: { level: L2, triggers: ["Plugins/AIAgent/Data/Model.xml", "Plugins/AIAgent/Services/AgentFacadeService.cs", "Plugins/AIAgent/web/src/assistant/AgentAssistantPage.vue"], raised_by_agent: false }
gate1: { mode: manual, at: null, ref: "新增 2 张 AIAgent 插件表（AgentSession/AgentSessionEvent，按 SessionId 关联既有表）+ 深链恢复；用户拍板 A + 15:08 增量加表" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - Plugins/AIAgent/Data/Model.xml
  - Plugins/AIAgent/Data/Entities/AgentSession.cs
  - Plugins/AIAgent/Data/Entities/AgentSession.Biz.cs
  - Plugins/AIAgent/Data/Entities/AgentSessionEvent.cs
  - Plugins/AIAgent/Data/Entities/AgentSessionEvent.Biz.cs
  - Plugins/AIAgent/Data/AIAgent.htm
  - Plugins/AIAgent/Models/AgentFacadeSnapshot.cs
  - Plugins/AIAgent/Services/IAgentFacadeSessionStore.cs
  - Plugins/AIAgent/Services/XCodeAgentFacadeSessionStore.cs
  - Plugins/AIAgent/Services/AgentFacadeService.cs
  - Plugins/AIAgent/AIAgentPlugin.cs
  - Plugins/AIAgent.Tests/AgentFacadePersistenceTests.cs
  - Plugins/AIAgent/web/src/assistant/session.logic.ts
  - Plugins/AIAgent/web/src/assistant/session.logic.test.ts
  - Plugins/AIAgent/web/src/assistant/useAgentSession.ts
  - Plugins/AIAgent/web/src/assistant/AgentAssistant.vue
  - Plugins/AIAgent/web/src/assistant/AgentAssistantPage.vue
  - Plugins/AIAgent/docs/ui-design-brief.md
  - ForgeSelf.Web/e2e/plugins/ai-agent/ai-agent.spec.ts
  - docs/11-troubleshooting/cases/2026-11-27-aiagent-session-not-persisted.md
  - docs/11-troubleshooting/problem-classes/PC-052-runtime-board-list-not-the-list-shown.md
  - docs/ai/pilot/2026-11-27-aiagent-session-persist/00-repository-understanding.md
  - docs/ai/pilot/2026-11-27-aiagent-session-persist/01-intent.md
  - docs/ai/pilot/2026-11-27-aiagent-session-persist/02-spec.md
  - docs/ai/pilot/2026-11-27-aiagent-session-persist/03-plan.md
  - docs/ai/pilot/2026-11-27-aiagent-session-persist/04-task.md
rollback: "移除隔离工作树（分支 feat/aiagent-session-persist 保留供回滚）"
writeback: { feature_doc: none, reason: "行为变更写入 Plugins/AIAgent/docs/ui-design-brief.md 与 PC-052 case；无新编号特性" }
---

# Agent Task

> 阶段：Stage 4｜Agent 可直接执行的工作单元。
> 前序：00/01/02/03 齐备；**闸门1 未批不得进入 Implement**。

## Task ID

2026-11-27-aiagent-session-persist

## Objective

会话真源持久化到 AIAgent 插件库新增的 2 张表（记录重构后细化的全部现场维度，按 SessionId 关联既有 `AIChatMessage` / `AIChatSession`）；`/ai-agent` 会话 id 写回路由；带 id 深链完整恢复现场；PC-052 二次复发闭环。

## Scope

### Allowed

- 03-plan 的 Files To Change 全部路径（含新增表与生成件、e2e、case/PC、pilot 工件）。
- **仅新增两张** AIAgent 插件表（`AgentSession` 主表 + `AgentSessionEvent` 事件表），无存量数据迁移；旧表 `AIChatMessage` / `AIChatSession` 与旧 `/api/ai-agent/chat/*` 零改动。
- 不改宿主共享契约 `ISessionStore` 与 `SessionEvent` 表；不改 `AgentFacadeController` 端点签名与 DTO。
- 测试可用内存假 store；禁止指向真实数据根或删除任何数据库文件。

### Forbidden

- 生产环境、用户运行实例（含 `:51888`）、停/启/杀宿主进程。
- 鉴权/权限/支付/安全核心逻辑；宿主前端 token 机制。
- 新增 NuGet/npm 依赖；无关重构；主题/CSS token 改动；git commit/push。
- 手改 `xcode` 生成物（`*.cs` / `AIAgent.htm`）；业务方法只写 `.Biz.cs`。
- 主仓在途脏文件（主题、thread-interleave 等）——只在隔离工作树内操作。

## Acceptance Criteria

- [ ] AC1 持久化跨实例：同 store 两个 facade，第二个 `ListSessions` 返回第一个创建的会话（按 `UpdatedAt` 倒序，仍按 pluginId + surfaceKey 隔离）。
- [ ] AC2 详情恢复：第二个 facade `GetSession` 有消息 + 现场（Plan/Approvals/Todos/Workspace/Design/Memories 逐字段不丢）；busy 状态收敛为 stuck。
- [ ] AC3 事件回放：`ReplayEvents(after=N)` 只返回 Seq > N 的事件，Seq 连续无重（唯一索引兜底）。
- [ ] AC4 默认构造仍纯内存，原 `AgentFacadeTests` 零改动全绿。
- [ ] AC5 路由纯函数：`agentRouteQuery` 保留原 query、覆盖 id、可移除 id，单测绿。
- [ ] AC6 深链：`initialSession` 触发 `openSession`（非只 `openToolApprovals`），`openToolApprovals` 合并不重置。
- [ ] AC7 冒烟 e2e 一条：新建 → URL 带 id → 刷新恢复 → 截图。
- [ ] AC8 门禁全绿：插件后端测试、插件前端 build、宿主 `pnpm run check` + `vue-tsc -b`、`check-problem-classes.ps1`、`xcode Model.xml` 二次生成零漂移。
- [ ] AC9 PC-052 逃逸分析 + G2 守卫 + case/PC 三处索引更新；07 三节齐备。

## Expected Files

见 front-matter `expected_files`（26 项）。

## Verification Commands

```bash
dotnet build Plugins/AIAgent/AIAgent.csproj
dotnet test  Plugins/AIAgent.Tests/AIAgent.Tests.csproj
cd Plugins/AIAgent/web && npx vitest run
pwsh -NoProfile -File scripts/build-plugin-web.ps1 -Plugin AIAgent
cd ForgeSelf.Web && pnpm run check && npx vue-tsc -b
node ForgeSelf.Web/node_modules/@playwright/test/cli.js test --config=ForgeSelf.Web/playwright.config.ts ForgeSelf.Web/e2e/plugins/ai-agent/ai-agent.spec.ts --output=.temp/e2e-out-aiagent-session
pwsh -NoProfile -File scripts/check-problem-classes.ps1
cd Plugins/AIAgent/Data && xcode Model.xml
```
