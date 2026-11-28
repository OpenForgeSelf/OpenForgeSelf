# Specification

> 阶段：Stage 2｜从真实 Repository Understanding 与 Intent 推导。
> Task ID：2026-11-27-aiagent-session-persist

## Functional Requirements

- **FR1 会话持久化**：facade 会话的**全部细化维度**写入 AIAgent 插件库新增的 2 张表，facade 实例重建后能加载。维度清单：身份/归属（id/title/mode/status/pluginId/surfaceKey/surface/agentId/modelId/archived/deleted）、嵌入上下文（Context）、消息现场（Messages）、当前执行（CurrentRun 含 Plan/Approvals/ToolSteps/StuckReason/AllowedActions）、工作区现场（Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets）、事件流（Seq/Type/RunId/Ts/Payload）。可查询维度提为独立列 + 索引，其余按延展袋 JSON 列存，见 `## Data Model`。
- **FR2 列表恢复**：`GET /api/agent/sessions?pluginId=&surfaceKey=` 在重启后仍返回历史会话（按 `UpdatedAt` 倒序）。
- **FR3 路由写回**：整页 `/ai-agent` 中新建会话成功 → `router.replace` 把 `id=<sessionId>` 写进 query（保留其它 query）；切换会话同步；活动会话清空时移除 id。
- **FR4 深链恢复**：`/ai-agent?id=<id>` 打开 → 先 `getSession(id)` 恢复标题/模式/消息/工作区，再用 SSE `after=0` 回放事件，最后合并待审批；不再只调 `openToolApprovals`。
- **FR5 错误可见**：id 不存在/无权限/加载失败 → 显示错误原文，不静默新建会话。
- **FR6 运行时中断收敛**：重启恢复时若原状态是 busy（running/planning/awaiting_plan/awaiting_approval/stuck），落为 `stuck` 并在界面显示「宿主重启，执行已中断」；不伪造继续运行。

## Data Model（表结构 · 新增 2 表）

> 设计原则：**在重构前基础上做加法**。旧表 `AIChatMessage` / `AIChatSession` 一行不改，新表以 `SessionId` 与它们逻辑关联；不引入物理外键（跨库 + XCode 生成物风格），由服务层保证一致性。

### 关联矩阵

| 表 | 库 | 职责 | 关联键 | 本次 |
|---|---|---|---|---|
| `AIChatMessage` | AIAgent | user/assistant 消息只读投影（旧页 / 聊天记录） | `SessionId` | 零改动 |
| `AIChatSession` | AIAgent | 归档软标记（旧 `/api/ai-agent/chat/*`） | `SessionId` | 零改动 |
| `SessionEvent` | 宿主 ForgeSelf | 模型可见消息事件真源（`ISessionStore`） | `SessionId` | 零改动，仅跨库逻辑关联 |
| **`AgentSession`** | AIAgent | **新**：细化 Agent 会话主表（一会话一行） | `SessionId` | **新增** |
| **`AgentSessionEvent`** | AIAgent | **新**：会话现场事件流（一事件一行） | `SessionId` | **新增** |

### `AgentSession`（主表）

| 列 | 类型 | 说明 |
|---|---|---|
| `Id` | Int64 Identity PK | 自增主键 |
| `SessionId` | String(64) Unique | **关联键**；= `AIChatMessage.SessionId` / `AIChatSession.SessionId` / `SessionEvent.SessionId` |
| `Title` / `Mode` / `Status` | String | 标题、模式(open/planned)、状态(idle/running/planning/awaiting_plan/awaiting_approval/stuck/completed/cancelled) |
| `PluginId` / `SurfaceKey` / `Surface` | String | 归属插件、嵌入面、形态(page/panel)；**列表隔离维度** |
| `AgentId` / `ModelId` | String | 选中的 Agent / 对话模型 |
| `Archived` / `Deleted` | Boolean | 归档、软删（与内存 `s.Deleted` 对齐） |
| `ContextJson` | String(-1) | `AgentEmbedContext`：ProjectId/Cwd/ObjectType/ObjectId/Title/Extras |
| `MessagesJson` | String(-1) | `AgentMessageDto[]` 会话现场消息（UI 恢复用） |
| `RunJson` | String(-1) | `RunState` 快照：Plan/Approvals/ToolSteps/ToolScope/ContextSnapshot/Attachments/StuckReason/FailureReason/AllowedActions/Turn/TurnMax/NativeRunId |
| `WorkspaceJson` | String(-1) | Todos/WorkflowSteps/WorkflowId/WorkflowStatus/DesignPreview/DesignCommitted/Memories/Suggestions/Snippets |
| `MessageCount` / `LastEventSeq` | Int32 / Int64 | 列表冗余计数、事件水位（与事件表对账） |
| `CreateTime` / `UpdateTime` | DateTime | 创建/更新时间（列表倒序） |

