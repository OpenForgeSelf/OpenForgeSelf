# 05 Evidence（来源等级：Verified = 本机实测原始输出）

## 传感器 1：目标测试全绿（Verified，对应 mini-task 成功判据）
- `npx vitest run src/assistant/session.logic.test.ts`：Test Files 1 passed (1)，Tests **22 passed (22)**。
- 含新增用例「同一 messageId，中间插入 tool.completed，后续 delta 成为新的助手条目，且排在该工具之后」（绿）。
- 既有用例「连续 delta 仍拼进同一条」（绿）——单段拼接行为不回归。

## 传感器 2：全量测试与改动面隔离（Verified）
- 全量 `npm test`：148 passed / 15 failed（25 个文件）。
- 15 个失败全在 http.test.ts、http.session.test.ts、sessionArchive.test.ts、approvalAsk.test.ts、SessionPanel.test.ts 及 agent-core 组件 6 件——**均不在本任务改动面**。
- 失败根因逐一核实为 `Cannot find package 'vue'`（本地 node_modules 环境欠账），非本改动引入；session.logic.test.ts 本身不依赖 vue，故不受影响。

## 传感器 3：diff 与 Spec 逐条核对（Verified）
- `upsertAssistantDelta`：仅当列表最后一条就是该助手正文才追加；否则 push 新段，id=`messageId#seq` —— 与 Spec §功能第 2 条一致。
- `message.completed`：多段时只把各段 `streaming` 置 false，不用完成全文覆盖第一段 —— 与 Spec §功能第 3 条一致。
- `useAgentSession.ts`：快照回放删除助手正文 push，注释留痕（「合并全文没有工具插入点」）—— 防止快照路径与新分段叠加成重复气泡。
- 不变量未触碰：稳定 `messageId`（`asst-`+runId）、步骤表、右侧执行记录面板 —— Forbidden 区零改动。

## AC 覆盖映射
成功判据（新用例绿 + 既有用例绿）→ 传感器 1；不变量保持 → 传感器 3；改动面隔离 → 传感器 2。

## 遗留（如实声明）
- 本地 node_modules 缺 vue 包（环境欠账），与本次改动无关，另行处理。
- 「刷新后只剩会话正文、事件日志已丢」的穿插还原，按 mini-task 边界本批不做。
