# Mini Task — 工具调用目的 `_purpose` 单源注入/剥离 + 审计落库

> Task ID：2026-12-09-tool-purpose-audit｜轻量形态｜risk: L1（Abstractions 新增可选字段 + 三处接入，兼容性新增无破坏）

## Intent

智能体执行任务时审计链路只能回答「做了什么 + 执行了什么命令」（`AgentSessionEvent` append-only 事件流：`tool/call`/`tool/result` 按 CallId 配对 + Run 收据），无法回答「为什么调这个工具」。需求：在所有工具参数 schema 注入可选 `_purpose`（一句话调用目的），执行前剥离不透传，随审计轨迹落库，前端工具卡可见。

## Spec

- `ForgeSelf.Abstractions` 新增 `ToolPurpose` 单源：`InjectSchema`（向 object schema 注入可选 `_purpose`）/ `Extract`（从入参剥离并提取目的，截断 200 字）。
- `ToolExecution` 新增可选 `Purpose` 字段（兼容性新增）。
- AIAgent 循环：暴露给模型的 schema 统一注入（`MafTaskLoopAgent`）；`RegistryToolFunction` 执行前提取/剥离，Purpose 转存六闸门；`tool/call` 日志保留原始入参（审计侧可提取）。
- 投影：`ChatToolCallTrace.Purpose`；前端工具卡展开显示「目的」节，live 轨迹同步透传。
- McpCenter：`universal_tool` 定义加顶层 `_purpose`，顶层+嵌套两路提取剥离（不触发 dropped 告警）；`list_tools` 枚举出口（宿主+外部工具 schema）注入。

## Interaction Design

前端工具卡（`BlockRenderer.vue`）展开后新增「目的」只读节，展示本次调用的 `_purpose` 文本；无新增交互控件。

## Plan / Allowed

- Allowed：`ForgeSelf.Abstractions/ToolPurpose.cs`（新增）、`ToolPipeline.cs`、Abstractions.Tests 新增契约测试、`Plugins/AIAgent/MafLoop/*`、`Plugins/AIAgent/Models/ChatModels.cs`、`Plugins/AIAgent/Services/AIAgentProjectionService.cs`、`Plugins/AIAgent/web/src/*`（toolEvents/types/agentBridge/BlockRenderer）、`Plugins/McpCenter/Services/{UniversalToolForwarder,ListToolsToolFunction}.cs`、Api.Tests 新增测试。
- Forbidden：不改 `ToolParamGuard`、审批链、SessionEvent record 结构；不动其它插件域；不推 git。

## Task

1. Abstractions 单源 helper + ToolExecution.Purpose。
2. AIAgent 循环接入（注入/剥离/投影）。
3. McpCenter 网关接入（universal_tool 顶层/嵌套 + list_tools 出口）。
4. 前端轨迹透传 + 工具卡「目的」节。
5. 测试：Abstractions 契约 15 用例 + Api 循环/投影/网关 6 用例 + 受影响面回归。

## 验收标准

- AC1：`dotnet build ForgeSelf.slnx --nologo` 0 错误。
- AC2：Abstractions 15 新用例 + Api 6 新用例全绿。
- AC3：受影响面回归（UniversalToolForwarder/AIAgentProjection/MafTaskLoopAgent/ListTools/MafApprovalLoop/SearchTools）80 用例全绿。
- AC4：AIAgent web vitest 311 全绿；`pnpm -C ForgeSelf.Web lint` 0 error。
- AC5：目标工具执行参数不含 `_purpose`（剥离验证）；tool/call 日志与投影轨迹含目的。
