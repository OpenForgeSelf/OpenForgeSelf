# 00 Repository Understanding — AgentHub 前端改造

## 技术栈（实测）

- 插件前端：Vue 3.5 + Vite 6 + TS，独立预编译产物 `Plugins/AgentHub/web/dist/index.js`，由宿主远程加载；不使用 `<ElXxx>` 组件与 `@/` 别名，样式只用 `--el-*` token。
- 测试：`pnpm run build`（vite build）+ `pnpm run test`（vitest，4 个 spec 49 用例）。
- 宿主与 dev-stack：`scripts/dev-stack.ps1` 单实例整栈，状态取 `.temp/dev-stack.json`（前端 7399 / 后端 7301 本次实例）。

## 相关文件（改造前）

| 文件 | 现状 |
|---|---|
| `Plugins/AgentHub/web/src/AgentHubView.vue` | 三页签拆分前为「本机 Agent / 发起委派 / 任务台 / 会话」；任务台渲染 `AgentHubEventStream` 原始事件行 |
| `Plugins/AgentHub/web/src/AgentHubEventStream.vue` | 逐行渲染 `#seq 类型 payloadJson`，保留为折叠区内容 |
| `Plugins/AgentHub/web/src/http.ts` | `TaskEventDto {seq,type,payload?,payloadJson?,truncated?,timestamp?}`；`SessionRecordDto {agentHubSequence,...}`；SSE helper |
| `Plugins/AgentHub/web/src/runtimePresent.ts` | `readablePayload` / `isTextDelta` / `readableTaskReply`；reasoning 类内容按隐私口径不展示 |
| `Plugins/AgentHub/web/src/__tests__`、`*.spec.ts` | vitest 单测（probeAll、deepLink、runtimePresent 等） |

## 后端契约（不改）

- 任务：`GET /api/agent-hub/tasks`、`GET .../tasks/{id}/events`、SSE `streamTaskEvents`；会话记录 `listSessions`。
- 会话关联：`TaskDto.sessionKey || sessionRef`；无 `lastTaskId` 的会话为孤儿会话。

## 约束

- 插件六步门禁；只读走查 dev-stack；禁止提交/发布/停启宿主；不改后端与实体。
