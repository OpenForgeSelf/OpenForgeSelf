# 03 · Plan — sems 工具计数断言修复

| 步骤 | 动作 | 判据 |
|---|---|---|
| 1 | 改 `EngineeringPluginsControllerTests.cs:345` 断言 23→24 + 中文注释 | diff 仅此一处 |
| 2 | 单跑该测试验证 | 日志正文「已通过! - 失败: 0，通过: 1」 |
| 3 | 建 pilot 工件链（本目录 00-07）+ 本地三开关预检 | verify-pilot-artifacts PASS |
| 4 | 提交 main（仅提交不推送），message 带 Pilot trailer | commit-msg / pre-commit 全过 |

## 风险

- 低：只改测试常量，无行为变更；失败模式仅为断言再次不匹配（说明工具数又变，另行判责）。
