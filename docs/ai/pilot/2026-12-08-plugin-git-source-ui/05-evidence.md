# 05 Evidence — 插件 Git 源码 UI

> 阶段：Stage 7｜每项标注来源等级：Verified / Inferred / Unknown。

| AC | 结果 | 证据（来源等级） |
| --- | --- | --- |
| AC1 | Pass | `PluginSourceGitTests.SaveSource_RejectsNonHttps_AndKeepsNothing` / `SaveSource_RoundTripsHttps_AndClearRemovesIt`（Verified，2026-12-08） |
| AC2 | Pass | `PluginSourceGitTests.Pull_WithoutSavedUrl_ExplainsTheNextStep`（Verified，2026-12-08） |
| AC3 | Pass | `PluginSourceGitTests.Pull_RefusesToOverwriteNonGitFiles`（Verified，2026-12-08） |
| AC4 | Pass | `PluginSourcePanel.vue` + `pluginApi` + `PluginController` 三端点（Verified，代码审阅 + 单测夹具，2026-12-08） |
| AC5 | Pass | 管理页 `ElMessage` / `readError` 改造（Inferred，diff 可审；前端 vitest 本 worktree 未装依赖） |

命令（本 worktree，来源等级：Verified）：

- `dotnet test ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj --filter FullyQualifiedName~PluginSourceGitTests` → 4 通过（2026-12-08）
- `dotnet build ForgeSelf.Api/ForgeSelf.Api.csproj -p:BuildProjectReferences=false --nologo` → 0 错误（2026-12-08）

遗留（Unknown / Pending）：本 worktree 未装 `ForgeSelf.Web` node_modules，未复跑 vitest/e2e；`PluginsPanel.test.ts` mock 已补 `fetchPlugins`。