索引：`IU_AgentSession_SessionId`(Unique) / `IX_AgentSession_PluginId_SurfaceKey_UpdateTime` / `IX_AgentSession_UpdateTime` / `IX_AgentSession_Status`。

### `AgentSessionEvent`（事件表）

| 列 | 类型 | 说明 |
|---|---|---|
| `Id` | Int64 Identity PK | 自增 |
| `SessionId` | String(64) | 关联 `AgentSession.SessionId` |
| `Seq` | Int64 | 会话内单调序号（= `AgentEventDto.Seq`） |
| `Type` | String(64) | `session.status` / `plan.proposed` / `workspace.updated` / `tool.started` / `step.completed` / `approval.required` … |
| `RunId` / `Ts` | String / DateTime | 所属执行实例、事件时间 |
| `PayloadJson` | String(-1) | 事件载荷 JSON |

索引：`IU_AgentSessionEvent_SessionId_Seq`(Unique，保证 seq 不重) / `IX_AgentSessionEvent_SessionId`。

### 维度映射（SessionState → 落点）

| 现场维度 | 落点 |
|---|---|
| 身份/归属/状态/时间 | 主表独立列 |
| `Context` | `ContextJson` |
| `Messages` | `MessagesJson` |
| `CurrentRun`（含 Plan / Approvals / ToolSteps） | `RunJson` |
| `Workspace` / `Todos` / `WorkflowSteps` / `Workflow*` / `Design*` / `Memories` / `Suggestions` / `Snippets` | `WorkspaceJson` |
| `Events` | 事件表每行一条 |
| `Seq` | `LastEventSeq` |

### 读写路径与兼容口径

- **写**：`CreateSession` / `PatchSession` / `DeleteSession` / `Append` / `Publish` 更新内存 `SessionState` 后同步落盘；事件只 append，不整行重写快照。
- **读**：`ListSessions` 查主表索引（不再全表反序列化）；`GetSession` 读主表 + JSON 列重建详情；`ReplayEvents(after)` 命中内存走内存，未命中按 `SessionId + Seq > after` 查事件表并 hydrate。
- **冷恢复**：进程重启后首次访问从主表重建 `SessionState`，busy 状态收敛为 `stuck`；SSE 长轮询仍由内存 `Gate` 驱动，实时性不降。
- **为何不是 1 张宽表**：列表按 `pluginId+surfaceKey+UpdateTime` 过滤排序、SSE 需按 `seq` 增量回放、事件高频 append，全塞一个 JSON 会全表反序列化 + 写放大；且重构目的就是持续细化维度，结构化列 + JSON 延展袋可平滑加列。

## Input

- 浏览器 URL query：`id`（兼容旧 `session`）、`planId`（兼容旧 `runId`）、`layout`。
- REST：`GET/POST /api/agent/sessions`、`GET /api/agent/sessions/{id}`、`GET .../events?after=`。
- 持久化输入：`SessionState` 快照（JSON）。

## Output

- 会话列表 `AgentSessionSummary[]`；会话详情 `AgentSessionDetailDto`（session/messages/currentRun/workspace）；事件流 `AgentEventDto[]`。
- 浏览器地址栏 query 变更（仅整页形态，内嵌面板不写路由）。

## Business Rules

