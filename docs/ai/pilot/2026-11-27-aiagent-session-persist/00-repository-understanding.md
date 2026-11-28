# Repository Understanding

> 阶段：Stage 0（动手写代码之前必须完成）｜规范：docs/04-standards/ai-native-engineering-workflow.md §2
> 原则：所有条目来自真实仓库内容，禁止凭常识推测。
> 工作树：主仓同级 `wt-aiagent-session-persist/`（分支 `feat/aiagent-session-persist` @ e6b1950b；已收编清理）；主仓在途脏文件零接触。

## 项目结构

OpenForgeSelf = .NET 10 ASP.NET Core 宿主 + Vue 3 SPA + `Plugins/<X>` 插件（后端 C# + 自带 `web/` 前端）。解决方案入口 `ForgeSelf.slnx`；宿主 `ForgeSelf.Api/`；测试 `ForgeSelf.Api.Tests/`、`Plugins/AIAgent.Tests/`、`ForgeSelf.Web/`（vitest/Playwright）；本任务域 `Plugins/AIAgent/`。

## 技术栈

| 层 | 技术 | 依据（文件/配置） |
| --- | --- | --- |
| 宿主后端 | .NET 10 + SQLite + NewLife.XCode | `ForgeSelf.Api/ForgeSelf.Api.csproj`、`AGENTS.md` §2.1 |
| 插件后端 | .NET 10 类库 + XCode 实体（`ConnName=AIAgent`） | `Plugins/AIAgent/AIAgent.csproj`、`Data/Model.xml:25` |
| 插件前端 | Vue 3 + Vite lib 模式 + vue-router（external） | `Plugins/AIAgent/web/vite.config.ts` |
| 宿主前端路由 | `/ai-agent` 由 manifest 直接导出 | `ForgeSelf.Web/src/router/dynamicPlugins.ts:82-105` |
| 测试 | xUnit + vitest + Playwright | `Plugins/AIAgent.Tests/AgentFacadeTests.cs`、`Plugins/AIAgent/web/src/assistant/session.logic.test.ts`、`ForgeSelf.Web/e2e/plugins/ai-agent/` |

## 架构特点

- 智能体整页 `AiAgentView = AgentAssistantPage`（`Plugins/AIAgent/web/src/index.ts:14`），读 `route.query` 的 `id`/`session`（`session.logic.ts:428 agentFocusFromQuery`）。
- 会话 API 走 `/api/agent`（`assistant/http.ts:2`），对应 `AgentFacadeService`。
- **根因事实**：`AgentFacadeService._sessions` 是 `ConcurrentDictionary`（`AgentFacadeService.cs:13`），`SessionState.Events` / `Messages` 是进程内 `List`（`:1521-1522`），无落库 → 后端重启/升级后历史会话归零。
- **深链事实**：`AgentAssistant.vue:65-85` 的 `initialSession` 只触发 `openToolApprovals`（`:138-157`，仅置 `activeId`/`title` + 拉待审批），**从不调用 `openSession`**（`:159-201`，后者才拉详情 + SSE `after=0` 回放）。
- **路由事实**：`useAgentSession.ts` 全篇无 router；新建会话只改内部 `activeId`（`:203-228`），URL 不变。
- 已有持久化接缝：`ISessionStore`（`ForgeSelf.Abstractions/ISessionStore.cs`）+ `PersistentSessionStore`（宿主 `SessionEventEntity`），但 facade 事件未写入它；`AIAgentProjectionService` 只把它投影到 `AIChatMessage` 只读视图，**不提供 facade 会话元数据**。
- AIAgent 插件库已在宿主登记：`XCodeConfig.cs:31 ["AIAgent"] = "ai-agent"`；新表须走 `Data/Model.xml` → `xcode Model.xml`，禁止手改生成件。

## 测试方式

