# 014 附 · 第二大脑需求与交接（内置 memory-system）

> **文档真源**：愿景与分期见 [`01-architecture/second-brain.md`](../01-architecture/second-brain.md)；功能索引见 [`014-memory-system.md`](014-memory-system.md)。  
> **本页**：可脱离会话/分支继续开发的**需求 + 实现对照 + 待办**（2026-12-08 交接）。  
> **代码落点**：`memory-system` 插件 + `ForgeSelf.Abstractions` 契约 + `ForgeSelf.Web` `/memory` 页签 + `AIAgent` 开场注入 + `sems_git_log`。

---

## 1. 产品结论（已拍板）

| 决策 | 内容 |
|------|------|
| 落点 | **仅** `memory-system`，路由 `/memory`，**不**另建 case-file / second-brain 插件 |
| 存储 | `Memory` + `ContextThread` + `ThreadClip` 同库 **MemorySystem** |
| 对象 | **事实（Memory）** + **脉络（Thread）** + **片段（Clip）** |
| 召回 | 开场：`BuildContextPromptAsync` = 相关事实 + **最多 3 条**脉络简报 |
| 废弃 | 独立 `CaseFile` / `ICaseFileService` / `case_*` 路线 |

---

## 2. 阶段交付与实现状态

| 阶段 | 需求摘要 | 实现状态（2026-12-08） |
|------|----------|-------------------------|
| **0 MVP** | 脉络表、`memory_thread_*`、收束写事实、REST、`/memory` 脉络页签、开场召回、`sems_git_log` | **已完成**（见 §4） |
| **1** | `Scope`（Global/Project/Subject）落库；对象键；按现场**分段**召回 | **未做** |
| **2** | 整理队列、单飞 worker、`memory_consolidate`、回合收束入队 | **未做**（设计见架构文 §6） |
| **3** | 与会话、待办轻量挂接（不灌全文日志） | **未做** |

阶段 0 **验收测试**（可复跑）：

```powershell
dotnet test ForgeSelf.Api.Tests\ForgeSelf.Api.Tests.csproj --nologo --filter "FullyQualifiedName~MemoryThreadMvpTests|FullyQualifiedName~SemsGitLogToolTests"
```

---

## 3. 数据模型

### 3.1 表（XCode，`Plugins/MemorySystem/Data/Model.xml`）

| 表 | 用途 |
|----|------|
| `Memory` | 长期事实（含 `BotId` / `ProjectId` / `WorkspacePath`） |
| `MemoryCategory` | 分类 |
| `ContextThread` | 工作脉络：`Title`、`SubjectKey`、`WorkspacePath`、`Status`、`Hypothesis`、`Conclusion`、`MemoryId`、`TodoTaskKey`… |
| `ThreadClip` | 片段：`ThreadId`、`SourceKind`、`Ref`、`Excerpt`、`Note` |

脉络状态 `MemoryThreadStatus`：`Open` → `Active`（有片段后）→ `Settled` → `Archived`。

### 3.2 片段来源种类（`MemoryThreadClipKinds`）

`terminal` | `git` | `monitor` | `todo` | `note` | `chat`

### 3.3 脱敏与长度

- 实现：`Plugins/MemorySystem/Services/MemoryThreadClipGuard.cs`（密钥形态替换、摘录上限 **2000** 字）。

---

## 4. 阶段 0 已实现清单

### 4.1 契约（`ForgeSelf.Abstractions`）

- `MemoryThreadDtos.cs`：脉络/片段 DTO 与请求类型、`MemoryContextPromptDto`。
- `IMemoryService` 扩展：`OpenThreadAsync`、`SearchThreadsAsync`、`GetThreadAsync`、`AddThreadClipAsync`、`SettleThreadAsync`、`LinkThreadAsync`、`ArchiveThreadAsync`、`GetRelevantThreadBriefsAsync`、`BuildContextPromptAsync`。

### 4.2 服务与工具（`Plugins/MemorySystem`）

| 文件 | 职责 |
|------|------|
| `Services/MemoryServiceThreads.cs` | 脉络业务 + `BuildContextPromptAsync` |
| `Services/MemoryThreadToolFunctions.cs` | 6 个 `memory_thread_*` 工具 |
| `Services/MemoryThreadClipGuard.cs` | 片段脱敏 |
| `MemorySystemPlugin.cs` | 注册工具 + 建表含 `ContextThread` / `ThreadClip` |

**助手工具（插件 v1.2.0）**

| 工具 | 必填参数 | 说明 |
|------|----------|------|
| `memory_thread_open` | `title` | 打开脉络 |
| `memory_thread_search` | — | `keyword`/`query`、`subjectKey`、`workspacePath`、`status`、分页 |
| `memory_thread_get` | `threadId` | 详情含片段列表 |
| `memory_thread_add_clip` | `threadId`, `sourceKind`, `excerpt` | 脱敏后入库 |
| `memory_thread_settle` | `threadId`, `conclusion` | 默认 `writeToMemory=true`，`Source=memory:thread:{id}` |
| `memory_thread_link` | `threadId` | 可选 `memoryId`、`todoTaskKey` |

### 4.3 HTTP API（`MemoryController`，前缀 `api/memory`）

