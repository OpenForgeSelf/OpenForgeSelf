# Plan

## Files To Change

- `docs/ai/research/2026-11-29-agent-trust-loop.md`：改成事实记录。
- `docs/04-standards/agent-trust-loop.md`：检查保留，出处改准确。
- `.agents/skills/agent-trust-loop/SKILL.md`：五层仍按从强到弱执行，不把用户总结说成演讲原话。
- `docs/README.md`：定位行改到本目录。
- `docs/ai/pilot/2026-11-29-agent-trust-sources/`：本任务工件。

## Implementation Steps

1. 重写调研文档，只保留材料限度、口述和转写里没有的内容。
2. 改标准：五层对应转写里的顺序；五条检查标明哪些不是转写原话。
3. 改技能开头，说明先复现来自本仓库的缺陷流程，转写里对应的是自动化复现缺陷报告。
4. 改 README 定位行。
5. 跑 `pnpm run check:agent-trust`。

## Test Plan

不新增测试。现有 `scripts/check-agent-trust.test.cjs` 仍由 `pnpm run check:agent-trust` 执行。

## Verification

```bash
pnpm run check:agent-trust
```

判定：输出含 `check-agent-trust: PASS` 和 `check-agent-trust.test: PASS`。

## Plan 偏差记录

无。用户要求先调整文档职责再实施，本计划只做出处纠偏。
