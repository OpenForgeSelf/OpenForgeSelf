# Plan

> 阶段：Stage 3｜具体到真实文件路径。
> Task ID：2026-11-27-aiagent-session-persist
> 闸门1 待批：**新增 2 张插件表**（`AgentSession` + `AgentSessionEvent`，无存量迁移，按 `SessionId` 关联既有 `AIChatMessage`/`AIChatSession`）+ 前端路由/深链改造 + PC-052 守卫升级。
> 2026-11-27 15:08 方案升级：由「1 张宽表塞整个 SessionState JSON」改为「主表结构化列 + JSON 延展袋 + 独立事件表」，详见 §G1 与 §Plan 偏差记录。所有命令均从仓库根执行。

## Files To Change

- file: `Plugins/AIAgent/Data/Model.xml`
  reason: **仅新增** `AgentSession` / `AgentSessionEvent` 两张表（§G1），ConnName=AIAgent；对既有 4 张表零 diff。列/索引唯一真源。
- file: `Plugins/AIAgent/Data/Entities/AgentSession.cs` / `AgentSessionEvent.cs` / `Plugins/AIAgent/Data/AIAgent.htm`
  reason: `cd Plugins/AIAgent/Data && xcode Model.xml` 生成/更新，**禁手改生成物**；先对未改动 Model.xml 跑一次比对逐字节一致，加表后再跑一次复核。
- file: `Plugins/AIAgent/Data/Entities/AgentSession.Biz.cs` / `AgentSessionEvent.Biz.cs`（新增）
  reason: 业务方法：`FindBySessionId` / `QueryBySurface(pluginId, surfaceKey)` / `UpsertSnapshot` / `MarkDeleted`；事件表 `AppendBatch` / `ReplayAfter(sessionId, after)`；`Valid` 校验 `SessionId` 非空。
- file: `Plugins/AIAgent/Models/AgentFacadeSnapshot.cs`（新增）
  reason: 可序列化快照 DTO：把私有 `SessionState` / `RunState` 投影为 `ContextJson` / `MessagesJson` / `RunJson` / `WorkspaceJson` 四袋，含版本号 `SchemaVersion` 便于后续演进。
- file: `Plugins/AIAgent/Services/IAgentFacadeSessionStore.cs`（新增）
  reason: 可插拔接缝：`LoadAll()` / `Load(id)` / `SaveSnapshot(dto)` / `AppendEvent(ev)` / `ReplayAfter(id, after)` / `Delete(id)`；生产 XCode 实现与测试内存假实现共用。
- file: `Plugins/AIAgent/Services/XCodeAgentFacadeSessionStore.cs`（新增）
  reason: XCode 实体实现；写失败记 `XTrace.Warn`，不静默吞请求错误；事件写入按 `Seq` 唯一索引兜底。
- file: `Plugins/AIAgent/Services/AgentFacadeService.cs`
  reason: ① 构造可选注入 store（默认 null=纯内存，保持既有测试）② `EnsureLoaded()` 冷恢复 + hydrate ③ `ListSessions` 查主表索引 ④ `GetSession` 读主表+JSON 袋 ⑤ `ReplayEvents` 内存 miss 时按 seq 查事件表 ⑥ 五个写入点落盘 ⑦ busy 状态重启收敛为 stuck。
- file: `Plugins/AIAgent/AIAgentPlugin.cs`
  reason: 组合根显式 `new XCodeAgentFacadeSessionStore()` 注入 facade（PC-040 命名实参风格）；`XCodeConfig.EnsureTablesCreated()` 已反射全实体自动建表，不额外加建表逻辑。
- file: `Plugins/AIAgent.Tests/AgentFacadePersistenceTests.cs`（新增）
  reason: 红灯→绿灯：跨实例列表/详情/事件回放恢复、维度不丢（Plan/Approvals/Todos/Workspace）、busy 收敛、默认构造不写库、`Seq` 防重。
- file: `Plugins/AIAgent/web/src/assistant/session.logic.ts` + `session.logic.test.ts`
  reason: 新增纯函数 `agentRouteQuery(current, id)`；补 query 合成/移除/id 优先测试（PC-052 G2 载体）。
- file: `Plugins/AIAgent/web/src/assistant/useAgentSession.ts`
  reason: 新增 `onActiveIdChange` 回调并覆盖 newSession/openSession；`openToolApprovals(sessionId, {merge:true})` 不再重置 thread；补加载/错误状态。
- file: `Plugins/AIAgent/web/src/assistant/AgentAssistant.vue`
  reason: `initialSession` 改走 `openSession` → `openToolApprovals(merge)`；向上传 `activeSessionChange`。
- file: `Plugins/AIAgent/web/src/assistant/AgentAssistantPage.vue`
  reason: 用 `router.replace({query: agentRouteQuery(route.query, id)})` 写回 URL；监听 query.id 变化做深链恢复。
