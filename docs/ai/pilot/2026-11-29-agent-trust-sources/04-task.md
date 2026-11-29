---
task_id: 2026-11-29-agent-trust-sources
feature: none
risk: { level: L1, triggers: ["docs/04-standards/agent-trust-loop.md"], raised_by_agent: false }
gate1: { mode: user, at: 2026-11-29T13:09, ref: "用户要求调整文档职责后再实现" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - docs/ai/research/2026-11-29-agent-trust-loop.md
  - docs/04-standards/agent-trust-loop.md
  - .agents/skills/agent-trust-loop/SKILL.md
  - docs/README.md
rollback: "git checkout -- docs/ai/research/2026-11-29-agent-trust-loop.md docs/04-standards/agent-trust-loop.md .agents/skills/agent-trust-loop/SKILL.md docs/README.md"
writeback: { feature_doc: none, reason: "不对应 docs/02-features 下的产品功能" }
---

# Agent Task

## Task ID

2026-11-29-agent-trust-sources

## Objective

调研只记录已读材料；标准和技能不再把用户总结写成演讲原话；现有检查命令仍然通过。

## Scope

### Allowed

- 重写 `docs/ai/research/2026-11-29-agent-trust-loop.md`
- 改 `docs/04-standards/agent-trust-loop.md` 的出处表述
- 改 `.agents/skills/agent-trust-loop/SKILL.md` 的出处表述，保留「先复现」和固定 CLI 句子
- 改 `docs/README.md` 第 26 行附近的定位
- 写本目录 00–07

### Forbidden

- 修改 `scripts/check-agent-trust.cjs`、基线、功能地图、业务代码
- 新增驱动应用的命令或浏览器走查
- git commit

## Acceptance Criteria

- [ ] 调研文档不含「实施顺序」「待落实」「要落地」
- [ ] 标准写明唯一写入方和例外复审不是已读转写原话
- [ ] README 不再把实施顺序指向调研文档
- [ ] `pnpm run check:agent-trust` 两行 PASS

## Expected Files

- `docs/ai/research/2026-11-29-agent-trust-loop.md`
- `docs/04-standards/agent-trust-loop.md`
- `.agents/skills/agent-trust-loop/SKILL.md`
- `docs/README.md`

## Verification Commands

```bash
pnpm run check:agent-trust
```
