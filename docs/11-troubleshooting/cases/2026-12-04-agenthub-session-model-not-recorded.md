---
id: 2026-12-04-agenthub-session-model-not-recorded
title: AgentHub 任务详情长期显示「模型未记录」
pc: PC-056
severity: P2
evidence: Verified
---
# Case：2026-12-04 AgentHub 任务详情显示「模型未记录」

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC-056，不复述。

## 1 现象

任务详情标题显示「CodeBuddy Code · 模型未记录 · 已关闭」。用户指出模型本应拿得到。会话记录 `AgentHubSession.Model` 在用户未显式选模型时为空；前端按空值降级为「模型未记录」。

## 2 复现红灯

- 新增真实 scripted Worker 用例 `未显式选择模型时_回写运行时实际报告的模型`。
- 临时禁用回写后运行：`Expected stored!.Model to be "scripted-1" … but found <null>.`，`[DONE] total=42 failed=1 time=11.7s`（`.temp/model-red-surgical.log`）。
- 恢复修复后：同用例 PASS 4.67s，目标类 42/42、0 失败（`.temp/model-green-targeted.log`）。

## 3 根因（5 Whys + 第 6 问）

1. 为什么显示未记录？→ 会话 `Model` 列为空。
2. 为什么为空？→ 创建会话时只写 `req.Model`，用户未选就是空。
3. 为什么从未补写？→ 没有代码在会话存活期内读取运行时的模型。
4. 为什么没读？→ Worker `session.status` 的 `model` 是折叠对象 `{value,seq}`，读取方缺失；且会话在回合结束即 dispose，错过就永久没有来源。
5. 为什么回合结束时没把握住？→ 回写逻辑根本不存在，不是时机问题。
- **第 6 问：为什么现有流程/守卫没让我一开始就写对？** 之前的验收只看「任务成功/失败、回复可读」，没有把「会话元数据是否被持久化」纳入观察；测试只覆盖用户显式选模型的路径。

## 4 同类扫查命中表

| 位置（文件:行） | 同根因？ | 处置 |
| --- | --- | --- |
| `OarTransport.cs` 会话创建 `model: req.Model` | 是（缺口来源） | 已补存活期回写 |
| `AgentSessionManager` 无补写方法 | 是 | 新增 `FillModelIfEmpty` |
| `OarPromptTurnGate.cs:39` 读折叠 `status.value` | 否 | 结算门已正确处理折叠，仅不涉及模型 |
| `AgentHubSessionsController.cs:276` DTO | 否 | 已透出 `e.Model` |
| `AgentHubView.vue:1270/1328` | 否 | 空值降级文案正确 |
| Worker `handlers.ts:345` | 否 | 已返回 model |

结论：仅一处写入缺口，无第二同根因站点。

## 5 修复与被否方案

采用 PC-056 canonical fix：`session.open` 后与 `dispose` 前读取 `session.status`，`ReadReportedModel` 兼容 `{value,seq}` 与裸字符串；`FillModelIfEmpty` 做库内为空才写的部分更新（Model+UpdateTime），并清 `Meta.Cache` 与 `Meta.SingleCache`。用户显式模型优先。

被否方案：① 回填历史会话——Worker 已销毁、旧事件无模型来源，只能伪造；② 前端按 runtime 猜测模型——错误来源；③ 整行实体更新——会覆盖并发的 Generation/LastTaskId/事件序号。

## 6 重构提案与结论

R0。写入单点、读取集中，第二消费者出现前不抽象。

## 7 守卫落地

- G1 active：`ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs` 真实 scripted Worker 回归。
- G1 active：`ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs` 两条语义守卫（只写一次且不覆盖并发列；显式模型优先）。

## 8 逃逸分析（二次复发必做，首见可写「N/A 首次」）

N/A 首次问题类归档。补充说明：本机测试基础设施（VSTest testhost `Win32Exception(5)`）曾让「编译通过」看起来像验证，本轮以仓库内既有 xunitrunner 复跑并保留日志，避免同类假绿。

## 9 基建改进

- 真实 Worker（scripted）回归进入后端测试，覆盖「未选模型」这一最常用用户路径。
- 问题类 lens 要求：任何「运行时报告了但页面显示缺失」的元数据，必须检查是否存在持久化写入点与存活期读取窗口。
- 历史会话不可回填的边界写入 05 与 ui-design-brief，避免以后被要求「全部补上」。

## 10 复用赋能

后续改 AgentHub/OAR 会话生命周期、或新增其它运行时元数据（usage、cwd、模型别名）持久化时，先回答 PC-056 的 lens：是否有写入点、是否在 dispose 前读取、折叠对象是否解析、部分更新是否覆盖并发列。

## 11 证据

| 结论 | 等级 | 出处 |
| --- | --- | --- |
| 未选模型时会话 Model 为空 | Verified | 红灯 `.temp/model-red-surgical.log`（`found <null>`） |
| 修复后回写 `scripted-1` | Verified | 绿灯 `[PASS] … (4.67s)`，`.temp/model-green-targeted.log` |
| 命名空间 216/10，不新增失败 | Verified | `.temp/model-namespace-green.log` |
| 显式模型优先、只写一次 | Verified | `FillModelIfEmpty_*` 两条 PASS |
| 构建 0 错误 | Verified | `.temp/xunitrunner-build.log` |
| 运行实例效果 | Unknown | dev-stack 旧后端，重启被禁止 |
| 历史回填不可行 | Inferred | 前一轮 4336 条事件探测无模型事件 |
