---
feature: 103
task_kind: feature
risk: { level: L1, note: 契约纯加字段 + 新增端点/UI，无破坏性变更；push 属对外写但强制二次确认，超时防挂起兜底 }
expected_files:
  - Plugins/Sems/Services/GitStatusService.cs
  - Plugins/Sems/Services/GitRemoteService.cs
  - Plugins/Sems/Controllers/ProjectsController.cs
  - Plugins/Sems/SemsPlugin.cs
  - Plugins/Sems.Tests/GitStatusParserTests.cs
  - Plugins/Sems.Tests/GitRemoteServiceTests.cs
  - Plugins/Sems/web/src/gitApi.ts
  - Plugins/Sems/web/src/confirmOps.ts
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.vue
  - Plugins/Sems/web/src/gitApi.test.ts
  - Plugins/Sems/web/package.json
  - Plugins/Sems/plugin.json
  - ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs
  - Plugins/Sems/docs/05-git-remote-requirements.md
  - Plugins/Sems/TODO.md
  - docs/02-features/103-sems-git-remote-sync.md
  - docs/ai/pilot/2026-12-09-sems-git-remote-sync/
rollback: 独立 worktree 分支 feat/sems-git-remote-sync 未合入 main；回滚 = 弃分支（git worktree remove --force + git branch -D），零共享状态残留
---

# 04 · 任务 — sems Git 远端同步

## Objective

「改动」页签头部补齐远端视角：↑N ↓M 待同步计数（porcelain v2 头零新进程解析）+「N 项待提交」聚合徽标；
fetch / pull --ff-only / push（二次确认 + 无上游自动首推）三操作，操作后回读刷新（详见 02-spec）。

## Scope

### Allowed（03-plan「Files To Change」全集，不得扩）

| 组 | 文件 |
| --- | --- |
| A 后端服务（4） | `Plugins/Sems/Services/GitStatusService.cs`、`Services/GitRemoteService.cs`（新）、`Controllers/ProjectsController.cs`、`SemsPlugin.cs` |
| B 后端测试（3） | `Plugins/Sems.Tests/GitStatusParserTests.cs`、`GitRemoteServiceTests.cs`（新）、`ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs`（仅构造适配第 4 参） |
| C 前端（5 + 版本 2） | `web/src/gitApi.ts`、`confirmOps.ts`、`workbench/views/ProjectGitView.vue`、`gitApi.spec.ts→gitApi.test.ts`（改名）、`web/package.json`；`plugin.json` / `web/package.json` 版本 1.5.0→1.6.0 |
| D 文档（4 类） | `Plugins/Sems/docs/05-git-remote-requirements.md`（新）、`docs/02-features/103-sems-git-remote-sync.md`（新）、`Plugins/Sems/TODO.md`、本 pilot 目录 00-07 |

### Forbidden（越界即打回）

- 不加 MCP 工具、不动 `ToolExtensions.cs`（维持 24 个）。
- 不做 stage/unstage/commit/discard、diff、merge/rebase 策略、远端管理（增删 remote）。
- 不动其它插件、宿主 src、AGENTS.md；不 push git；不动旧 worktree（wt-sems-git-panel 由用户另令处置）。
- 不改 03/04 既有契约语义与既有测试断言（SemsControllerTests 仅补构造参数）。

## 任务分解

| # | 任务 | 产物 | 状态 |
| --- | --- | --- | --- |
| T1 | worktree + pre-flight（00-04） | 本目录 + worktree feat/sems-git-remote-sync | ✅ |
| T2 | 后端：契约增量 + GitRemoteService + 3 端点 + 注册 | GitStatusService.cs / GitRemoteService.cs / ProjectsController.cs / SemsPlugin.cs | ⬜ |
| T3 | 后端单测 | GitStatusParserTests 扩展 + GitRemoteServiceTests 新建 | ⬜ |
| T4 | 前端：gitApi + ProjectGitView + 测试 | gitApi.ts / gitApi.test.ts / ProjectGitView.vue / confirmOps.ts | ⬜ |
| T5 | 验证：build + Sems 测试子集 + vitest + lint | 05-evidence.md | ⬜ |
| T6 | 收尾：05 需求文档 + 103 特性卡 + 06/07 + TODO | 文档四件 | ⬜ |

## 风险与预案

- push 触发凭据交互 → 子进程注入 `GIT_TERMINAL_PROMPT=0` 防挂起 + 120s 超时兜底；认证失败给中文引导。
- e2e 工具枚举断言 → 不加工具，枚举不变。
- 旧 worktree（wt-sems-git-panel）未提交实现 → 本卡不碰，待用户处置（2026-12-09 已由用户下令删除）。
