# Mini-Task：记忆内置第二大脑 · 阶段 0 MVP

- **卡**：用户指令（2026-12-07～08）在 **memory-system** 内建工作脉络，不另开插件；MVP 后合入 main 并交接文档。
- **需求真源（长期）**：`docs/02-features/014-second-brain-handoff.md`、`docs/01-architecture/second-brain.md`
- **Interaction Design**：`/memory` 双页签「长期事实 | 工作脉络」；脉络侧列表 + 详情 + 对话框（打开 / 追加片段 / 收束）。主题 token 沿用 `MemoryView` 既有 `--border-default` / `--el-*`。

## 范围

- **Allowed**：`memory-system` 表与工具、REST、`IMemoryService` 扩展、AI 开场注入、`ForgeSelf.Web` 脉络页、`sems_git_log`、单测。
- **Forbidden**：`case-file` 插件、`memory_consolidate` 实现、Scope 落库（阶段 1）、向量库、对话全文入库。

## 验收对照

- AC1 脉络 open → add_clip（脱敏）→ settle 写入事实，`Source=memory:thread:{id}`
- AC2 `BuildContextPromptAsync` 同时返回事实块与脉络块
- AC3 六个 `memory_thread_*` 工具注册唯一
- AC4 `sems_git_log` 未登记 `root` 返回失败
- AC5 文档交接页可脱离分支接续（handoff + 014 更新）