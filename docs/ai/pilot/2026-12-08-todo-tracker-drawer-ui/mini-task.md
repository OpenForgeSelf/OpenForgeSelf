---
feature: 005
task_kind: feat
risk:
  level: L2
gate2: { mode: user, at: 2026-12-08, decision: "用户指令「搞完提交」「合并到main」即放行" }
gate3: { mode: agent, at: 2026-12-08 }
expected_files:
  - Plugins/TodoTracker/web/src/components/TaskComposer.vue
  - Plugins/TodoTracker/web/src/TodoView.vue
  - Plugins/TodoTracker/web/src/components/TaskDetail.vue
  - Plugins/TodoTracker/web/src/components/TaskDrawer.vue
  - Plugins/TodoTracker/web/src/store.ts
  - Plugins/TodoTracker/plugin.json
  - ForgeSelf.Web/e2e/plugins/todo-tracker/todo-tracker.spec.ts
  - scripts/dev-stack.ps1
rollback: "git revert <merge-commit>（TodoTracker 1.2.2 UI 与 dev-stack 参数，可整批回退）"
writeback: { feature_doc: 005-todo-tracker.md, reason: "交互口径：顶栏新增→抽屉创建；详情先读后改、缺项展开" }
---

# Mini-Task：TodoTracker 抽屉新建与详情渐进披露（v1.2.2）

- **卡**：无看板卡；worktree ejsj / 分支 `cursor/a5a43bc3`，用户链「待办交互优化」→「搞完提交，先不合并」→「合并到main」
- **授权**：用户 2026-12-08 指令
- **分支**：`cursor/a5a43bc3` 合入 `main`

## Interaction Design

有界面交互（dev-stack 独立实例 + 浏览器走查）：
- 顶栏仅「新增」；点击打开右侧 `TaskDrawer`，内嵌 `TaskComposer`（标题/项目/优先级/备注/目标；正文·验收·验证可折叠）。
- 创建成功后关闭 Composer、选中该条并留在 `TaskDetail`：项目+工作内容常显；缺四栏时工作内容表单展开；备注/范围/下发/记录收在「更多」且每行带摘要；删除在底部。
- 无项目档案时不展示下拉占位 `0`，改为说明文案。

## AC

- **AC1** 插件前端可构建（`build-plugin-web.ps1 -Plugin TodoTracker`），版本 1.2.2。
- **AC2** e2e 选择器/文案与「新增 + task-composer」一致。
- **AC3** `dev-stack.ps1` 支持 `-InstanceId` 与 main 既有 `-OpenPath` 并存。
- **AC4** 合并入 main 时 `scripts/dev-stack.ps1` 冲突已人工合并（两参数均保留）。