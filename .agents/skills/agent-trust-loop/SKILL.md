---
name: agent-trust-loop
description: 让智能体的产出值得信任。纠正一次行为时，按代码结构、静态检查、规则、技能、文档从强到弱补约束，并用固定 CLI 复核。缺陷修复先复现再改。
---

# 信任闭环

默认路径只有这一条，不要临时换一条。第 1 步的「先复现」来自本仓库的缺陷流程；已读演讲转写里与复现有关的话，是自动化复现缺陷报告，不是这句个人步骤。

1. 先复现，确认问题还在。缺陷类接着走 `problem-class-closure` 的红灯。
2. 打开 `docs/feature-map/` 里对应功能的地图，按里面的进入方式和选择器操作。「如何进入」的菜单名和路由、「如何使用」的点击文案必须能在出处文件里找到。没有快捷键时地图写「出处文件没有快捷键」。没有地图里的文案，就不要现编点击步骤。
3. 修问题本身。
4. 按下面五层，从强到弱，至少把这次纠正固化到第 1 或第 2 层。只改提示词或只加一句文档，不算完成。
5. 运行 `node scripts/check-agent-trust.cjs`，读它打印的汇总。失败就先修守卫，再报完成。要对已经打开的前端留一条冒烟日志时，运行 `pwsh -NoProfile -File scripts/agent-trust/run-evidence.ps1`。默认规格从「所有功能」按地图打开各页，并在首页留下性能计数和堆快照。这条命令不启动、不停止宿主。不要另写一次性脚本代替这两条命令。

## 五层（从强到弱）

转写把规则、BugBot 和技能放在同一段。本仓库把技能和文档再拆开，避免纠正只停在提示词上。唯一写入方是本仓库的检查，不是已读转写里的原话。

1. 代码库：让错误写法在结构上走不通（独立目录、唯一写入方、依赖方向）。
2. 静态分析：本技能的 CLI、编译、既有 lint 与 CI。
3. 规则与自动审查：AGENTS.md、问题类守卫。
4. 技能：本文件和 `problem-class-closure`、`e2e-testing`。
5. 文档：`docs/04-standards/agent-trust-loop.md` 与功能地图。只写在这一层，挡不住下一次照抄。

## 本仓库已经钉死的结构

- 插件工程不得引用另一个插件。
- `ForgeSelf.Core` 与 `ForgeSelf.Abstractions` 不得引用插件。
- 宿主可以引用插件工程来排构建顺序，但必须 `ReferenceOutputAssembly="false"`。
- 带界面的插件必须有 `docs/feature-map/<插件 Id>.md`，选择器必须能在出处文件里找到。
- `CreateTodoAsync` 与待办执行记录的 `AppendAsync` 只能各有一处实现。含 `.Save(` 或 `.InsertAsync(` 的源文件数量不能超过 `scripts/agent-trust/baseline.json`。新的持久化写入先登记到 `scripts/agent-trust/persistence-writers.json`，再更新基线。
- 不要在 `Plugins/` 根目录丢散落的 `.cs`。
- AIAgent 计划契约（DTO 字段、`planFromWire`、`submit_plan` 的 required、会话状态字面量）由 `node scripts/check-agent-trust.cjs` 的 `trust.facade-contract` 对齐，缺一边即失败。
- 不要新增对话复述型注释，也不要新增 e2e 类选择器。基线在 `scripts/agent-trust/baseline.json`。

## 不要做的捷径

- 不要写一次性临时探针来代替上面的 CLI 或既有测试。
- 不要整库禁止注释，也不要把别的框架里对某个前端 API 的禁令抄进来。
- 不要为了“更适合智能体”重写一套平行应用框架。存量项目把坏模式收成会失败的检查。
