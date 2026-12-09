---
feature_key: F103
feature_no: 103
status: implemented
last_updated: 2026-12-09
aliases: ["103-sems-git-remote-sync"]
---

# 103 · Sems Git 远端同步（fetch / pull / push + ↑↓ 计数）

sems 项目工作台「Git」栏补齐远端视角：分支旁 `↑N ↓M`（待推送/待拉取）、「N 项待提交」聚合徽标；
新增**获取（fetch）**、**拉取（pull --ff-only，仅快进）**、**推送（push，二次确认，无上游自动首推）**三操作，
操作后自动回读刷新。零新 git 进程即可出计数（porcelain v2 头原本就带，此前被丢弃）。

需求真源：`Plugins/Sems/docs/05-git-remote-requirements.md`；工件链：`docs/ai/pilot/2026-12-09-sems-git-remote-sync/`。

## 验收总览

能在本机造出来的状态都有测试或日志，等级为 Verified；UI 像素级走查未执行，标 Unknown，不写成已验证。

| 编号 | 判定 | 证据 |
| --- | --- | --- |
| AC1 契约加 upstream/ahead/behind + 头解析（有/无上游/detached） | Verified | `Plugins/Sems.Tests` 109/109 全绿 |
| AC2 ↑↓ 徽标 + 待提交徽标渲染 | Unknown（待用户 UI 验收） | vitest 1447 全绿（语义层）；像素走查未做 |
| AC3 fetch/pull/push 端点 + 错误全分类 | Verified | `GitRemoteServiceTests` 分类表 + bare 远端双 clone 集成回路 |
| AC4 push 二次确认（取消零请求） | Unknown（待用户 UI 验收） | confirmOps 既有模式复用 |
| AC5 防挂起（GIT_TERMINAL_PROMPT=0 + 60/120s 超时） | Verified | 实现内注入，错误分类含超时路径 |
| AC6 MCP 工具零新增（维持 24） | Verified | ToolExtensions 零改动；main 断言 23 已陈旧（见 Sems TODO） |

## 非目标

stage/commit/discard、diff、merge/rebase 策略、远端管理、MCP 工具（维持 03/04 口径）。
