---
id: 2026-11-30-agenthub-readable-reply-projection
title: AgentHub 成功任务的结果区丢失可恢复回复
pc: PC-055
severity: P1
evidence: Verified
---
# Case：2026-11-30 AgentHub 成功任务的结果区丢失可恢复回复

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC，不复述。

## 1 现象

现有开发栈中，CodeBuddy Code 真实委派返回成功、退出码 0，任务事件含完整标记 `agent-hub-browser-final-codebuddy`，结果区却显示「Agent 未返回可显示的文本。」。第一次修复后，输出被恢复成 `agent-hub-browser-final` 与 `-codebuddy` 两行，仍与 Agent 实际连续输出不一致。

## 2 复现红灯

- 新增结果兜底测试时，页面所依赖的导出尚不存在，Vitest 输出 `TypeError: (0 , readableTaskReply) is not a function`，2 failed / 22 passed。
- 首次实现把两个 text_delta 分段换行，测试输出 `expected 'agenthub-\nevent-marker' to be 'agenthub-event-marker'`。
- 读取真实旧事件 seq 155/156，确认 payload 分别为 `{"text":"agent-hub-browser-final"}` 与 `{"text":"-codebuddy"}`。新增该真实形状回归后输出 `expected 'agent-hub-browser-final\n-codebuddy' to be 'agent-hub-browser-final-codebuddy'`，1 failed / 24 passed。
- 最终 AgentHub Vitest：3 files / 32 tests passed。日志：`.temp/agenthub-final-web-tests.log`。

## 3 根因（5 Whys + 第 6 问）

1. 为什么结果区没有正文？→ 只读 ResultText，而它在真实输出前已被长度上限截断，只剩 reasoning。
2. 为什么不从事件恢复？→ 可读投影与任务回复聚合是两个路径，前者没有终态兜底。
3. 为什么恢复后仍换行？→ 最初只识别 OAR `kind=text_delta`，没有覆盖旧后端纯 text 分片。
4. 为什么没一开始覆盖？→ 单测使用设想中的 OAR 包装，没有使用运行库里的真实旧事件。
5. 为什么页面能成功却像失败？→ 状态和正文使用了不同证据来源，缺少“成功终态必须有可读证据或明确不可恢复说明”的联合断言。
- **第 6 问：为什么现有流程/守卫没让我一开始就写对？** 本次交互验收发现了结果区问题，但此前没有针对“截断 ResultText + 双事件字段 + 旧 text 分片”的实例回归；真实输入形状未进入测试基线。

## 4 同类扫查命中表

| 位置（文件:行） | 同根因？ | 处置（已修 / 已守卫 / TODO#） |
|-----------------|----------|-------------------------------|
| `Plugins/AgentHub/web/src/runtimePresent.ts` 的 ResultText 单源解析 | 是 | 新增 `readableTaskReply` 从 Text/Output 事件兜底 |
| `Plugins/AgentHub/web/src/runtimePresent.ts` 的 text_delta 拼接 | 是 | 识别原始事件、旧包装和旧纯 text 分片，连续拼接 |
| `Plugins/AgentHub/web/src/AgentHubView.vue` 任务结果区 | 是 | 改用联合可读回复，不把不可读结果直接判空 |
| `Plugins/AgentHub/web/src/AgentHubEventStream.vue` | 部分同源 | 共用 `taskEventPayload`/`readablePayload`；任务兜底语义不回填每个事件 |
| `Plugins/AgentHub/docs/ui-design-brief.md` | 流程缺口 | 补真实兼容边界和浏览器复验，规则只在此真源承载 |

## 5 修复与被否方案

采用 PC-055 canonical fix。没有把 reasoning 当回复，没有伪造 marker，也没有放宽“任务必须有可读结果”的验收；ResultText 不可读时才按完整事件顺序兜底。被否方案：直接把原始 JSON 或首个 Text 事件显示为最终回复，会把思考、工具输入或流式分片冒充结果。

## 6 重构提案与结论

R1：在现有 `runtimePresent.ts` 内抽出纯函数 `readableTaskReply`，不新增公共契约、依赖或文件。已完成。R2/R3 无提案：当前问题可由实例回归和真实事件样本覆盖，无需跨模块重构。

## 7 守卫落地

G1 实例回归落在 `Plugins/AgentHub/web/src/runtimePresent.spec.ts`，覆盖截断结果、历史/实时字段、旧包装、reasoning 排除、text_delta 连续拼接、真实旧纯 text 分片和无正文不伪造回复。状态 active。

## 8 逃逸分析（二次复发必做，首见可写「N/A 首次」）

N/A 首次问题类归档。修复过程中第二次出现的换行不是既有 PC 守卫逃逸，而是首轮实现未覆盖真实旧形状；已补真实样本回归。

## 9 基建改进

真实外部事件形状进入 Vitest；设计真源明确结果与事件的双证据边界；浏览器验收把“成功状态 + 完整正文 + 原文默认折叠”作为同一组观察，不再只检查任务状态。

## 10 复用赋能

后续修改 AgentHub、OAR 或任何持久化流式任务结果投影时，先回答 PC-055 的 lens；不得用当前 SDK 的单一结构替代历史数据兼容测试。

## 11 证据

| 结论 | 等级 | 出处（文件:行 / 命令输出 / 截图） |
|------|------|-----------------------------------|
| 成功任务 ResultText 被截断，真实输出仍在事件中 | Verified | 现有开发栈只读数据库与 seq 155/156 原文 |
| 首次恢复错误插入换行 | Verified | 红灯输出 `agent-hub-browser-final\n-codebuddy` |
| 最终恢复完整连续标记 | Verified | 浏览器 DOM 精确结果与 `.temp/agenthub-final-web-tests.log` |
| 32 项 AgentHub 测试通过 | Verified | `.temp/agenthub-final-web-tests.log` |
| 任务与 Records 原文默认折叠 | Verified | 任务 13 个、Records 172 个 details 的 `open` 属性均为 false |
