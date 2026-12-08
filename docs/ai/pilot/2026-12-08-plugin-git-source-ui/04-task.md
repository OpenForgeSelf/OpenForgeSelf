---
task: 2026-12-08-plugin-git-source-ui
task_kind: feature
feature: 026
risk: { level: L1, triggers: [新增插件 HTTP 面、宿主执行 git 子进程], raised_by_agent: false }
expected_files: [ForgeSelf.Api/Controllers/PluginController.cs, ForgeSelf.Api/Plugins/Services/PluginHostTools.cs, ForgeSelf.Web/src/components/plugins/PluginSourcePanel.vue]
rollback: revert merge commit 04742067 及本批前端改动
---

# Agent Task

## Scope

见 mini-task.md。

### Allowed

- 后端：`PluginHostTools.cs`、`PluginController.cs`、`PluginSourceGitDto.cs`、`PluginSourceGitTests.cs`
- 前端：`PluginSourcePanel.vue`、`pluginApi.ts`、`types/plugin.ts`；插件管理相关视图与 `GithubBindDialog.vue`（`append-to-body`）；`PluginsPanel.test.ts` mock
- 文档：本目录 `mini-task.md`、本文件、`05-evidence.md`、`06-review.md`、`07-final-report.md`；feature 026 回写按钩子要求

### Forbidden

- 非 https 仓库协议、写入插件数据目录 `src/` 以外路径、未鉴权新 HTTP 面
- 混入无关改动（`OutboundSocketResilience*`、`components.d.ts` 自动生成、troubleshooting 草稿等）
- 停/启/杀用户宿主进程；删库或清用户插件数据目录

## 验证

PluginSourceGitTests 4/4；Api 增量编译 exit 0。