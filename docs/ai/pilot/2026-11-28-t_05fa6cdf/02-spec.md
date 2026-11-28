# 02 Spec — e2e 段 v1 落盘规格

## 1. 背景与目标
基线对表机制由 0号卡落地，e2e 段仅 v0=Unknown 占位。本卡以深档全量实测补齐 e2e 段 v1：红名单 + 每红归属 + 环境红裁定 + 证据头，全部落 `scripts/test-baseline.txt` 尾部（同文件同段式）。

## 2. 交互设计（Interaction Design）
**无界面交互**——本卡为纯测量/基线落盘任务，无任何 UI 变更、无用户可见界面改动（AGENTS §11.2 显式声明）。

## 3. 输入
- 卡体 DoD 1-5（t_05fa6cdf）+ impl 指路评论（落点更正：`scripts/test-baseline.txt`，不建第二基线文件）
- AGENTS.md 基线条款（集合 diff 对表算法；新入基线须附归属；洗绿零容忍）
- `.agents/skills/e2e-testing/SKILL.md`（全量命令、globalSetup 机制、serial 文件级行为）

## 4. 输出与验收标准（AC）
- **AC1** 环境预检先行：NO_PROXY/TEMP/fresh-worktree 缺件三项全过才允许起跑；不过 = block 并贴真实报错证据。
- **AC2** 深档全量实测：默认 config 全量（非快档过滤集），重定向日志正文判据，exit code 仅辅助。
- **AC3** 基线单一来源追加：e2e 段 v1 追加同一文件同一段式；每条红给归属；环境红不进基线。
- **AC4** 证据头强制：as-of commit SHA + 全量跑日期 + 生成命令与档位；与旧数字「e2e 82 failed」的差异裁决记录在案。
- **AC5** 对表可用性：日志 recap ↔ 基线段机械对账零差异（qa 亲跑可复现）；playwright 方向接线缺口显式声明（属后续 ADR 卡）。

## 5. 边界与非目标
不触碰生产/e2e 代码与门禁脚本；回归面 = 1 文件（基线）+ 本 pilot 工件链；did-not-run（serial 传导）不入基线。

## 6. 风险
外部依赖类红（LLM/live 变体）的归属易被质疑洗绿 → 逐红以 error-context 快照实证为准（测试名不作数），归属表全量公开供 review 审计。
