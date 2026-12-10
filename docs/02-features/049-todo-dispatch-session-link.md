# 049 · 待办下发会话深链与会话内操作

> 状态：2026-12-10 实现（pilot `2026-12-10-todo-session-link`）。

待办「一键执行」把任务下发给 agent（内置 builtin / 外部 agenthub）后，返回的会话标识（`agentTaskKey`）要能从待办跳到对应会话页面，并在会话页面完成：查看执行过程、输入新指令（纠正）、停止。

## 现状与差距（2026-12-10 源码核对）

| 能力 | 内置（builtin → AIAgent） | 外部（agenthub → AgentHub） |
|------|--------------------------|----------------------------|
| 深链打开 | `/ai-agent?planId={runId}` 可达执行记录面板 | `/agent-hub?id={数字id}` 深链已支持 |
| 查看执行过程 | RunRecordPanel（步骤时间线/工具轨迹/卡住原因/结果收据） | 任务会话事件流（SSE） |
| 停止 | 面板「取消」（`runs/{id}/cancel`） | 详情「取消任务」按钮已有 |
| 输入纠正 | skip/override 补位、stuck 介入在；「继续」`emit('resume')` 无人监听 | 无输入框（`POST sessions/{sessionKey}/input` 端点与前端封装已有） |
| 待办跳转入口 | 无 | 无（待办存 GUID TaskKey，深链要数字 id） |

## 功能点

- FR-1 待办详情页（TodoTracker TaskDetail）委派区新增「打开会话」入口，按引擎分流：
  - builtin：`agentTaskKey` 形如 `run:{runId}` → 直跳 `/ai-agent?planId={runId}`。
  - agenthub：`agentTaskKey` 为 GUID → 先 `GET /api/agent-hub/tasks/by-key/{taskKey}` 换数字任务 id，再跳 `/agent-hub?id={id}`；换取失败（任务不存在/AgentHub 未加载）toast 提示，不跳转。
  - 跳页统一经宿主 `forgeOpenPage` 桥（既有先例：注册 AgentHub 跳转）。
- FR-2 AgentHub 任务会话详情区新增输入框（会话维度）：
  - 仅当任务带 `sessionKey`（DTO 字段，映射 SessionRef）时显示。
  - 提交调 `POST /api/agent-hub/sessions/{sessionKey}/input`（现成端点 + `http.ts` 封装），运行中追加输入。
  - 后端终态拒绝（`GetTerminalRejection`）的错误原样透出；会话已关闭提示走既有「用此会话继续委派」。
- FR-3 内置执行记录面板（RunRecordPanel）「继续」在面板内部闭环：
  - 调既有 `resumeAgentRun`（`POST /api/ai-agent/runs/{id}/resume`，SSE；仅 Stuck/Failed），SSE 事件刷新面板内步骤状态与运行状态，流结束刷新列表。
  - 与 restart/cancel/patch 同模式（面板自持），不再依赖父组件接事件。
- FR-4 全部复用现成后端端点：不新增/不修改任何后端 Controller，不动 Abstractions 契约，不动库表。

## 关键决策

| 决策 | 选择 | 理由 |
|------|------|------|
| 外部数字 id 获取 | 前端 by-key 换取（现成端点） | 零契约变更（`AgentDelegationOutcome` 不加字段）、零库表变更；点击时一次请求可接受 |
| 内置「会话页」形态 | 执行记录面板深链（非 facade 会话） | 待办诉求=查看+纠正+停止，面板已覆盖；下发改走 facade 会话涉计划确认闸门语义变化，另卡评估 |
| 内置 resume 落点 | RunRecordPanel 内部闭环 | 面板本就自持（restart/cancel 同模式）；新助手页事件模型是 facade SessionEvent，与 resume 的 Run 事件流不匹配，映射成本高且不必要 |
| 外部输入通道 | 会话级 `sessions/{key}/input` | 任务 DTO 自带 SessionKey；运行中投递语义由后端把关，UI 透出拒绝原因即可 |

## 非目标

- 不把 builtin 下发改建 facade 会话（完整对话式会话页，另卡）。
- 不做外部任务级独立输入端点（会话级已覆盖）。
- 不改 AgentHub 深链参数形状（仍 `?id={数字}`）。

## 用户验证清单

- [ ] 待办下发内置 agent 后，详情页出现「打开会话」，点击直达 `/ai-agent?planId={runId}` 执行记录面板，可见步骤时间线与结果。
- [ ] 待办下发外部 agent 后，点击「打开会话」直达 `/agent-hub?id={id}` 并选中该任务，事件流可见执行过程。
- [ ] 外部任务运行中在输入框输入新指令提交，agent 收到并继续执行（或后端拒绝时提示原因）。
- [ ] 内置 Run 卡在 Stuck/Failed 时面板「继续」可点，点击后 SSE 流恢复执行，步骤状态实时刷新。
- [ ] 关键截图：待办→会话页跳转（内/外各一）、AgentHub 输入框、内置 resume，存 `ForgeSelf.Web/screenshots/`。
