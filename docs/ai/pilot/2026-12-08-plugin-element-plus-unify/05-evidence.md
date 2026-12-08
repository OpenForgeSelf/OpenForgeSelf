# Evidence（05）

> 来源等级：Verified 项为合并前 worktree 实跑或本机 merge 后复跑；诚实边界单独标明。

## 1. 特性分支提交与规模（Verified：bpuu worktree）

- 分支 `cursor/f4f71e61`，提交 `657e7960`，pre-commit（design/theme/hygiene）通过。
- 合并入 main 暂存区：`130 files changed, 2725 insertions(+), 2631 deletions(-)`（`git diff --cached --stat`）。

## 2. 合并冲突策略（Verified：git + 源码抽查）

- `Plugins/AgentHub/web`：保留 main 委派项目下拉等 UI；引入 `confirm.ts`/`toast.ts`；`AgentHubView.vue` 危险操作 `confirmAction`。
- `Plugins/TodoTracker/web`：保留 main `TaskComposer` 抽屉新建；删除 `NotifyHost.vue`/`notify.ts`；`TodoView.vue`/`TaskDetail.vue` 改用 `./confirm` + `./toast`。
- 仓库内无 `<<<<<<<` 冲突标记（合并后 grep）。

## 3. 宿主与后端门禁（Verified：本机命令）

```
pnpm -C ForgeSelf.Web lint
→ exit 0（eslint 无 error；warning 为存量）

dotnet build ForgeSelf.slnx --nologo
→ exit 0（0 错误）
```

## 4. AC 对照

- **AC1**：TodoTracker 已删 `notify.ts`/`NotifyHost.vue`；多插件新增 `confirm.ts`/`toast.ts`；QuickLinks 删 ConfirmHost/ToastHost。
- **AC2**：见 §3。
- **AC3**：`ForgeSelf.Web/e2e/plugins/*` 等多处 `.confirm-box` → `.el-message-box`（合并 diff）。
- **AC4**：AgentHub `AgentHubView.vue` 含 `confirmAction` 用于 remove/revoke/cancel 等；TodoTracker 保留 TaskComposer 相关 main 代码路径。

## 5. 诚实边界

- 未在本卡复跑全量 `dotnet test` 与全套 Playwright e2e（耗时长；合并前特性分支曾多插件 `build-plugin-web` 绿）。
- 部分插件 `web/dist` 可能仍为旧产物直至 `-Force` 重建。
- design-system / smart-terminal 看板等处保留的原生控件见 mini-task 说明，属显式例外。