---
id: 2026-12-14-submit-plan-string-steps
title: 计划任务模型已提交计划仍回退
pc: PC-059
severity: P2
evidence: Verified
---
# Case：2026-12-14 计划任务模型已提交计划仍回退

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC，不复述。

## 1 现象

计划任务发出后，界面显示「规划失败，已用回退计划」。模型 `gpustack:qwen3_8_vision` 实际已经调用 `submit_plan`，计划是 4 步（侦察定位、根因诊断、实施修复、验证收尾）。

会话 `29104157f8f642bf89b338eea96d871d`，规划草稿 `plan:-770727434`。宿主日志 14:32:39 先写「出口工具 submit_plan 收束回合」，随后写「规划回合未收到 submit_plan」。

## 2 复现红灯

会话日志 `SessionEvent` 4651：`submit_plan` 的 `ArgsJson` 是扁平 `{goal, steps:"[...]", _purpose}`，`steps` 是 JSON 字符串，没有 `plan` 对象。同回合 4647 先执行了 `list_files`。改前 `TryParsePlan` 只认 `plan` 对象，解析为空后走单步兜底。锁在 `PlanGeneratorSubmitShapeTests`。

## 3 根因（5 Whys + 第 6 问）

1. 为什么界面是回退计划？→ 门面把规划器返回的单步「完成整体任务」判成无效计划。
2. 为什么规划器返回单步兜底？→ `TryParsePlan` 返回空，日志写成「未收到 submit_plan」。
3. 为什么返回空？→ 参数没有 `plan` 对象，`steps` 还是字符串。
4. 为什么规划回合先调了 `list_files`？→ 白名单是空列表，`CreateAgent` 把它当成默认工具集。
5. 为什么这破坏了「收下模型计划」？→ 工具已经收束，计划正文在日志里，解析器却只认一种包裹。
- **第 6 问：** PC-058 只守卫「发送时不要先发原文计划」，不守卫「模型交来的计划形状是否被收下」。既有 QA 只用标准 `{"plan":{steps:[]}}`。

## 4 同类扫查命中表

| 位置（文件:行） | 同根因？ | 处置（已修 / 已守卫 / TODO#） |
|-----------------|----------|-------------------------------|
| `Plugins/AIAgent/Services/PlanGeneratorService.cs` `TryParsePlan` | 是 | 已修：接受扁平 goal/steps，steps 字符串再解析 |
| `Plugins/AIAgent/Services/PlanGeneratorService.cs` 空 `ToolAllowlist` | 是 | 已修：白名单改为 submit_plan |
| `Plugins/AIAgent/Services/AIAgentService.cs` 空名单=默认工具 | 否，步骤 `AllowedTools` 为空表示全部工具 | 不改全局语义 |
| `Plugins/AIAgent/Services/RunOrchestratorService.cs` | 否，消费的是 complete_step / request_help | 无命中 |

## 5 修复与被否方案

按 PC-059 canonical fix。被否方案：把空名单全局改成零工具。那会让步骤执行在 `AllowedTools` 为空时失去全部工具。

## 6 重构提案与结论

R0。形状归一和白名单都在规划服务内部，没有新的公共契约。

## 7 守卫落地

G1：`ForgeSelf.Api.Tests/Plugins/AIAgent/PlanGeneratorSubmitShapeTests.cs`。S1：禁止规划白名单再写成空列表。首次，不是逃逸。

## 8 逃逸分析（二次复发必做，首见可写「N/A 首次」）

N/A 首次。

## 9 基建改进

新增 PC-059，并在问题类索引、案例索引、症状速查各加一行。

## 10 复用赋能

再改规划出口或 `submit_plan` schema 时先读 PC-059。镜头问题已写在该 PC 的 `lens`。

## 11 证据

| 结论 | 等级 | 出处（文件:行 / 命令输出 / 截图） |
|------|------|-----------------------------------|
| 模型已调用 submit_plan，参数是扁平 goal + steps 字符串 | Verified | `ForgeSelf.db` SessionEvent 4650/4651，会话 `plan:-770727434` |
| 日志把这次调用记成未收到 | Verified | 宿主安装目录当天日志 14:32:39 |
| 同回合先执行了 list_files | Verified | 同日志 14:32:25，SessionEvent 4647 |
