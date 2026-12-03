# 07 Final Report — 会话模型回写

## 结论

⚠️ COMPLETED_WITH_RISK（源码级修复完成；运行实例上的新后端效果 Unknown）

任务：任务详情标题下的「模型未记录」——用户未显式选模型时，运行时报告的实际模型在会话存活期内落库。

## Validation

| 项 | 命令 / 证据 | 结果 | 等级 |
| --- | --- | --- | --- |
| 红灯 | `.temp/model-red-surgical.log` | `Expected … "scripted-1" … but found <null>`；42 中 1 失败 | Verified |
| 目标类绿灯 | `.temp/model-green-targeted.log` | 42/42 通过；新用例 4.67s | Verified |
| 命名空间 | `.temp/model-namespace-green.log` | 216 总 / 10 失败（既有基线）/ 0 跳过 / 55.1s；新增 2 守卫 PASS | Verified |
| 构建 | `.temp/xunitrunner-build.log` | 0 错误，607 既有警告，13.01s | Verified |
| 运行实例 | dev-stack 旧后端，重启被禁止 | 未验证 | Unknown |
| 历史回填 | 前一轮 4336 条事件探测无模型事件 | 不可行，不伪造 | Inferred |

## Review

- 九问全过；Final Decision = APPROVED（源码级）。详见 `06-review.md`。
- 问题类：case `2026-12-04-agenthub-session-model-not-recorded` + PC-056，三处索引已更新。
- 重构提案：R0；悬空教训：无。

## 变更文件

- `Plugins/AgentHub/Services/OarTransport.cs`：open 后与 dispose 前回写；新增 `PersistReportedModelAsync` / `ReadReportedModel`。
- `Plugins/AgentHub/Services/AgentSessionManager.cs`：新增 `FillModelIfEmpty`。
- `ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs`：真实 Worker 回归 + Windows `node.exe`。
- `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs`：两条语义守卫。
- `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRuntimeProviderTests.cs`、`AgentHubTransportRoutingTests.cs`：缩短 SessionKey 前缀适配 40 字符列限。

## 风险

1. 运行中的开发栈仍是旧后端：页面要等宿主更新后才看得到模型（不是本轮可验证项）。
2. 历史空模型会话无法回填，前端继续显示「模型未记录」是诚实结果。
3. 本机 VSTest 不可用，本轮以仓库内既有 xunitrunner 执行；CI/他机需按常规 `dotnet test` 复核。

## 未做（NOT-to-do）

- 未回填历史会话；未改前端文案；未放宽既有 10 项失败期望；未提交/发布/停启宿主。
