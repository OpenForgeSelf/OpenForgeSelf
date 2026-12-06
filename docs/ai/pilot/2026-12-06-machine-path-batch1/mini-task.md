---
task_id: 2026-12-06-machine-path-batch1
feature: none
risk: { level: L1, triggers: ["ForgeSelf.Abstractions/IDataLocationService.cs", "ForgeSelf.Web/e2e/helpers/host-api-token.ts", "Plugins/McpCenter/TODO.md", "docs/04-standards/agent-workflow/b-engineering-daily.md", "docs/ai/pilot/2026-10-26-sems-b1-intent-spec/05-evidence.md"], raised_by_agent: false }
gate1: { mode: auto, at: 2026-12-06T12:00+08:00, ref: "用户指令「剩下的机器绑定路径修改即可」+ 全仓盘点报告" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - ForgeSelf.Abstractions/IDataLocationService.cs
  - ForgeSelf.Web/e2e/helpers/host-api-token.ts
  - Plugins/McpCenter/TODO.md
  - docs/04-standards/agent-workflow/b-engineering-daily.md
  - docs/ai/pilot/2026-10-26-sems-b1-intent-spec/05-evidence.md
rollback: "git checkout HEAD -- <触碰文件>"
writeback: { feature_doc: none, reason: "存量卫生清理，无 feature 文档变更" }
---

# mini-task：机器绑定路径存量清理·第一批（代码与规范文件）

## 背景

全仓盘点（check-commit-hygiene -All，698 处存量命中）确认非 pilot 证据区的机器绑定残留集中在 5 个文件。本批只清这些代码/规范文件；docs/ai/pilot 与 11-troubleshooting 的证据区存量另行批次。

## 改动

- ForgeSelf.Abstractions/IDataLocationService.cs:7 — XML 注释示例路径改文字形态（棘轮存量行）
- ForgeSelf.Web/e2e/helpers/host-api-token.ts:24 — e2e 回退路径改 `USERPROFILE/HOME` 环境变量派生
- Plugins/McpCenter/TODO.md:15 — 配置路径去机器用户目录前缀
- docs/04-standards/agent-workflow/b-engineering-daily.md:118 — ESBUILD 案例路径改用户主目录文字描述
- docs/ai/pilot/2026-10-26-sems-b1-intent-spec/05-evidence.md:60 — TRX 文件名脱机器名/用户名占位符

## Interaction Design

无界面交互：本批为存量文本脱敏（XML 注释 / e2e 回退路径 / TODO 路径 / 规范文档案例 / 证据文件名占位符），无任何用户可见界面变化。

## 验收

- check-commit-hygiene -Staged PASS（5 文件 0 命中）
- 非证据区机器标识检索（规则 ID hygiene.denylist 词表）为空
- host-api-token.ts 行为不变（环境变量存在时优先级不变，默认值等价解析）
