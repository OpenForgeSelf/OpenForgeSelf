# 00 Repository Understanding

## 项目结构与技术栈依据
- 插件后端：`Plugins/AgentHub/AgentHub.csproj`，ASP.NET Core 插件，实体真源 `Plugins/AgentHub/Data/Model.xml`。
- 插件前端：`Plugins/AgentHub/web/package.json`，Vue 3.5 + Vite 6 + TypeScript，独立 ESM 产物 `web/dist/index.js`。
- Worker：`Plugins/AgentHub/RuntimeWorker/package.json`，Node 24 + `@botiverse/oar`，宿主经 `OarWorkerClient` 走 JSON-RPC。
- 测试：`ForgeSelf.Api.Tests/Plugins/AgentHub` 使用 xUnit；插件前端使用 Vitest；真实宿主冒烟位于 `ForgeSelf.Web/e2e/plugins/agent-hub`。

## 当前主链路
`AgentHubRuntimesController` → `IAgentRuntime.ListAgentsAsync` → `AgentHubRuntimeProvider` → Worker `runtime.list/runtime.installation` → 本机卡片。
委派：`AgentHubView` → `tasks` API → `DelegationRuntime` → `OarTransport` → `OarWorkerClient.OpenSessionAsync` → Worker `session.open/prompt`。
会话：`AgentHubSessionsController` → `AgentSessionManager` + `AgentRuntimeEventStore`。

## 已确认架构特点
- 产品运行时由 OAR 注册表提供，`scripted` 只用于 Worker/协议测试，产品投影必须剔除。
- `AgentHubSession.Model` 已存在并由 `AgentSessionManager.Open` 持久化；`DelegationTask` 没有模型列。
- 公共 `AgentTaskRequest.Model` 已存在；插件内部 `DelegationRequest`、`AgentRunRequest` 尚未贯通。
- Worker `session.open` 已接受 model；`OarWorkerClient.OpenSessionAsync` 也已接受 model；`OarTransport` 两处写死 null。
- 任务事件与 Records 当前直接暴露 `PayloadJson`；OAR 无 text 的事件会被 `AgentEvent.FromText(整段 JSON)` 污染结果。
- 安装态产品真源要求 `kind=available && via=executable`；bundled/not_found/unsupported 不得标已安装。
- `AgentRegistry` 对无 profile 的 runtime 已补自身 RuntimeId 的默认 OAR 口；有 profile 的旧路径仍可能默认 CLI。

## 验证与构建方式
- 插件前端：`pnpm run build`、`pnpm run test`。
- 后端：`dotnet build`；相关 xUnit 过滤集；切面涉及插件后端与共享前端，按快档执行并记录结果。
- 浏览器：读取 `.temp/dev-stack.json` 的当前地址和令牌，进入 `/agent-hub`；不停止、重启任何宿主。

## 目录职责
- `Controllers`：鉴权 API 边界。
- `Services`：运行时探测、委派、会话、Worker 适配。
- `Models`：内部归一化事件与运行请求。
- `web/src`：远程加载的插件界面。
- `docs/ui-design-brief.md`：插件交互设计真源。
- `docs/02-features/032-agent-hub.md`：功能事实真源。

## 选择本任务的原因
用户已提供 13 项浏览器复现缺陷及模型入会话收口要求，影响本机 Agent → 模型 → 委派 → 任务回复 → 会话的唯一主路径，属于高价值且边界明确的插件缺陷修复。
