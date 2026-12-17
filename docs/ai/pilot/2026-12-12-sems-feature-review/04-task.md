---
task_id: 2026-12-12-sems-feature-review
feature: none                # 无 docs/02-features 编号：本任务不产出功能文档（审查类任务），故置 none 并跳过回写匹配
risk: { level: L2, triggers: [".agents/skills/plugin-feature-review/SKILL.md", "Plugins/Sems/docs/**", "Plugins/Sems/TODO.md", "docs/04-standards/agent-workflow/a-workflow-core.md"], raised_by_agent: true }
gate1: { mode: auto, at: 2026-12-12T17:00, ref: "用户指令「按规范落日志/登记 TODO/清暂存区」" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: 2026-12-12T18:00, ref: "用户明示「需要先处理干净暂存区」" }
expected_files:
  - .agents/skills/plugin-feature-review/SKILL.md
  - .agents/skills/plugin-compliance-audit/SKILL.md
  - .agents/skills/plugin-development/SKILL.md
  - docs/04-standards/agent-workflow/a-workflow-core.md
  - Plugins/Sems/TODO.md
  - Plugins/Sems/docs/review-2026-12-05.md
  - Plugins/Sems/docs/review-2026-12-05-handoff.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/00-repository-understanding.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/01-intent.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/02-spec.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/03-plan.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/04-task.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/05-evidence.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/06-review.md
  - docs/ai/pilot/2026-12-12-sems-feature-review/07-final-report.md
rollback: "git revert <commit>"
writeback: { feature_doc: none, reason: "审查类任务，不改功能文档；问题分流进 Plugins/Sems/TODO.md 与根 TODO.md" }
---

# Agent Task

> 阶段：Stage 4｜把任务变成可执行工作单元，零自我决策空间。

## Task ID

PILOT-2026-12-12-sems-feature-review

## Objective

仓内存在可复用的功能层审查技能、且 Sems Git 分支管理切片有逐项结论的报告与可分派交接卡；根 TODO 与工作日志已登记；暂存区清干净。

## Scope

### Allowed

- 新增 `.agents/skills/plugin-feature-review/SKILL.md` 与本 pilot 的 00–07 工件。
- 修改 `.agents/skills/plugin-compliance-audit/SKILL.md`（分工说明）、`.agents/skills/plugin-development/SKILL.md`（技能表一行）、`docs/04-standards/agent-workflow/a-workflow-core.md`（技能表 + 选型顺序）。
- 写 `Plugins/Sems/docs/review-2026-12-05.md`、`Plugins/Sems/docs/review-2026-12-05-handoff.md`、`Plugins/Sems/TODO.md`（插件级条目）、根 `TODO.md`（不入库）、`.forgeself/memory/2026-12-12.md`（不入库）。
- 只读验证：门禁命令、产物扫描、运行时实测（dev-stack 隔离实例）、浏览器量测。

### Forbidden

- 改产品代码（`Plugins/Sems/**` 的 C#/Vue 源码、宿主源码）——本任务只审查，修复另开会话。
- 动用户运行中的宿主实例（`:51888`）；删库/删目录；把密钥写入仓库。
- 提交内容含绝对路径/人名/账号片段（提交内容卫生门禁）。
- 伪造测试通过：宿主不可用时相关项记 Unknown 并写明阻断源。

## Validation

见 05-evidence 的 AC1~AC12 对应实测项；门禁以 `check-commit-hygiene.ps1 -Staged` 与 pilot 工件链校验为准。
