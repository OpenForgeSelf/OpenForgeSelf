---
id: PC-057
title: 同一终端会话 id 在列表、执行、读输出三接口间不同步
tags: [smart-terminal, session, pty, st-tools]
invariant: 同一个 sessionId 对 st_list_sessions、st_run_command、st_get_output 要么同时可见，要么同时不存在；不存在时后两个都返回 code=not_found。
status: guarded
first_seen: 2026-12-07
recurrences: []
cases: [2026-12-07-smart-terminal-pty-session-split]
signature:
  - {id: S1, kind: test, path: "ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/PtyAgentSessionConsistencyTests.cs"}
allowlist: []
guards:
  - {level: G1, path: "ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/PtyAgentSessionConsistencyTests.cs", status: active}
lens:
  - 这个会话 id 是命令闸（s-）还是真终端（p + 10 位十六进制）？列表、提交、读输出是不是同一份查找？
  - 命令里的分号和引号是在分类前按语句拆开，还是被粘进第一个 token 后整段当成未知写操作？
  - 写命令和高风险命令在 AskWrite 下是否仍然只入队、不执行，且 Agent 不能自批？
---
# PC-057 同一终端会话 id 在列表、执行、读输出三接口间不同步

> 本文件是「这一类问题」的唯一真源：规则、扫描方法、修法。事件经过在 case，不在这里。

## 1 不变量与诱因

界面「打开终端」登记的是 PTY 真终端（`PtySessionService`，id 形如 `p` + 10 位十六进制）。`st_list_sessions` / `st_run_command` / `st_get_output` 原先只查 V2 命令闸内存表（`TerminalSessionService._sessions`，id 形如 `s-`）。助手上下文把 PTY id 交给模型后，列表为空，读输出与再次提交都是 `会话不存在`。

分号还会把 `Get-Location;` 粘成一个 token，对不上只读名单，整段被 fail-safe 成写操作。

## 2 特征签名与扫描方法

现象：`st_list_sessions` 的 `data` 为空，但调用方手里有 `p` 开头的 sessionId；`st_get_output` 返回 `code=not_found`。扫描入口是 `PtyAgentSessionConsistencyTests`：先造一个活着的 PTY，再经三个工具函数断言同一 id。

## 3 Canonical fix

`TerminalSessionService.TryLivePty` 是三接口的唯一存在性判断。活着的 PTY 进入列表，提交和读块都走它；已退出或不存在则列表不含该 id，提交和读块都抛 `not_found`。只读命令原样写入该 PTY（引号和分号不改），写命令只入审批、不写管道。分类在拆语句之后取更严的一档。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
|------|------|----------|----------|
| G1 | `PtyAgentSessionConsistencyTests` | 智能终端测试 | 非 Windows 或无 ConPTY 时整段跳过 |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸 |
|------|------|------------|----------|
| 2026-12-07-smart-terminal-pty-session-split | 2026-12-07 | PTY id 列表为空、读输出 not_found | 否，首次 |
