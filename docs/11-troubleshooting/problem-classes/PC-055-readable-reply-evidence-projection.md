---
id: PC-055
title: 任务结果投影丢弃可恢复的真实回复
tags: [agenthub, oar, readable-output, truncation, compatibility]
invariant: 任务已成功且事件中存在真实文本时，可读结果必须从权威结果或完整输出事件恢复，不得因截断、历史包装或思考事件而误报空回复。
status: guarded
first_seen: 2026-11-30
recurrences: []
cases: [2026-11-30-agenthub-readable-reply-projection]
signature:
  - {id: S1, kind: test, path: "Plugins/AgentHub/web/src/runtimePresent.spec.ts"}
allowlist: []
guards:
  - {level: G1, path: "Plugins/AgentHub/web/src/runtimePresent.spec.ts", status: active}
lens:
  - 结果被截断或只剩 reasoning 时，真实回复是否仍能从完整输出事件恢复？
  - 历史 payloadJson、实时 payload 和旧 text 包装是否保持同一可读语义？
  - 流式分片是否连续拼接，未知结构与思考是否被排除在回复之外？
---
# PC-055 任务结果投影丢弃可恢复的真实回复

> 本文件是「这一类问题」的唯一真源：规则、扫描方法、修法。事件经过在 case，不在这里。
> 状态机与守卫等级语义见技能 `.agents/skills/problem-class-closure/references/07-recording-spec.md`。

## 1 不变量与诱因

任务结果、持久化事件和实时事件可能采用不同历史包装；ResultText 又有长度上限。若前端只解析 ResultText，或把任意 Text/Output 当作完整回复，就会在任务真实成功后显示空内容、JSON 或伪段落。旧后端只存单一 `text` 键时，流式分片还会被错误插入换行。

## 2 特征签名与扫描方法

- 任务终态成功、退出码为 0，但结果区为空或只显示截断说明。
- ResultText 在输出事件出现前达到长度上限，完整正文只存在于 `DelegationEvent`。
- 历史接口返回 `payloadJson`，实时 SSE 返回 `payload`；旧事件可能把 OAR envelope 包在 `{ text: "<JSON>" }` 中。
- 纯 `text_delta` 被逐条换行，或旧后端单一 `text` 键分片被逐条换行。
- reasoning/thought/thinking 被误当最终回复。

守卫覆盖：截断结果兜底、双事件字段、旧包装、reasoning 排除、text_delta 连续拼接、旧纯 text 分片连续拼接和无正文时不伪造回复。真实 SDK 未来新增事件结构仍须以真实样本补测，静态测试不能证明所有外部形状。

## 3 Canonical fix

先解析权威 ResultText 的完整事件；没有可读正文时，按顺序读取 Text/Output 完整事件。递归拆开已知历史包装，排除思考和未知结构；text_delta 及旧单一 text 键分片连续拼接，普通文本分段保留换行。参考 `Plugins/AgentHub/web/src/runtimePresent.ts` 的 `readableTaskReply` 与 `isTextDelta`。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
|------|------|----------|----------|
| G1 | `Plugins/AgentHub/web/src/runtimePresent.spec.ts` | AgentHub 前端测试 | 未覆盖真实 SDK 未来新增结构；须用真实旧事件补形状 |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸（守卫已在但没拦住） |
|------|------------|------------------------------|
| 2026-11-30-agenthub-readable-reply-projection | 2026-11-30 | CodeBuddy 委派成功且事件有完整标记，结果区先误报空回复、再误插入换行 | 否，首次归档；修复过程中以真实事件补出第二轮回归 |
