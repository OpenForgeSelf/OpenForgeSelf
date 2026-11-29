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

## 传感器 4：e2e 浏览器实测（Verified，2026-11-29 补）
- 环境：e2e 实例宿主（FORGESELF_INSTANCE_ID=e2e，:7102），mock LLM 规则（config/mock-llm.json，steps=文本+list_files×2+文本）驱动真实工具循环，无外部 LLM 依赖。
- **全交错序列**：发送「交错测试」→ 线程 6 条独立条目：用户消息 → 第一段 prose → list_files 工具行（success:true，真实目录列表）→ 第二段 prose → list_files 工具行 → 第三段 prose。顺序=事件顺序，第二/三段均新开条目未粘回第一段——Spec §功能第 1/2 条实机成立。
- **白名单交互**：首批规则用 read_file（不在 PAGE_TOOL_SCOPE `['list_files','write_file']` 内）→ 调用被过滤、无工具行 → 第二/三段之间无间隔条目 → 连续 delta 正确合并为一条——Spec §功能第 1 条「连续 delta 拼一条」在真实过滤路径下同样成立（对照实验确认合并逻辑与工具插入点判定互为镜像）。
- **快照回放**：刷新页面 → 点会话列表（内存态 3 会话正常显示）→ 恢复完整 6 条交错结构，无重复堆叠（useAgentSession 回放不 push 助手正文的修复实机验证）。
- 边界说明：刷新后不自动恢复会话、列表不落库——属 2026-11-27-aiagent-session-persist（设计收编 0 行）范围，非本卡回归。

## AC 覆盖映射
成功判据（新用例绿 + 既有用例绿）→ 传感器 1；不变量保持 → 传感器 3；改动面隔离 → 传感器 2。

## 遗留（如实声明）
- 本地 node_modules 缺 vue 包（环境欠账），与本次改动无关，另行处理。
- 「刷新后只剩会话正文、事件日志已丢」的穿插还原，按 mini-task 边界本批不做。
