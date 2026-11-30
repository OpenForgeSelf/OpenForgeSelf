---
task_id: 2026-11-29-agent-trust-landing
feature: none
risk: { level: L1, triggers: ["scripts/check-agent-trust.cjs"], raised_by_agent: false }
gate1: { mode: user, at: 2026-11-29T22:34, ref: "继续完成剩下没有的，并验证" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - docs/ai/pilot/2026-11-29-agent-trust-landing/02-spec.md
  - docs/ai/pilot/2026-11-29-agent-trust-landing/03-plan.md
rollback: "git checkout -- docs/ai/pilot/2026-11-29-agent-trust-landing"
writeback: { feature_doc: none, reason: "不对应 docs/02-features 下的产品功能" }
---

# Agent Task

## Task ID

2026-11-29-agent-trust-landing

## Objective

本目录的 `02-spec.md` 和 `03-plan.md` 列出已读演讲的全部主张。W1–W5 已完成。当前执行单元是 W6：按地图打开页面，并留下性能计数和堆快照。

## Scope

### Allowed

- 新增 `ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`
- 把 `scripts/agent-trust/run-evidence.ps1` 的默认规格改为该文件
- 跑完后回写 `02-spec.md`、`03-plan.md`、`05-evidence.md`、`06-review.md`、`07-final-report.md`

### Forbidden

- 实施 C4、C9、C10、C11、C12
- 改写 `home.spec.ts` 里已有的类选择器
- 新增 npm 或 NuGet 依赖
- 启动、停止或结束宿主
- 把计划写进 `docs/ai/research/2026-11-29-agent-trust-loop.md`
- git commit

## Acceptance Criteria

- [x] 每份地图从「所有功能」打开，05 记下通过或失败
- [x] 首页性能计数和堆快照写在临时目录，堆快照大小大于 0
- [x] 固定取证命令默认跑这份规格，且不启动宿主
- [x] C4、C9、C10、C11、C12 仍写明不做及原因

## Expected Files

- `ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`
- `scripts/agent-trust/run-evidence.ps1`
- `docs/ai/pilot/2026-11-29-agent-trust-landing/05-evidence.md`

## Verification Commands

```bash
node scripts/check-agent-trust.cjs
pwsh -NoProfile -File scripts/agent-trust/run-evidence.ps1
```

取证命令需要已经能访问的前端，以及 `E2E_FRONTEND_URL`。本命令不启动宿主。