- 后端插件单测：`dotnet test Plugins/AIAgent.Tests/AIAgent.Tests.csproj`（现有 `AgentFacadeTests`，`new AgentFacadeService()` 默认无持久化，须保持隔离）。
- 前端单测：`cd Plugins/AIAgent/web && vitest run`（`session.logic.test.ts` 等；本机构建用 `pwsh scripts/build-plugin-web.ps1 -Plugin AIAgent` 出树兜底）。
- 插件冒烟 e2e：`ForgeSelf.Web/e2e/plugins/ai-agent/`（现有 spec 断言陈旧，见 TODO P2；本任务重写为 1 条冒烟）。
- 契约/组合根守卫：`ForgeSelf.Api.Tests/.../AIAgentPluginCompositionTests.cs`。

## 构建命令

```bash
# 后端（工作树根）
dotnet build Plugins/AIAgent/AIAgent.csproj
dotnet test  Plugins/AIAgent.Tests/AIAgent.Tests.csproj
# 实体生成（新增表时）
cd Plugins/AIAgent/Data && xcode Model.xml
# 前端（沙箱兜底，正规脚本）
pwsh scripts/build-plugin-web.ps1 -Plugin AIAgent
# 宿主前端门禁（e2e 类型检查链）
cd ForgeSelf.Web && pnpm run check && npx vue-tsc -b
```

## 主要目录职责

| 目录 | 职责 |
| --- | --- |
| `Plugins/AIAgent/Controllers/AgentFacadeController.cs` | `/api/agent/sessions` REST 入口 |
| `Plugins/AIAgent/Services/AgentFacadeService.cs` | 会话状态机 + 事件序列 + SSE 回放（当前纯内存） |
| `Plugins/AIAgent/Data/Model.xml` + `Entities/` | AIAgent 插件 XCode 实体真源与生成件 |
| `Plugins/AIAgent/web/src/assistant/` | 智能体整页/内嵌面板 UI 与会话编排 |
| `ForgeSelf.Web/e2e/plugins/ai-agent/` | 插件层冒烟 e2e |
| `docs/11-troubleshooting/problem-classes/` | 问题类台账（PC-052 命中深链主题） |

## 代码组织方式

`AgentAssistantPage`（路由壳）→ `AgentAssistant`（布局/编排）→ `useAgentSession`（状态与 API）→ `api.ts` / `sse.ts`；后端 Controller → `IAgentFacadeService` → `AgentFacadeService`。

## 现有工程规范

- AGENTS.md §0 预飞 + §11 AI-Native 九阶段 + 三道闸门；闸门1 未批不得写代码。
- `plugin-development`：插件任务六步闭环（门禁 → 1 冒烟 e2e → 源码走查 → 发布 → 运行实例只读复验 → 文档）；禁停/启/杀用户宿主。
- `problem-class-closure`：缺陷类先红灯、同类扫查、≥G2 守卫、case/PC 归档；PC-052 已命中「深链读的不是当前导出的页面」（`PC-052...md` case 明写「智能体深链打开的是新会话」），本次属**二次复发**，必须逃逸分析 + 守卫升级。
- `ui-ux-design`：插件任务必写交互设计 + 维护 `Plugins/AIAgent/docs/ui-design-brief.md`。
- 代码注释中文；0 自定义 CSS token；不擅自 git 提交。

## 候选低风险任务

1. 前端路由写回 + `?id=` 调用 `openSession`（低风险，纯前端，可单测）。
2. facade 会话可插拔持久化（新增 store 接口 + XCode 实体，默认构造保持内存，测试隔离）。
3. 列表按 `pluginId+surfaceKey` 过滤口径收敛（需产品拍板，不属本任务）。

## 选择该任务的原因

用户拍板 A（持久化真源）：三项诉求同一根因链，必须一起做；采用**可插拔 store + JSON 快照**把持久化面收敛到单次读取/写入，避免改写 1500 行状态机里每一个分支；默认构造保持内存，现有测试零污染。

## 适用问题类

- **PC-052 命中，二次复发**（deep-link 主题）：深链 `?id=` 只置 id、不开会话 → 与 case `2026-11-26-runtime-board-list-not-shown` 同源；必须逃逸分析 + G2 守卫。
- 新增类候选：「运行时会话真源仅存内存，重启后列表为空且深链失效」——归档时新建 PC 或并入 PC-052，闸门1 定性。
