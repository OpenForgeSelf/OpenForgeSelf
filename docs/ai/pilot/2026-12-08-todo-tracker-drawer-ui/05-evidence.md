# Evidence（05）

来源等级：除注明外 Verified（2026-12-08，主仓 main 合并前 / worktree ejsj 开发期实测）。

## AC1 插件构建

- `pwsh scripts/build-plugin-web.ps1 -Plugin TodoTracker`（main worktree，合并暂存后）→ exit 0；
  日志末尾：`index.js  116185 bytes`、`style.css  79707 bytes`、`✓ built in 1.35s`（Verified）。

## AC2 e2e 适配

- 变更文件：`ForgeSelf.Web/e2e/plugins/todo-tracker/todo-tracker.spec.ts`、`todo-tracker.live.spec.ts`
  （按钮「新增」、`task-composer`、无项目档案文案）；本卡未在本机跑完整 Playwright 套件（环境未起 publish 链），以 diff + 开发期浏览器走查替代（Partial）。

## AC3 / AC4 dev-stack

- `scripts/dev-stack.ps1` 新增 `[string]$InstanceId = 'dev-stack'` 并传入 `FORGESelf_INSTANCE_ID`；
  合并 main 时与既有 `[string]$OpenPath = '/'` 同处 `param` 块，无删参（Verified，见合并冲突解决 diff）。

## 开发期 UI 走查（worktree ejsj）

- `pwsh scripts/dev-stack.ps1 -BackendPort 7311 -FrontendPort 7411 -InstanceId ejsj-todo-ui -PluginsDir .temp/todo-plugins`
  → `/todo`：点「新增」→ 填标题 → 创建 → 详情缺项展开、「更多」摘要；与用户常驻 51888/7301 实例隔离（Verified，会话记录）。

## 冒烟（环境限制）

- `dotnet test ForgeSelf.slnx --filter Category=Smoke` → Core.Tests 段「已通过! … 通过: 9」后，
  Api 工程 MSB3027（ForgeSelf.Core.dll 被运行中 .NET Host 锁定）；**判责**：本机已有宿主进程占用输出目录，非本批代码回归（环境性，Partial）。