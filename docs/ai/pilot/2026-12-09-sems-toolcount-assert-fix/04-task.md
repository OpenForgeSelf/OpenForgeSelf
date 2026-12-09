---
task_id: 2026-12-09-sems-toolcount-assert-fix
task_kind: fix
feature: none                        # 纯测试断言常量修正，无特性卡
risk: { level: L0, triggers: [], raised_by_agent: false }
gate1: { mode: auto, at: 2026-12-09T17:20, ref: "risk-policy#L0" }
gate2: { mode: reviewer, at: 2026-12-09T17:17, decision: "用户指令「把 46b16c5f 那个断言也同步到 main」" }
gate3: { mode: agent, at: 2026-12-09T17:25 }
expected_files:
  - ForgeSelf.Api.Tests/Plugins/Sems/EngineeringPluginsControllerTests.cs
  - docs/ai/pilot/2026-12-09-sems-toolcount-assert-fix/**
rollback: "git revert <commit>；断言为常量，无数据/状态残留"
writeback: { feature_doc: none, reason: "无特性卡；归属说明已写入断言注释与本工件链" }
---

# 04 · Task — sems 工具计数断言修复（46b16c5f 遗留）

| # | 任务 | 产出 | 状态 |
|---|---|---|---|
| T1 | 断言 23→24 + 中文归属注释 | EngineeringPluginsControllerTests.cs | ✅ |
| T2 | 单跑测试验证 | /tmp/fix-assert.log「已通过! 1/1」 | ✅ |
| T3 | pilot 工件链 + 本地预检 | 本目录 00-07 | ✅ |
| T4 | 提交 main（带 Pilot trailer） | 单提交，不推送 | ✅ |

## Allowed

- `ForgeSelf.Api.Tests/Plugins/Sems/EngineeringPluginsControllerTests.cs`：仅 345 行断言常量与紧邻注释。
- `docs/ai/pilot/2026-12-09-sems-toolcount-assert-fix/**`：本卡工件链。
- `Plugins/Sems/TODO.md`：若含对应待办条目，随卡勾销（本次无，该 TODO 以会话日志形式登记）。

## Forbidden

- 任何 `Plugins/Sems/**` 业务代码 / `ToolExtensions.cs` / 插件清单。
- 其它测试文件、基线文件 `scripts/test-baseline.txt`、任何特性卡。
- push / 合并等远端动作。
