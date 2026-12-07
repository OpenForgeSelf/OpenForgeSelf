---
id: 2026-12-07-smart-terminal-pty-session-split
title: 智能终端 PTY 会话列表为空，读输出却报会话不存在
pc: PC-057
severity: P1
evidence: Verified
---
# Case：2026-12-07 智能终端 PTY 会话列表为空，读输出却报会话不存在

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC，不复述。

## 1 现象

助手对界面打开的真终端 `p04bbf97810` 调用 `st_list_sessions` 得到 `{"success":true,"data":[]}`。`st_get_output` 与再次 `st_run_command` 返回 `{"success":false,"error":"会话不存在","code":"not_found"}`。同一时刻有的调用像是认识这个 id，有的不认识。

## 2 复现红灯

`PtyAgentSessionConsistencyTests` 在修复前：PTY 已创建，`st_list_sessions` 的 data 不含该 id，`st_run_command` / `st_get_output` 为 `not_found`。修复后同一测试在本机 PowerShell 真终端上通过（2026-12-07，会话 `pf1f5573d31`，cwd 为当前用户主目录）。

## 3 根因（5 Whys + 第 6 问）

1. 为什么读输出说会话不存在？→ 查找只查 V2 表，id 是 PTY。
2. 为什么列表是空的？→ 列表用的是同一张 V2 表。
3. 为什么助手拿着 PTY id？→ 界面默认「打开终端」只登记 `PtySessionService`，上下文把这个 id 写进提示。
4. 为什么 `Get-Location; $PSVersionTable.PSVersion` 会被当成要审批？→ 分号粘在 token 上，对不上只读名单，整段 fail-safe 成写。
5. 为什么三接口会一半认识、一半不认识？→ 存在性没有单一入口，PTY 活着时 V2 表仍是空的。
- **第 6 问：** 真终端和命令闸是后加的两条并行实现，工具层没有测试把「界面正在用的那种 id」送进三个工具。

## 4 同类扫查命中表

| 位置 | 同根因？ | 处置 |
|------|----------|------|
| `TerminalSessionService.ListOpenSessions` / `SubmitCommand` / `ListBlocks` | 是 | 已改走 `TryLivePty` |
| `PermissionClassifier.Classify` 对 `;` 不分句 | 是（同一用户命令被误判为写） | 已按语句取更严决策 |
| 其他插件的会话列表 | 否 | 无第二份终端注册表 |

## 5 修复与被否方案

按 PC-057 canonical fix。否决「助手改去新建一条 V2 会话」：用户眼前的终端就是这条 PTY，换 id 对不上屏幕。

## 6 重构提案与结论

R1：在 `TerminalSessionService` 内把 PTY 接进同一查找，不改公共契约。不把 PTY 字节流并进 V2 壳进程（那是另一条执行模型）。

## 7 守卫落地

G1：`ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/PtyAgentSessionConsistencyTests.cs`，active。

## 8 逃逸分析

N/A 首次。

## 9 基建改进

三接口一致性与引号/分号原样下发有了真终端回归，不再只覆盖 `s-` 命令闸会话。

## 10 复用赋能

再给智能终端加一种会话（分屏、SSH 真终端）时，先问 lens：列表、提交、读输出是否同一个查找。

## 11 证据

| 结论 | 等级 | 出处 |
|------|------|------|
| 修复后列表含 `pf1f5573d31`，`Get-Location` 回显含用户主目录路径片段，写命令 `awaiting_approval`，关闭后三接口同时 `not_found` | Verified | `dotnet test --filter PtyAgentSessionConsistencyTests.PTY` 2026-12-07 通过 |
