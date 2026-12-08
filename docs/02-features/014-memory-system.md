---
feature_key: F014
feature_no: 014
status: implemented
last_updated: 2026-12-08
aliases: ["014-memory-system"]
---

# 014 · 记忆系统（Memory System）

> 状态：事实层 + **阶段 0 脉络 MVP** 已落地；阶段 1–3 与整理队列见 [`014-second-brain-handoff.md`](014-second-brain-handoff.md)  
> 最后更新：2026-12-08

## 概述

**记忆系统 = 长期事实 + 工作脉络（内置第二大脑）**，同一插件 `memory-system`、同一库（MemorySystem）。事实：CRUD、分类、`memory_*` 工具。脉络：**阶段 0 已落地** `memory_thread_*`、REST、`/memory` 页签；收束写入事实表。不保存整段聊天记录（`LongTermMemoryGuard`）。完整需求与待办：[交接文档](014-second-brain-handoff.md)。

## 范围维度（召回用）

实体与 DTO 已含（2026-11 起）：

| 字段 | 含义 |
|------|------|
| `BotId` | 按助手隔离；空 = 所有助手可见 |
| `ProjectId` / `WorkspacePath` | 项目维度；检索时与「项目字段为空的共享记忆」并集（见 `MemoryServiceXCode.ApplyDimensionFilter`） |

**规划中的 `Scope` 枚举**（Global / Project / Subject）：见第二大脑架构文阶段 1；落地后共享记忆仅 `Scope=Global`。

## 助手工具

| 工具名 | 说明 |
|--------|------|
| `memory_relevant` | 按 query 检索相关记忆（开场已与脉络简报合并，见 `BuildContextPromptAsync`） |
| `memory_add` / `memory_search` / `memory_update` / `memory_correct` / `memory_delete` / `memory_stats` | 事实 CRUD 与统计 |
| `memory_thread_*`（MVP） | `open` / `search` / `get` / `add_clip` / `settle` / `link`：工作脉络与片段，收束写 `Memory` |
| `memory_consolidate`（阶段 2） | 主动触发会话事实整理入队 |

## 自动整理（现状 vs 目标）

| 项 | 现状 | 目标（阶段 2） |
|----|------|----------------|
| `AutoExtractAndSaveMemoriesAsync` | 拒绝原始聊天 dump | 同左 |
| `ExtractMemoriesWithAIAsync` | **固定返回空列表** | 真实模型提取 + 范围标注 |
| 触发 | 无统一入口 | 回合收束入队 + `memory_consolidate` 工具 |
| 后台 | 无 | 插件内队列 + 单飞 worker |

## 代码落点

| 层 | 文件 |
|----|------|
| 契约 | `IMemoryService.cs`、`MemoryDtos.cs`、**`MemoryThreadDtos.cs`** |
| 控制器 | `MemoryController.cs`（含 `threads/*`） |
| 服务 | `MemoryServiceXCode.cs`（partial）、**`MemoryServiceThreads.cs`**、`MemoryIntegrationService.cs` |
| 工具 | **`MemoryThreadToolFunctions.cs`**、`MemoryThreadClipGuard.cs` |
| 插件入口 | `MemorySystemPlugin.cs` |
| 前端 | `ForgeSelf.Web` → `MemoryView.vue`、`MemoryThreadsPanel.vue` |

## 核心 API（`api/memory`）

| 方法 | 路由 | 说明 |
|------|------|------|
| POST | `/search` | 关键词检索 |
| POST | `/relevant` | 相关检索 |
| GET/POST/PUT/DELETE | `/{id}` | 条目 CRUD |
| GET/POST/PUT/DELETE | `/categories[/{id}]` | 分类 |
| GET | `/stats` | 统计 |

## 脉络（内置第二大脑）

- **不另开插件**；表 `ContextThread` / `ThreadClip` 与 `Memory` 共用 ConnName **MemorySystem**。
- 收束：`memory_thread_settle` → `CreateAsync` / `CorrectAsync`，`Source = memory:thread:{threadId}`。
- UI：`/memory` 页签「工作脉络」（已实现）。
- REST（已实现，封套 `{ success, data }`）：

| 方法 | 路由 |
|------|------|
| POST | `api/memory/threads/open` |
| POST | `api/memory/threads/search` |
| GET | `api/memory/threads/{id}` |
| POST | `api/memory/threads/clips` |
| POST | `api/memory/threads/settle` |
| POST | `api/memory/threads/link` |
| POST | `api/memory/threads/{id}/archive` |

明细与阶段 1–3 需求见 [014-second-brain-handoff.md](014-second-brain-handoff.md)。