统一封套：`{ "success": true, "data": … }` 或 `{ "success": false, "error": "…" }`。

| 方法 | 路由 | 请求体 / 说明 |
|------|------|----------------|
| POST | `threads/open` | `OpenMemoryThreadRequest` |
| POST | `threads/search` | `MemoryThreadSearchRequest` |
| GET | `threads/{threadId}` | 详情 + `clips` |
| POST | `threads/clips` | `AddMemoryThreadClipRequest` |
| POST | `threads/settle` | `SettleMemoryThreadRequest` |
| POST | `threads/link` | `LinkMemoryThreadRequest` |
| POST | `threads/{threadId}/archive` | 归档 |

鉴权：与既有 `api/memory` 相同（宿主令牌中间件）。

### 4.4 AI 开场召回（`Plugins/AIAgent/Services/AIAgentService.cs`）

- 挂载 `memory_relevant` 或任一 `memory_thread_*` 时触发。
- 优先 `ctx.Get<IMemoryService>().BuildContextPromptAsync`（事实块 + 脉络块）；无 L1 契约时回退 `memory_relevant` 工具路径。

### 4.5 前端（`ForgeSelf.Web`）

- `views/MemoryView.vue`：页签 **长期事实** | **工作脉络**。
- `components/MemoryThreadsPanel.vue`：列表、详情、打开、追加片段、收束。
- `services/memoryApi.ts`、`types/memoryThread.ts`。

### 4.6 SEMS 取证增强

- 工具 `sems_git_log`：`root`（须已登记）、`branch`（默认 `HEAD`）、`skip`/`limit`（limit 封顶 200）。
- 实现：`Plugins/Sems/ToolExtensions.cs`；`plugin.json` 工具数 **24**。

---

## 5. 阶段 1–3 需求（待实现）

### 5.1 阶段 1 · 范围与分段召回

- 在 `Memory`（及必要时脉络）增加 **`Scope`** 字段：Global / Project / Subject。
- `SubjectKey` 与 Scope 语义对齐文档 [`second-brain.md`](../01-architecture/second-brain.md) §6。
- `BuildContextPromptAsync` / 检索：按当前 `botId`、`workspacePath`、可选 **scope** 分段召回，避免一次灌入过长上下文。
- **验收建议**：单测覆盖 Scope 过滤；HTTP 契约扩展不破坏现有字段（可选字段优先）。

### 5.2 阶段 2 · 记忆整理

- 新工具 **`memory_consolidate`**（参数：范围、是否强制、会话 id 等——实现前写 ADR 或本节补丁）。
- **队列**：插件内持久队列 + **单飞** worker，避免并发整理同一范围。
- **触发**：① 会话回合终态（经 `AIAgent` Abstractions 提供**脱敏**摘录，非全文）；② 用户/助手主动 `memory_consolidate`。
- **实现前置**：`ExtractMemoriesWithAIAsync` 现为**空实现**，需真实提取 + 与 Scope 合并策略。
- **明确不做（MVP 已遵守）**：整段聊天记录入库、自动订阅全量终端/监控事件总线。

### 5.3 阶段 3 · 轻量挂接

- 脉络 `TodoTaskKey` 与待办插件只读互链（UI 或深链即可，无需复制任务正文）。
- 会话侧：可选「建议收束脉络」提示，不自动 settle。
- 仍禁止：跨插件全自动采集每条命令。

---

## 6. 测试与质量债

| 项 | 状态 |
|----|------|
| `MemoryThreadMvpTests` / `SemsGitLogToolTests` | 已有 |
| 脉络 **e2e** / `feature-map` 冒烟规格 | **未写**（改 UI 时应补 Playwright） |
| `MemoryServiceThreads` 归档、link 边界 | 可补单测 |
| 全量 `ForgeSelf.slnx` build | worktree 需完整还原 + AgentHub RuntimeWorker；与记忆改动无硬耦合 |

---

## 7. 关键文件索引（便于 grep）

```
ForgeSelf.Abstractions/MemoryThreadDtos.cs
ForgeSelf.Abstractions/IMemoryService.cs
Plugins/MemorySystem/Services/MemoryServiceThreads.cs
Plugins/MemorySystem/Services/MemoryThreadToolFunctions.cs
Plugins/MemorySystem/Controllers/MemoryController.cs
Plugins/AIAgent/Services/AIAgentService.cs  # BuildMemoryPromptAsync
ForgeSelf.Web/src/views/MemoryView.vue
ForgeSelf.Web/src/components/MemoryThreadsPanel.vue
docs/01-architecture/second-brain.md
```

---

## 8. 接续开发建议流程

1. 读架构文 §7 确认阶段目标 → 本页 §5 拆卡。  
2. 动 `IMemoryService` / 工具名 / 表结构前：影响面分析 + 破坏性变更走 **ADR**。  
3. 实现后：补单测；阶段 0 回归跑 §2 过滤测试。  
4. UI 变更：补 e2e 或更新 `docs/feature-map/memory-system.md`。

---

## 9. 历史备注

- 开发曾在 git worktree `feat/memory-second-brain` 进行，已要求合入 `main` 后删除 worktree/分支；**以 `main` + 本目录文档为准**，勿依赖 Cursor 侧计划文件名。