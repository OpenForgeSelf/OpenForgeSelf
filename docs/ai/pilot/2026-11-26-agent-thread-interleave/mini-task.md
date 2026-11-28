# mini-task：步骤回合按时间交错展示文本与工具调用

- 日期：2026-11-26
- 裁剪：轻量（任务协调人裁定）。改动面 3 个文件：`session.logic.ts` + `session.logic.test.ts` + `useAgentSession.ts`（快照回放不再铺合并全文，与分段逻辑配套）。
- feature: 021
- 适用问题类：无。相邻 PC-015 是流式工具分片被当成完整调用，本缺陷是同一 `messageId` 的正文被折回第一条气泡，不变量不同，不按复发处理。

## Intent

一步执行里，模型先写一句、再调工具、再写一句。界面把后写的句子全部粘回第一段，工具调用堆在整段文字后面。要做到：线程顺序与事件顺序一致，形如「文本 → 工具调用 → 文本」。不改工具协议，不改步骤落库。

成功判据：`session.logic.test.ts` 中「同一 messageId，中间插入 tool.completed，后续 delta 成为新的助手条目，且排在该工具之后」为绿；既有「连续 delta 仍拼进同一条」用例仍绿。

## Spec

### 功能

- 连续的 `message.delta`（同一 `messageId`、中间没有别的条目）仍拼成一条助手正文。
- 一旦该条后面已经有工具、确认或卡住条目，下一次同 `messageId` 的 `message.delta` 新开一条助手正文，插在列表末尾。
- `message.completed`：只有一条同 id 正文时，行为与现在相同（用完成文本收束这一条）。已经拆成多段时，只把这些段的 `streaming` 设为 false，不用整段完成文本覆盖第一段。
- 工具行、卡住卡片的点击与文案不变。

### 交互设计（Interaction Design）

| 触发 | 出现 |
| --- | --- |
| 本轮第一段说明流式到达 | 一条助手正文，跟在用户消息后 |
| 工具开始或完成 | 工具行紧挨在当前这段说明后面 |
| 工具之后又有说明 | 新的一段说明，在该工具行之后，不回到第一段 |
| 步骤未调用 complete_step | 卡住卡片仍在最后：标题「已卡住」，原因原文，按钮「补充后继续 / 跳过 / 取消」 |
| 无事件 | 线程保持空，不补假文字 |

五态：加载 = 最后一段 `streaming: true`；空 = 无条目；出错 = 既有失败状态，本批不改；无权限 = 不涉及；正常 = 上表顺序。

### 边界

- 不改 `AgentFacadeService` 的稳定 `messageId`（`asst-` + runId）。`Publish_MessageEvents_UseStableMessageId` 继续成立。
- 不改 `AgentStepRun.OutputJson` / `ToolCallsJson`。这两字段没有正文插入点，不能用来还原穿插。
- 不改右侧「执行记录」面板。它只列步骤标题。
- 刷新后若只剩会话消息正文、事件日志已丢，穿插还原不了。本批只修进程内事件回放与当场流式。

### Failure Modes

无已知问题类落入本不变量。PC-015 不适用：工具名与参数聚合不决定正文气泡位置。

## Plan

- `Plugins/AIAgent/web/src/assistant/session.logic.ts:192` `upsertAssistantDelta`：仅当列表最后一条就是这条助手正文时才追加；否则 `push` 新段，id 为 `messageId#seq`。
- 同文件 `message.completed`（约 227 行）：多段时只关 streaming。
- `session.logic.test.ts`：加一条 text → tool → text 顺序断言；保留现有单段拼接断言。
- `useAgentSession.ts`：删除快照回放对助手正文的 push（合并全文没有工具插入点，铺上去会再堆成一段）。

## Task

- Allowed：上述三个文件。
- Forbidden：后端 messageId、步骤表、右侧记录面板、`AgentThread.vue` 结构（顺序已由 `items` 决定）。
- 验证：`cd Plugins/AIAgent/web && pnpm exec vitest run src/assistant/session.logic.test.ts`。判定：新增用例绿，原 `applyEvent` 用例仍绿。
- 闸门1：用户批准本文件后才改代码。

## 待拍板

默认：只改前端分段，不动后端 messageId。无第二问。
