---
id: PC-056
title: 运行时报告的会话元数据未落库（折叠对象未解析）
tags: [agenthub, oar, session-metadata, model, persistence]
invariant: 运行时已经报告的会话元数据（模型等），必须在会话存活期内写入会话记录并按既有契约展示；不得因写入点缺失或折叠对象形状未解析而长期显示缺失。
status: guarded
first_seen: 2026-12-03
recurrences: []
cases: [2026-12-04-agenthub-session-model-not-recorded]
signature:
  - {id: S1, kind: test, path: "ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs"}
  - {id: S2, kind: test, path: "ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs"}
allowlist: []
guards:
  - {level: G1, path: "ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs", status: active}
  - {level: G1, path: "ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs", status: active}
lens:
  - 运行时已经报告了这个元数据吗？由哪个 RPC/事件返回、什么形状（裸值还是 {value,seq} 折叠对象）？
  - 后端有写入点吗？读取窗口是否在 Worker/会话 dispose 之前？
  - 写入是否只补空值、只更新目标列，且不会覆盖其它写方并发更新的列？
  - 该元数据是否被展示为「未记录/缺失」？缺失时是否有诚实降级，而不是猜测或伪造？
---
# PC-056 运行时报告的会话元数据未落库（折叠对象未解析）

> 本文件是「这一类问题」的唯一真源：规则、扫描方法、修法。事件经过在 case，不在这里。
> 状态机与守卫等级语义见技能 `.agents/skills/problem-class-closure/references/07-recording-spec.md`。

## 1 不变量与诱因

不变量（front-matter `invariant` 的展开）：会话记录中的元数据一旦被运行时权威报告，就应在可读取的窗口内落库，并通过既有 DTO 展示。

诱因：
- 只把「用户显式输入」写进实体，把「运行时报告」当作可推导值，忽略 Worker 会话在回合结束后即销毁；
- OAR 的 `session.status` 使用折叠对象 `{value,seq}`，读取方按裸字符串解析得到 null 后静默跳过；
- 多写方并发（事件序号、世代、最近任务）下，整行实体更新会回退别人的列，导致开发者不敢补写；
- 前端已经有「未记录」降级文案，使缺陷在 UI 上看起来像正常空态。

## 2 特征签名与扫描方法

- 现象签名：任务/会话页长期显示「模型未记录」（或其它元数据缺失），而运行时侧实际有值。
- 代码签名：创建记录时写 `model: req.Model`；无任何后续补写；解析 `session.status` 时只比较 `ValueKind.String`。
- 扫描方法：在 `Plugins/AgentHub` 内 grep `session.status`、`.Model`、`model:`、`{value`；对每个「可展示但显示缺失」的元数据逐一问：写入点在哪、读取窗口是否跨 dispose、折叠对象是否解析。
- 已知盲区：真实运行时（非 scripted）的报告时点可能不同，需要真实 Worker 用例或运行实例复验。

## 3 Canonical fix

1. 在会话存活期内（`session.open` 成功后、`dispose` 之前）读取 `session.status`。
2. 解析器同时兼容裸字符串与 `{value,seq}` 折叠对象（参考 `Plugins/AgentHub/Services/OarTransport.cs` 的 `ReadReportedModel`）。
3. 写入采用「库内为空才写」+ 静态部分更新（只更新目标列与 `UpdateTime`），并同时失效 `Meta.Cache` 与 `Meta.SingleCache`（参考 `AgentSessionManager.FillModelIfEmpty`）。
4. 用户显式输入优先；读取失败静默降级为空，不影响回合结果。

被否方案：回填历史会话（无权威来源）、前端猜测模型、整行更新（会覆盖并发列）。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
| --- | --- | --- | --- |
| G1 | `ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs` | 后端测试（真实 scripted Worker） | 未覆盖所有真实 ACP 运行时；其报告时点以运行实例复验为准 |
| G1 | `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs` | 后端测试 | 并发写方仅覆盖 Generation/LastTaskId/Status |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸（守卫已在但没拦住） |
| --- | --- | --- | --- |
| 2026-12-04-agenthub-session-model-not-recorded | 2026-12-04 | 任务详情长期显示「模型未记录」，运行时实际有模型 | 否，首次归档 |
