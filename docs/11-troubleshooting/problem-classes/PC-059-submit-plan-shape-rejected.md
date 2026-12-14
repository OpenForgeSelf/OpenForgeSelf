---
id: PC-059
title: submit_plan 已调用但参数形状不合 schema 时被当成没收到计划
tags: [aiagent, planning, submit_plan]
invariant: 规划回合收到 submit_plan 且参数里有 goal 与至少一步时必须收下该计划；规划白名单只能是 submit_plan；计划 DTO、submit_plan schema 与前端 planFromWire 由 trust.facade-contract 对齐
status: guarded
first_seen: 2026-12-14
recurrences: []
cases: [2026-12-14-submit-plan-string-steps]
signature:
  - {id: S1, kind: grep, glob: "Plugins/AIAgent/Services/PlanGeneratorService.cs", regex: "ToolAllowlist = new List<string>\\(\\)", expect: no-match}
  - {id: S2, kind: test, path: "ForgeSelf.Api.Tests/Plugins/AIAgent/PlanGeneratorSubmitShapeTests.cs"}
  - {id: S3, kind: test, path: "scripts/check-agent-trust.cjs"}
allowlist: []
guards:
  - {level: G1, path: ForgeSelf.Api.Tests/Plugins/AIAgent/PlanGeneratorSubmitShapeTests.cs, status: active}
  - {level: G3, path: scripts/check-agent-trust.cjs, status: active}
lens:
  - 模型把 steps 写成 JSON 字符串、或把 goal/steps 摊在根上时，计划还会被当成「没收到」吗？
  - 规划回合的工具白名单是不是只有 submit_plan，会不会先去调 list_files？
  - 解析失败的日志是不是「已调用但无法解析」，而不是「未收到 submit_plan」？
---
# PC-059 submit_plan 已调用但参数形状不合 schema 时被当成没收到计划

## 1 不变量与诱因

不变量：规划回合一旦收到 `submit_plan`，只要参数里能读出目标和至少一步，就采用这份计划。解析失败必须写成「已调用但无法解析」。规划回合的宿主工具白名单只能是 `submit_plan`。

诱因：解析器只认 `{"plan":{steps:[]}}`。小模型常输出扁平的 `{goal, steps:"[...]"}`。找不到 `plan` 对象就静默返回空，外层记成「未收到 submit_plan」，再换成单步「完成整体任务」，门面因此回退。另一处：`CreateAgent` 把空名单当成「挂本插件默认工具」，规划注释却以为空名单能挡住 `list_files`，2 步上限被探路用掉。

## 2 特征签名与扫描方法

S1 禁止规划选项再写空的 `ToolAllowlist = new List<string>()`。空名单不会屏蔽工具。S2 指向形状回归。盲区：模型把步骤写成自然语言而不是 JSON 时仍会回退，那是没交结构化步骤，不是形状归一失败。

## 3 Canonical fix

`TryParsePlan` 依次接受：`plan` 对象、`plan` 的 JSON 字符串、根上的 `goal`/`steps`。`steps` 是字符串时再解析成数组。缺 id 仍按序号补。规划白名单写成 `submit_plan`（宿主注册表里的同名工具已被剔除，schema 只从 ExtraTools 挂上）。已调用但解析失败单独记 Warn，不再说「未收到」。

被否：把空名单改成「零工具」。步骤执行里 `AllowedTools` 为空表示用全部工具，改全局语义会把正常步骤的工具拿掉。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
|------|------|----------|----------|
| G1 | `PlanGeneratorSubmitShapeTests` | 扁平 + steps 字符串必须得到两步；白名单必须是 submit_plan | 不覆盖真实上游超时 |
| G3 | `scripts/check-agent-trust.cjs` `trust.facade-contract` | DTO 字段、schema required、会话状态与前端 `planFromWire` 对不齐即失败 | 不覆盖字段语义被写错（名字在、含义变了） |
| S1 | `scripts/check-problem-classes.ps1` | 规划白名单再写成空列表 | 不覆盖换一种写法挂上全部工具 |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸（守卫已在但没拦住） |
|------|------|------------|------------------------------|
| 2026-12-14-submit-plan-string-steps | 2026-12-14 | 模型已提交 4 步计划，界面仍显示规划失败回退 | 否，首次 |
