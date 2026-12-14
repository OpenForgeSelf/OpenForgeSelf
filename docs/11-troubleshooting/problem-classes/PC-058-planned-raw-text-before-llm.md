---
id: PC-058
title: 计划任务在模型规划完成前把用户原文当成可确认计划
tags: [aiagent, planning, facade]
invariant: planned 模式首次发消息只进入 planning；plan.proposed 只能由规划回合写出（真计划或带失败标注的回退）
status: guarded-partial
first_seen: 2026-12-14
recurrences: []
cases: [2026-12-14-planned-raw-text-plan]
signature:
  - {id: S1, kind: grep, glob: "Plugins/AIAgent/**/*.cs", regex: "run\\.Plan *= *BuildDraftPlan", expect: no-match}
  - {id: S2, kind: test, path: "Plugins/AIAgent.Tests/AgentFacadeTests.cs"}
allowlist: []
guards:
  - {level: G1, path: Plugins/AIAgent.Tests/AgentFacadeTests.cs, status: active}
lens:
  - 计划任务的第一张计划卡是不是模型 submit_plan 的结果，而不是用户原文包出来的准备/执行？
  - 规划还在进行时，确认按钮是否不可用？
  - 规划失败时是否带「规划失败，已用回退计划」，而不是静默当成真计划？
---
# PC-058 计划任务在模型规划完成前把用户原文当成可确认计划

## 1 不变量与诱因

不变量：planned 模式第一次发送只把会话置于 `planning`。`plan.proposed` 只能出现在规划回合结束之后：模型经 `submit_plan` 交出的步骤，或失败后带标注的回退草稿。

诱因：为了「先有一张卡」，`PostMessage` 同步调用 `BuildDraftPlan`，把用户原文填进目标和第二步，并立刻切到 `awaiting_plan`。用户可以在模型返回前点确认；确认后状态离开 `awaiting_plan`，迟到的真计划被拒收。

## 2 特征签名与扫描方法

S1 扫 `Plugins/AIAgent/**/*.cs`，禁止 `run.Plan = BuildDraftPlan`（发送路径提前塞草稿）。回退只允许 `FallbackToDraft` 在规划失败时调用 `BuildDraftPlan`。S2 指向行为锁测试文件。盲区：模型自己把原文复述成一步，签名看不出来，那是模型输出，不是发送路径伪造。

## 3 Canonical fix

`PostMessage` 的 planned 分支只写 `planning` + `session.status`，不写计划。`StartPlanningAsync` 成功后 `UpdatePlannedPlan` 接受 `planning`，切到 `awaiting_plan` 并发布 `plan.proposed`。失败才 `BuildDraftPlan` 并写 note。确认接口仍只接受 `awaiting_plan`。

被否：继续先发草稿、靠前端藏住确认按钮。草稿已经进事件流，刷新或抢先确认仍会执行原文计划。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
|------|------|----------|----------|
| G1 | `Plugins/AIAgent.Tests/AgentFacadeTests.cs` `PostMessage_ReturnsAcceptedAndDoesNotRunPlanBeforeConfirm` | 计划任务发送后不得有 `plan.proposed`，确认被拒绝 | 不覆盖真实模型是否调用 `submit_plan` |
| S1 | `scripts/check-problem-classes.ps1` | 发送路径再次 `run.Plan = BuildDraftPlan` | 不覆盖换个写法塞原文计划 |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸（守卫已在但没拦住） |
|------|------|------------|------------------------------|
| 2026-12-14-planned-raw-text-plan | 2026-12-14 | 计划任务首次发送把用户原文展示成计划 | 否，首次 |
