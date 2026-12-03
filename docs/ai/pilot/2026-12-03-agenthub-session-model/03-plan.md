# 03 Plan — 会话模型回写

## 文件改动

| 文件 | 动作 | 原因 |
| --- | --- | --- |
| `Plugins/AgentHub/Services/OarTransport.cs` | `session.open` 后与 `dispose` 前各调用一次 `PersistReportedModelAsync`；新增 `ReadReportedModel` 解析折叠/裸字符串 | 在会话存活期内取得运行时模型 |
| `Plugins/AgentHub/Services/AgentSessionManager.cs` | 新增 `FillModelIfEmpty`：静态部分更新 Model+UpdateTime，清双缓存 | 不覆盖并发列、只写一次 |
| `ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs` | 新增真实 scripted Worker 用例「未显式选择模型时_回写运行时实际报告的模型」；修正 Windows `node.exe` 定位 | 红→绿主证据 |
| `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs` | 新增两条守卫：只写一次且不回退并发列；不覆盖用户显式模型 | 类级语义守卫 |
| `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRuntimeProviderTests.cs` | 缩短测试 SessionKey 前缀（3 处 → 2~3 字符） | 规避实体 40 字符列限制 |
| `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubTransportRoutingTests.cs` | 同上（2 处） | 同上 |

## 实施顺序

1. 写红灯：真实 Worker 用例 + 守卫用例；先确认红灯（临时禁用回写 → `found <null>`）。
2. 最小修复：`OarTransport` 两次回写 + `AgentSessionManager.FillModelIfEmpty`。
3. 恢复临时代码，重跑目标类 → 全绿。
4. 跑 AgentHub 命名空间，与既有 10 项失败基线对表。
5. 同类扫查：`session.status` 其它消费点、其它折叠对象解析、其它展示「未记录」的会话元数据。
6. 文档与问题类归档（case + PC-056 + 三处索引）。

## 验证命令

```bash
pwsh -NoProfile -ExecutionPolicy Bypass -File .temp/run-model-green.ps1 -Filter "ForgeSelf.Api.Tests.Plugins.AgentHub.OarTransportTurnSettleTests"
pwsh -NoProfile -ExecutionPolicy Bypass -File .temp/run-model-green.ps1
```

判定：读日志正文 `[PASS]/[FAIL]` 与 `[DONE]` 行，不以 exit code 代替。

## 风险与回滚

- 风险：`session.status` 在回合结束后可能超时/无响应 ⇒ 仅 Debug 降级，不影响结果。
- 回滚：还原 `OarTransport.cs` 的两处调用与 `PersistReportedModelAsync`/`ReadReportedModel`，再还原 `AgentSessionManager.FillModelIfEmpty` 与新增测试。