- BR1 隔离不变：列表仍按 `pluginId + surfaceKey` 过滤；跨嵌入面会话不误入整页列表。
- BR2 写入点收敛：仅在 `CreateSession` / `PatchSession` / `DeleteSession` / `Append` / `Publish` 五处落盘（内存更新 + DB 同步）；其余状态变更必经这些入口。事件只 append 到 `AgentSessionEvent`，不回写整行快照。
- BR3 默认构造 `new AgentFacadeService()` 仍为纯内存，测试与既有调用不受影响；生产组合根显式注入 XCode store。
- BR4 深链恢复顺序：列表与目录加载 → `openSession(id)` → 待审批合并；`openToolApprovals` 不再重置已恢复的 thread。
- BR5 路由写回用 `replace` 不用 `push`，避免污染历史与 tab 统计；内嵌 panel 不写路由。

## Boundary Conditions

- 空库/新库：首次访问自动建表，空列表正常显示空态。
- 会话只有创建无消息：按 BR1 仍会出现在自身 surfaceKey 列表（与现状一致）。
- 超大现场：主表 JSON 延展袋单行读写不分页（MVP 上限）；事件表按 `SessionId + Seq > after` 增量查，不整表加载。两者都需在 05-evidence 标注已知限制。
- 并发：同一会话按 `lock(s.Events)` 序列化；`Seq` 由 `(SessionId, Seq)` 唯一索引兜底防重；不同会话互不阻塞。
- 存量内存会话（升级前进程内）不迁移，升级后以 DB 为准；不篡改既有 `AIChatMessage` 投影与 `AIChatSession` 归档标记。

## Error Handling

- store 读/写失败：记日志（XTrace.Warn），**不吞掉用户可见失败**——列表/详情请求返回 500 原因为准；前端展示后端 error 原文。
- 深链 id 不存在：`getSession` 404 → 页面显示「会话不存在或已删除」，附「新建会话」入口；不改写 URL 成新 id。
- 路由写回失败（如只读路由）：不影响会话本身，记 console.debug。

## Compatibility

- 前端 `?session=` / `?runId=` 旧参数继续识别（`agentFocusFromQuery` 已支持）。
- `AgentFacadeController` 全部端点签名与 `AgentSessionSummaryDto` / `AgentSessionDetailDto` 契约不变；新增 store 为可插拔构造参数，不破坏现有 DI。
- 旧 `/api/ai-agent/chat/*`（history / sessions / archive / delete）与 `AIChatMessage` / `AIChatSession` **零改动**；新表按 `SessionId` 与其逻辑关联。
- 不改 `ISessionStore` 共享契约、不动 `SessionEvent` 表（避免跨模块改动）；新表只在 AIAgent 插件库。
- 归档/删除在新主表持有独立标记；旧 `AIChatSession` 保持旧 API 读口径，由服务层单向同步，不构成双真源。

## Non-functional Requirements

- 两张新表均无存量数据迁移；`xcode Model.xml` 二次生成逐字节一致，`Model.xml` 对既有 4 张表零 diff。
- 插件前端产物仍 `index.js` + `style.css`，vue/vue-router external 不变。
- 不引入新 NuGet/npm 依赖。

## Interaction Design（交互设计 · 必写节）

> 用 `ui-ux-design` 技能（CRAP + 五态）编写；本批不新增视觉元素/颜色/间距，仅交互与数据行为变化。

### 交互规格（点什么出现什么）