- file: `Plugins/AIAgent/docs/ui-design-brief.md`
  reason: 补会话列表/路由/深链的交互行为（面向设计师，不写数字）。
- file: `ForgeSelf.Web/e2e/plugins/ai-agent/ai-agent.spec.ts`
  reason: 陈旧断言重写为 plugin-development 铁律24 的 1 条冒烟：新建 → URL 带 id → 刷新恢复 → 截图。
- file: `docs/11-troubleshooting/cases/2026-11-27-aiagent-session-not-persisted.md` + `docs/11-troubleshooting/problem-classes/PC-052-...md` + 两处 README/index
  reason: PC-052 二次复发归档 + 逃逸分析 + G2 守卫登记。
- file: `docs/ai/pilot/2026-11-27-aiagent-session-persist/`（00-07）
  reason: AI-Native 工件链。

## §G1 表结构（加到 `Model.xml` 的 `<Tables>` 末尾；风格与既有表一致）

> 设计依据见 `02-spec.md ## Data Model`。可查询维度提列 + 索引，演进维度走 JSON 延展袋，事件独立成表支持 `after=seq` 增量回放。

```xml
<Table Name="AgentSession" Description="Agent 会话（细化维度主表；与 AIChatMessage/AIChatSession 按 SessionId 对应）">
  <Columns>
    <Column Name="Id" DataType="Int64" Identity="True" PrimaryKey="True" Description="会话记录ID" />
    <Column Name="SessionId" DataType="String" Length="64" Master="True" Nullable="False" Description="会话ID（关联 AIChatMessage.SessionId / AIChatSession.SessionId / AgentSessionEvent.SessionId）" />
    <Column Name="Title" DataType="String" Length="200" Description="会话标题" />
    <Column Name="Mode" DataType="String" Length="20" Description="模式（open/planned）" />
    <Column Name="Status" DataType="String" Length="32" Description="状态（idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled）" />
    <Column Name="PluginId" DataType="String" Length="64" Nullable="False" Description="归属插件ID（列表隔离维度）" />
    <Column Name="SurfaceKey" DataType="String" Length="64" Nullable="False" Description="嵌入面（列表隔离维度，default）" />
    <Column Name="Surface" DataType="String" Length="32" Description="形态（page/panel）" />
    <Column Name="AgentId" DataType="String" Length="64" Description="选中的 Agent" />
    <Column Name="ModelId" DataType="String" Length="64" Description="选中的对话模型" />
    <Column Name="Archived" DataType="Boolean" DefaultValue="0" Description="已归档" />
    <Column Name="Deleted" DataType="Boolean" DefaultValue="0" Description="已软删" />
    <Column Name="ContextJson" DataType="String" Length="-1" Description="嵌入上下文（AgentEmbedContext：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras）" />
    <Column Name="MessagesJson" DataType="String" Length="-1" Description="会话现场消息（AgentMessageDto 数组；UI 恢复用）" />
    <Column Name="RunJson" DataType="String" Length="-1" Description="当前执行快照（RunState：Plan/Approvals/ToolSteps/StuckReason/AllowedActions 等）" />
    <Column Name="WorkspaceJson" DataType="String" Length="-1" Description="工作区现场（Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets）" />
    <Column Name="MessageCount" DataType="Int32" DefaultValue="0" Description="消息条数（列表展示冗余）" />
    <Column Name="LastEventSeq" DataType="Int64" DefaultValue="0" Description="事件水位（与 AgentSessionEvent.Seq 对账）" />
    <Column Name="CreateTime" DataType="DateTime" Description="创建时间" />
    <Column Name="UpdateTime" DataType="DateTime" Description="更新时间" />
  </Columns>
  <Indexes>
    <Index Columns="SessionId" Unique="True" />
    <Index Columns="PluginId,SurfaceKey,UpdateTime" />
    <Index Columns="UpdateTime" />
    <Index Columns="Status" />
  </Indexes>
</Table>
<Table Name="AgentSessionEvent" Description="Agent 会话事件流（SSE after=seq 增量回放与现场重建）">
  <Columns>
    <Column Name="Id" DataType="Int64" Identity="True" PrimaryKey="True" Description="事件记录ID" />
    <Column Name="SessionId" DataType="String" Length="64" Master="True" Nullable="False" Description="会话ID" />
    <Column Name="Seq" DataType="Int64" Nullable="False" Description="会话内单调序号（= AgentEventDto.Seq）" />
    <Column Name="Type" DataType="String" Length="64" Nullable="False" Description="事件类型（session.status/plan.proposed/workspace.updated 等）" />
    <Column Name="RunId" DataType="String" Length="64" Description="所属执行实例" />
    <Column Name="Ts" DataType="DateTime" Description="事件时间" />
    <Column Name="PayloadJson" DataType="String" Length="-1" Description="事件载荷 JSON" />
  </Columns>
  <Indexes>
    <Index Columns="SessionId,Seq" Unique="True" />
    <Index Columns="SessionId" />
  </Indexes>
</Table>
```

