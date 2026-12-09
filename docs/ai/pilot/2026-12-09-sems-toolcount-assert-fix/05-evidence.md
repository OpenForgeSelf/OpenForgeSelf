# 05 · Evidence — sems 工具计数断言修复

> 来源等级：**Verified**（本卡全部判据为可复制日志正文与 git diff，非推断；记录于 2026-12-09，main 工作区）

## 测试证据（2026-12-17 前置：2026-12-09，main）

```
$ dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~Apply_Registers_EngineeringPluginService" > /tmp/fix-assert.log
已通过! - 失败: 0，通过: 1，已跳过: 0，总计: 1，持续时间: 84 ms - ForgeSelf.Api.Tests.dll (net10.0)
```

## Changed Files

| 文件 | 变更 | 对应 AC |
|---|---|---|
| ForgeSelf.Api.Tests/Plugins/Sems/EngineeringPluginsControllerTests.cs | 345 行 `HaveCount(23)` → `HaveCount(24)` + 中文注释 | AC1 |
| 同上 | 单跑通过（日志正文为判据） | AC2 |
| git diff --stat | 仅 1 文件 | AC3 |

## AC 覆盖

- AC1 → 345 行 diff（注释：`46b16c5f（第二大脑 MVP）新增 sems_git_log 后工具数为 24…`）。
- AC2 → 上方测试证据。
- AC3 → 提交时 `git show --stat` 仅 2 类路径（断言文件 + 本 pilot 目录）。

## 备注

- 本次提交未跑全量基线（纯常量修正，新增红风险为零；全量对表在 sems-git-remote-sync 卡已做，其 4 红中 3 红为 RunnerService 基线红、本卡红即第 4 红的就地修复）。