| 交互点 | 触发 | 结果 | 状态模型 | 反馈 | 空态 | 边界 |
| --- | --- | --- | --- | --- | --- | --- |
| 左侧会话列表 | 进入 `/ai-agent` | 列表从后端拉历史；有历史则按时间倒序显示 | 加载中/有数据/空/错误 | 加载中局部骨架或禁用态；失败显示错误原文 | 「还没有会话。发送第一条消息后会出现在这里。」 | 空列表≠加载失败；两种文案分开 |
| 新建会话 | 点「新会话」或首次发送 | 创建成功 → 地址栏 query 增加 `id=<id>`；左侧列表顶部出现该会话 | idle → running（发送后） | 标题切到新会话；无额外 toast（路由与列表即反馈） | agents/models 空态沿用现状 | 仅整页写路由；panel 不写 |
| 点击历史会话 | 点列表项 | 地址栏 `id` 更新；消息/计划/工具轨迹/工作区按 id 恢复 | 加载中→恢复完成/失败 | 加载中主区局部 loading；失败保留错误原文 | 会话无消息时显示「该会话还没有消息」 | 重复点同一 id 不重复拉详情 |
| 带 `?id=` 打开 | 浏览器直接访问/刷新 | 按 id 恢复现场，不新建会话 | 加载中/正常/不存在/无权限 | 不存在显示专属错误 + 新建入口 | 同上 | `?session=` 兼容；`id` 优先 |
| 宿主重启后打开 | 升级/重启后点菜单进入 | 列表仍含历史；点开可恢复文本与工作区摘要；执行中会话显示「已中断」 | stuck（收敛） | 状态徽标「已卡住」；无假运行 | 无历史仍走空态文案 | 不伪造续跑 |

### 视觉规格（目标态）

- 本批**不触及**任何颜色、字号、间距、对齐线；沿用 `assistant.css` 与宿主 `--el-*` token。
- 主题矩阵：无新增表面；空态/错误态沿用现有 `.aa-error` / `AgentEmptyState` 表面，亮/暗两态沿用既有 token，不新增硬编码。
- 来源教义：既有会话列表与错误条已上线；本批只改其数据源与路由，不做视觉重做。

### 交互验收标准（并入 AC）

- AC-I1 新建后 `window.location.search` 含 `id=<返回id>`；列表第一条同 id。
- AC-I2 刷新或重启后带 id 直达，主区出现该会话的用户消息与助手轨迹，`title` 不是「新会话」。
- AC-I3 深链 id 不存在时页面显示错误原文且 `activeId` 不等于任何新建会话 id。
- AC-I4 列表空态与错误态文案不同；加载中不得先渲染空态。
- AC-I5 内嵌 panel 形态下不写 URL。

### 走查符合性（DoD 绑定）

- 按 `ui-ux-design` 走查清单逐项核对；本批无视觉改动，重点验证交互规格 5 行与五态中的加载/空/错误/正常，截图存 `ForgeSelf.Web/screenshots/dev/ai-agent/`。
- 亮/暗两态各截一张，确认错误原文在两态可读（沿用现有 token，仍实测）。

## Acceptance Criteria

- AC1 `ListSessions_重启后仍返回会话`：同一 store 的两个 facade 实例，第二个能列出第一个创建的会话（红灯→绿灯）。
- AC2 `GetSession_重启后恢复消息与事件`：详情含原消息与事件序列；busy 状态收敛为 stuck。
- AC3 默认 `new AgentFacadeService()` 无 DB 写入（现有测试零改动仍绿）。
- AC4 `agentRouteQuery` 保留原有 query、覆盖 id、可移除 id（纯函数单测）。
- AC5 `AgentAssistant.vue` 带 `initialSession` 时调用 `openSession`，不再只调 `openToolApprovals`。
- AC6 冒烟 e2e：新建 → URL 带 id → 刷新恢复 → 截图。
- AC7 `Plugins/AIAgent.Tests` 与 `Plugins/AIAgent/web` 构建、宿主 `pnpm run check` + `vue-tsc -b` 全绿。
- AC8 PC-052 逃逸分析 + G2 守卫 + case 归档完成。

## Unknown

| 不确定点 | 影响 | 处理方式 |
| --- | --- | --- |
| 宿主运行实例升级后 AIAgent.db 是否随数据根保留 | 跨升级历史是否有效 | 查 `XCodeConfig.PluginDbs` 与发布布局；走查时实证；不擅自改数据根 |
| 两张新增表是否触发 pre-commit 结构守卫 | 提交门禁 | 闸门1 明示批准新增表；跑 `dotnet test` 相关守卫 |
| 现有 `ai-agent.spec.ts` 陈旧断言（TODO P2） | 冒烟 e2e 可能整体红 | 本任务把它重写为 1 条冒烟（plugin-development 铁律24），不算顺手修其它 spec |
