# 05 Evidence — 会话模型回写

> 证据分级：Verified = 本轮亲手跑过并读日志正文；Inferred = 读码推断；Unknown = 未验证。本轮未提交、未启停宿主、未改实体列。

## 1 红灯（Verified）

临时在 `PersistReportedModelAsync` 首行加 `return;` 禁用回写后，运行真实 scripted Worker 用例：

- 日志：`.temp/model-red-surgical.log`
- `[FAIL] ForgeSelf.Api.Tests.Plugins.AgentHub.OarTransportTurnSettleTests.未显式选择模型时_回写运行时实际报告的模型`
- `Xunit.Sdk.XunitException: Expected stored!.Model to be "scripted-1" because 用户未显式选模型时，运行时报告的实际模型必须落库而不是留空, but found <null>.`
- `[DONE] total=42 failed=1 skipped=0 time=11.7s`

随后撤销临时代码，源码与 03-plan 一致（`git diff --stat` 该文件为既有改动，无残留探针）。

## 2 绿灯（Verified）

- 目标类（`.temp/model-green-targeted.log`）：`[PASS] …未显式选择模型时_回写运行时实际报告的模型 (4.67s)`，`[DONE] total=42 failed=0 skipped=0 time=13.0s`。
- 命名空间全量（`.temp/model-namespace-green.log`）：`[DONE] total=216 failed=10 skipped=0 time=55.1s`。
  - 新增守卫 PASS：`AgentHubSessionManagerTests.FillModelIfEmpty_只写一次且不回退其它写方刚更新的列`、`FillModelIfEmpty_不覆盖用户显式选择的模型`。
- 构建：`.temp/xunitrunner-build.log` → 0 个错误、607 个既有警告、13.01s（编译仅是前置条件，不作为测试通过证据）。

## 3 既有失败基线（不是本批引入）

命名空间中 10 项失败全部位于本轮未改动的断言路径（上一轮遗留的期望/实现口径差异），修改前同一命名空间即为 10 失败：

1. `终态写入先于原子准入_旧Queued快照不得启动Transport`（Succeeded vs Queued）
2. `运行中取消_贯穿任务令牌并落Cancelled`（TimeoutException）
3. `不同messageId的文本增量_段内拼接且段间换行`（拼接预期不符）
4. `AppendEvent_超长JSON_截断后仍是合法JSON并标记来源长度`
5/6. `SendInputAsync_原交互口身份变化时拒绝…`（返回 `session_access_point_missing` 而非 changed 码）
7/8. `Controller_Input_Abort_Close_终态会话返回400…`（返回包装 DTO 而非 BadRequest）
9. `SubmitAsync_仅RuntimeId时固定同Runtime的Oar交互口`（AgentId 146 vs 135）
10. `业务错误事件即使退出码为零_任务也必须失败`（`upstream_error` vs `upstream_billing`）

归因均为上一轮遗留；本轮已记 TODO，不在本任务擅自改期望。

## 4 验收标准对照

| AC | 证据 | 等级 |
| --- | --- | --- |
| AC1 未选模型回写 `scripted-1` | 红灯 `found <null>` → 绿灯 4.67s | Verified |
| AC2 显式模型优先 | `FillModelIfEmpty_不覆盖用户显式选择的模型` PASS | Verified |
| AC3 只写一次、不覆盖并发列 | `FillModelIfEmpty_只写一次且不回退其它写方刚更新的列` PASS（Generation=3 / LastTaskId=77 保留） | Verified |
| AC4 失败/无模型降级为空 | 读取异常 catch 后 return；`FillModelIfEmpty` 空 key/空值直接 false（读码 + 守卫覆盖） | Verified（单测）/ Inferred（真实超时形态） |
| AC5 命名空间不新增失败 | 216/10，与修改前 214/10 → 216/10（新增 2 守卫全绿，失败数不变） | Verified |

## 5 同类扫查命中表

| 位置 | 同根因？ | 处置 |
| --- | --- | --- |
| `OarTransport.cs` 的 `session.status` 模型读取 | 是 | 已修：存活期内两次尝试 + 折叠/裸字符串解析 |
| `AgentSessionManager.FillModelIfEmpty` 写库 | 是 | 已修：部分更新 + 双缓存失效 |
| `OarPromptTurnGate.cs:39` 读 `status.value` 折叠 | 否（结算门已正确处理折叠；仅读状态不读模型） | 不改 |
| `AgentHubSessionsController.cs:276` DTO `Model = e.Model` | 否（契约已透出，无需改） | 不改 |
| `AgentHubView.vue:1270/1328` 空值降级文案 | 否（有值即显示） | 不改 |
| Worker `handlers.ts:345` `session.status` | 否（已返回 model） | 不改 |
| 其它运行时元数据（usage/cwd） | 否（不用于「未记录」展示） | 不改 |

结论：该类在本仓仅一处写入缺口，已修复；无第二个同根因站点。

## 6 守卫等级与重构

- G1（active）：真实 Worker 回归 `OarTransportTurnSettleTests.未显式选择模型时_回写运行时实际报告的模型`；语义守卫两条在 `AgentHubSessionManagerTests`。
- 不升 G2：写入路径唯一（`FillModelIfEmpty` 单点），枚举面不存在第二个实现；重构提案见 06（R0）。
- 问题类：新建 PC-056「运行时报告的会话元数据未落库/折叠对象形状未解析」+ case `2026-12-04-agenthub-session-model-not-recorded`。

## 7 环境与未验证项

- VSTest testhost 本机不可用：`Win32Exception(5)` 于 `ProcessManager.OpenProcess`（`.temp/model-red.log`，Verified）。本轮以仓库内既有 `.temp/xunitrunner` 执行已构建 DLL，未新写一次性探针当作验证手段。
- **运行实例上的效果：Unknown**。dev-stack 运行的是旧后端，重启被明令禁止；源码级红→绿已成立，但新后端未在该实例运行。
- **历史会话回填：不可行**（Inferred，前一轮对 4336 条历史事件探测未发现模型事件；本轮未重跑）。Worker 会话已销毁，无权威来源，故不伪造。
- 用户路径成本：0 个新增步骤、0 个不可达入口；宿主更新后新会话自动显示模型，历史空值行仍显示「模型未记录」。