**关联口径**：`AgentSession.SessionId` 与 `AIChatMessage.SessionId`、`AIChatSession.SessionId`、宿主库 `SessionEvent.SessionId` 逻辑关联（不建物理外键，跨库 + 生成物风格）；`AgentSessionEvent.SessionId` 关联主表。旧表零改动、旧 API 零改动。

## Implementation Steps

1. **红灯先写**：`AgentFacadePersistenceTests` 4 条（跨实例列表/详情/事件回放/维度不丢）+ 前端 `agentRouteQuery` 行为测试；实跑记录失败输出进 05-evidence。
2. **数据层**：对未改动 `Model.xml` 先跑一次 `xcode Model.xml` 确认生成物逐字节一致 → 按 §G1 加 2 表 → 再生成 → 二次比对零漂移 + `BindColumn` 集合不漂移 → 写两份 `.Biz.cs`。
3. **持久化接缝**：加快照 DTO + `IAgentFacadeSessionStore` + XCode 实现；`AgentFacadeService` 加可选 store、`EnsureLoaded` 冷恢复、五写入点落盘、`ReplayEvents` 按 seq 回查、busy 收敛。
4. **组合根**：`AIAgentPlugin` 显式注入 store；跑 `dotnet build` 与插件测试确认红灯转绿。
5. **前端**：`agentRouteQuery` → `useAgentSession` 回调与 merge → `AgentAssistant` 深链顺序 → `AgentAssistantPage` router.replace；跑 vitest + 插件 build。
6. **文档/守卫**：ui-design-brief、PC-052 case/PC、e2e 冒烟；跑 `pnpm run check`、`vue-tsc -b`、冒烟 e2e。
7. **走查**：`pwsh scripts/dev-stack.ps1` 起源码前后端，按 AC-I1~I5 + ui-ux-design 清单验收 + 截图读图；通过后按用户授权才发布（本批不自动操作宿主）。

## Test Plan

1. **P1 红灯**：`dotnet test Plugins/AIAgent.Tests --filter AgentFacadePersistenceTests` 在 Step1 必红（无 store 构造）。
2. **P1 转绿**：同命令在 Step4 全绿；原 `AgentFacadeTests` 全绿（默认内存隔离）。
3. **维度不丢守卫**：构造含 Plan/Approvals/Todos/WorkflowSteps/DesignPreview/Memories/ToolSteps 的会话 → 重建实例 → 逐字段断言一致；事件按 `after=N` 增量回放条数与 Seq 连续。
4. **G2 守卫**：`session.logic.test.ts` 新增 4 条（id 优先、保留 query、移除 id、panel 不走路由的纯函数口径）；PC-052 台账登记为 G2；`scripts/check-problem-classes.ps1` 绿。
5. **e2e 冒烟**：一条主链路（新建 → URL id → 刷新恢复 → 截图）。
6. **同类扫查**：扫 `Plugins/*/web/src/**` 中 `useRoute().query` 但只置状态不加载实体的面；命中同根因纳入本批，异根因记 TODO。

## Verification

### Build

```bash
dotnet build Plugins/AIAgent/AIAgent.csproj
pwsh -NoProfile -File scripts/build-plugin-web.ps1 -Plugin AIAgent
```

### Unit Test

```bash
dotnet test Plugins/AIAgent.Tests
cd Plugins/AIAgent/web && npx vitest run
```

### Integration Test

```bash
# 无独立集成测试工程；用组合根守卫代偿：
dotnet test ForgeSelf.Api.Tests --filter "AIAgentPluginCompositionTests"
```

### E2E

```bash
cd ForgeSelf.Web && node node_modules/@playwright/test/cli.js test --config=playwright.config.ts e2e/plugins/ai-agent/ai-agent.spec.ts --output=.temp/e2e-out-aiagent-session
```

### Other Checks

```bash
pwsh -NoProfile -File scripts/check-problem-classes.ps1
cd ForgeSelf.Web && pnpm run check && npx vue-tsc -b
cd Plugins/AIAgent/Data && xcode Model.xml
```

## Plan 偏差记录

| 时间 | 偏差点 | 原 Plan | 修正后 |
| --- | --- | --- | --- |
| 2026-11-27 15:08 | 表结构 | 1 张 `AgentFacadeSession`（`Id` String PK + `PayloadJson` 整包快照 + `UpdatedAt` + `Deleted`） | 2 张表：`AgentSession`（结构化列 + 4 个 JSON 延展袋）+ `AgentSessionEvent`（Seq 增量事件流）。原因：用户要求「记录细化 agent 会话维度」并按 `SessionId` 关联既有表；整包 JSON 无法支撑列表按 `pluginId+surfaceKey+UpdateTime` 索引查询、SSE `after=seq` 增量回放，且高频事件 append 会造成整行写放大。维度映射见 `02-spec.md ## Data Model`。 |
