# 00 · 仓库理解 — sems Git 远端同步

任务卡：`docs/02-features/103-sems-git-remote-sync.md`（本卡）；worktree `wt-git-remote-sync`（分支 `feat/sems-git-remote-sync`，基线 main@7957ba1f）。

## 相关落点（已读码核实）

| 落点 | 现状 |
| --- | --- |
| `Plugins/Sems/Services/GitStatusService.cs` | 只读状态（porcelain v2 -z --branch）；`ParseHeader` 已解析 branch.oid/branch.head，**丢弃 branch.upstream / branch.ab**（ahead/behind 数据已在 stdout 里，只差解析） |
| `Plugins/Sems/Services/GitBranchService.cs` | 写操作模式范本：`Execute`（参数列表传参 / 双流异步读 / 超时 kill 整树）+ 操作后回读列表 + `GitBranchErrors.Classify` |
| `Plugins/Sems/Controllers/ProjectsController.cs` | git 端点集中于此（GET status / branches CRUD / commits），`SemsResult` → HTTP 映射 |
| `Plugins/Sems/SemsPlugin.cs` | 服务注册（AddScoped）+ 工具注册（本轮不加工具） |
| `Plugins/Sems/web/src/gitApi.ts` | 前端封装：解封 data / 设计内不可用透传 / 分支写操作 unwrapBranchOp |
| `Plugins/Sems/web/src/workbench/views/ProjectGitView.vue` | Git 页签（改动/分支管理）；头部 git-meta 行是 ↑↓ 徽标落点 |
| `Plugins/Sems/web/src/confirmOps.ts` | `runWithConfirm`：二次确认编排，push 确认复用 |
| 测试 | 后端 `ForgeSelf.Api.Tests/Plugins/Sems/`；前端 `gitApi.spec.ts`（vi.mock http）+ `pnpm -C Plugins/Sems/web test` |

## 约束

- 不加 MCP 工具（分支写操作同样无工具；e2e 对 23 个工具有枚举断言，不动）。
- git CLI 参数列表传参、不经 shell；零 shell 注入面。
- 插件只引 Core + Abstractions（无新依赖）。
- 存量：`wt-sems-git-panel` 有一套未提交的 048 旧版实现（与 main 同名不同内容），本卡不动它，待用户处置。
