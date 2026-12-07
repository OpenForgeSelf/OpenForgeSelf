---
feature: 043
task_kind: defect
risk:
  level: L2
expected_files:
  - ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/PtyAgentSessionConsistencyTests.cs
  - ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/PermissionClassifierTests.cs
  - Plugins/SmartTerminal/Services/TerminalSessionService.Pty.cs
  - Plugins/SmartTerminal/Services/TerminalSessionService.V2.cs
  - Plugins/SmartTerminal/Services/TerminalSessionService.cs
  - Plugins/SmartTerminal/Services/SmartTerminalToolFunctions.cs
  - Plugins/SmartTerminal/Services/PermissionClassifier.cs
  - Plugins/SmartTerminal/Services/Pty/PtySession.cs
  - Plugins/SmartTerminal/plugin.json
  - Plugins/SmartTerminal/web/package.json
rollback: 回退本批 SmartTerminal 改动并移除 PC-057 台账条目（仅文档侧）即可恢复旧双表行为。
---

# Mini-Task：智能终端 PTY 会话与 st_* 工具注册表统一（PC-057）

- **来源**：用户 2026-12-07 验收智能终端助手场景：`st_list_sessions` 空、`p*` sessionId 读输出 `not_found`；同日指令提交并合并 main。
- **Interaction Design**：无界面交互。行为变更在既有界面打开的 PTY 标签与右侧助手工具链：列表/执行/读输出对同一 `sessionId` 一致；写命令仍走界面审批。

## 背景

界面默认「打开终端」只登记 `PtySessionService`；`st_list_sessions` / `st_run_command` / `st_get_output` 原先只查 V2 命令闸表（`s-*` id）。助手上下文携带 PTY id 时出现「能提交假象、列表却空、读块 not_found」。

## 改动要点

- `TerminalSessionService.Pty.cs`：`TryLivePty`、PTY 块镜像、`ExecuteOnPty` + `OutputMark`/`SnapshotSince`。
- V2 列表/提交/历史/审批路径统一走 PTY 桥接。
- `PermissionClassifier.SplitStatements`；`StToolArgs` 工具入参规范化。
- 版本 2.2.1；PC-057 case + G1 测试 `PtyAgentSessionConsistencyTests`。

## Allowed / Forbidden

- **Allowed**：SmartTerminal 插件后端、对应 Api.Tests、043 功能文档一条、§11 问题类台账。
- **Forbidden**：改 plugin.json 冻结字段语义、新增绕过审批的 Agent 端点、停启用户 :51888 实例。

## 验收（AC）

- **AC1** `dotnet test --filter FullyQualifiedName~SmartTerminalTests` 全绿，含 PTY 三工具一致性测试（Windows ConPTY）。
- **AC2** `Get-Location; $PSVersionTable.PSVersion` 在 AskWrite 下判定只读放行；含写语句的组合命令仍 Ask。
- **AC3** PC-057 / case 索引与 `check-problem-classes` 通过。