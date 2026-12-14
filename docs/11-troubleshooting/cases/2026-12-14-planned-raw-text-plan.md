---
id: 2026-12-14-planned-raw-text-plan
title: 计划任务首次请求把用户原文展示成计划
pc: PC-058
severity: P2
evidence: Verified
---
# Case：2026-12-14 计划任务首次请求把用户原文展示成计划

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC，不复述。

## 1 现象

待办 #116：AI Agent 选择计划任务后，第一次发送应调用模型做任务规划并列出计划。当时计划卡的目标和第二步就是用户原文（「准备 / 执行」），没有经过模型处理。

会话 `27ac91186cf1498283fb979b31788f0d` 在 2026-12-12 09:08:31 发出 `plan.proposed`，Goal 与「执行」步骤都是用户原句，`Note` 为空；3 秒后用户确认并开始执行，期间没有第二条 `plan.proposed`。

## 2 复现红灯

改前行为由该会话事件坐实（Verified）。修后锁在 `PostMessage_ReturnsAcceptedAndDoesNotRunPlanBeforeConfirm`：计划任务发送后状态为 `planning`、没有计划、没有 `plan.proposed`，确认被拒绝。

## 3 根因（5 Whys + 第 6 问）

1. 为什么计划是原文？→ `BuildDraftPlan` 把用户文本填进 Goal 和「执行」步骤。
2. 为什么用户能确认它？→ `PostMessage` 同步发布该草稿并把状态写成 `awaiting_plan`。
3. 为什么模型规划没有替换它？→ 规划在后台跑；确认后状态不再是 `awaiting_plan`，`UpdatePlannedPlan` 拒收迟到结果。
4. 为什么要先发草稿？→ 旧实现想让计划卡立刻出现，真规划只是事后替换。
5. 为什么这破坏了「先规划再确认」？→ 可确认的计划出现在模型调用之前。
- **第 6 问：** PC-040 只守卫「规划器有没有装配」，不守卫「装配之后是不是仍先把原文当计划」。发送路径的草稿没有红灯。

## 4 同类扫查命中表

| 位置（文件:行） | 同根因？ | 处置（已修 / 已守卫 / TODO#） |
|-----------------|----------|-------------------------------|
| `Plugins/AIAgent/Services/AgentFacadeService.cs` `PostMessage` | 是 | 已修：发送只进 planning |
| `Plugins/AIAgent/Services/AgentFacadeRunExecutor.cs` `FallbackToDraft` | 否，失败回退且必须带 note | 保留 |
| `Plugins/AIAgent/Services/RunOrchestratorService.cs` 原生 Run | 否，执行前已调规划器 | 无命中 |

## 5 修复与被否方案

按 PC-058 canonical fix。否决「只在前端藏确认按钮」：草稿已经写入事件流。

## 6 重构提案与结论

R0。发送与规划回写已经分成两段，不必再拆类型。

## 7 守卫落地

G1：`Plugins/AIAgent.Tests/AgentFacadeTests.cs`。S1：禁止 `run.Plan = BuildDraftPlan`。首次，无逃逸。

## 8 逃逸分析（二次复发必做，首见可写「N/A 首次」）

N/A 首次。

## 9 基建改进

问题类 PC-058 与签名 S1，避免再把原文草稿写进发送路径。

## 10 复用赋能

改计划任务的发送、确认或 `plan.proposed` 时先看 PC-058 的三个 lens。

## 11 证据

| 结论 | 等级 | 出处（文件:行 / 命令输出 / 截图） |
|------|------|-----------------------------------|
| 修复前计划卡是用户原文，确认发生在模型替换之前 | Verified | 会话 `27ac91186cf1498283fb979b31788f0d` 事件 seq 4161–4164 |
| 发送后无计划、确认被拒绝 | Verified | `dotnet test Plugins/AIAgent.Tests --filter FullyQualifiedName~AgentFacade`：46 通过 |
| 规划中打开计划面板且不可确认 | Verified | `pnpm -C Plugins/AIAgent/web test`：344 通过，含 planning 用例 |
