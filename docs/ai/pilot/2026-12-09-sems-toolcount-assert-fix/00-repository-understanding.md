# 00 · Repository Understanding — sems 工具计数断言修复

## 现状

- main `46b16c5f`（第二大脑阶段 0 MVP）为 Sems 新增 `sems_git_log` 工具，`SemsPlugin.ToolExtensions` 实际数量 24。
- 守卫测试 `EngineeringPluginsControllerTests.Apply_Registers_EngineeringPluginService_Without_Changing_Tool_Count`（`ForgeSelf.Api.Tests/Plugins/Sems/EngineeringPluginsControllerTests.cs:345`）仍断言 `HaveCount(23)`，main 上恒红。
- 该红在 2026-12-09 sems-git-remote-sync 卡对表时判责：归属 46b16c5f（非该卡回归），已记 `Plugins/Sems/TODO.md`。本卡为该 TODO 的落地修复。

## 复现证据（2026-12-09，main）

```
dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~Apply_Registers_EngineeringPluginService"
→ Assert.Collections.Count()Failure: Expected plugin.ToolExtensions to contain 23 item(s), but found 24.
```

## 边界

- 只改断言数字 + 一行中文注释；不碰 `ToolExtensions.cs`、不碰任何业务代码。
- 修复卡不新建特性卡（无功能语义变更，`feature: none`）。
