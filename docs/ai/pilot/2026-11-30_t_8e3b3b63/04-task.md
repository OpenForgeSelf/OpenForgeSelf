---
task_id: 2026-11-30_t_8e3b3b63
feature: none                # 存量构建红修复卡，无对应 docs/02-features 功能编号
risk: { level: L1, triggers: ["ForgeSelf.Web/tsconfig.app.json", "ForgeSelf.Web/tsconfig.ct.json"], raised_by_agent: false }
gate1: { mode: auto, at: 2026-11-30T22:15, ref: "risk-policy#L1" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - ForgeSelf.Web/tsconfig.app.json
  - ForgeSelf.Web/tsconfig.ct.json
  - ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts
  - docs/adr/0002-fix-web-build-vue-module-resolution.md
  - docs/adr/README.md
rollback: "git revert <commit>"
writeback: { feature_doc: none, reason: "无功能编号；工具链配置修复，ADR-0002 承载决策记录" }
---

# Agent Task

PILOT-2026-11-30_t_8e3b3b63

## Objective

`pnpm --dir ForgeSelf.Web build` 从 1231 个 vue-tsc 错误（exit 2）修复至 exit 0，且 lint/test 不引入新红。

## Scope

### Allowed

- `ForgeSelf.Web/tsconfig.app.json` / `tsconfig.ct.json`：仅 paths 段新增 vue 映射与注释。
- `ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`：仅 import 语句修正。
- `docs/adr/0002-*.md`、`docs/adr/README.md`、本 pilot 目录。

### Forbidden

- 不改两个插件 SFC 业务代码；不加新依赖；不动 build/lint/test 命令语义；不碰 scripts/* 门禁脚本；不合并主分支。

## Acceptance Criteria

- [ ] AC1：`pnpm --dir ForgeSelf.Web build` exit 0（1231 → 0）
- [ ] AC2：定性结论 + ADR 短评落盘（docs/adr/0002）
- [ ] AC3：`pnpm --dir ForgeSelf.Web lint` / `test` 均 exit 0
