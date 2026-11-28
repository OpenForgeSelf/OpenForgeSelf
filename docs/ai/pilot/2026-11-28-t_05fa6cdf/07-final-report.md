# AI-Native Pilot Result（最终汇报）— t_05fa6cdf

> 任务结束强制格式｜状态只报事实，禁止模糊表述。

## 1. Repository Understanding

铸己匣 OpenForgeSelf：.NET 宿主 + 20 插件 + React 前端 + Playwright e2e（~254 用例）。基线对表单一来源 `scripts/test-baseline.txt`（check-agents-md.sh BASELINE 接线；对表算法 = 红名单集合 diff）；本卡起跑时后端段 v1=38 红、e2e 段 v0=Unknown。

## 2. Selected Task

t_05fa6cdf：e2e 全量基线实测（环境预检先行）+ e2e 段 v1 落基线（纯测量卡，不修红）。

## 3. Changed Files

- `scripts/test-baseline.txt` — 46→162 行：e2e 段 v0 Unknown 行 → v1 段 117 行（头注 17 + 分组 7 + 93 红 FQN 行，含重锚裁决注记）；后端段逐字节未动
- `docs/ai/pilot/2026-11-28-t_05fa6cdf/00-07` — 本工件链八件

## 4. Validation

- 预检三项全过（NO_PROXY 规则值 rc=7 / TEMP 就绪 / SQLite+15 插件 dist）后才起跑
- 深档全量：254 用例 / 144 passed / 93 failed / 5 skipped / 12 did-not-run，8.9m（workers=4，retries=0，日志正文判据）
- 归属：93/93 全入 A-G 七类（A62/B5/C5/D9/E5/F2/G5），每红 error-context 快照 1:1 主证据
- 机械对账：日志 recap ↔ 基线双向零差异（MATCH=93；剥装饰线/时长后逐条相等）
- 差异裁决：「e2e 82 failed」（2026-09，v0=Unknown 无名单）不可集合 diff → 全量重立 v1；主因 = 套件 184→254 增长 + UI 重构断言未同步；B5/G5 为配置/夹具缺口非产品缺陷；环境红零剔除项

## 5. Review

- 已知边界：playwright 方向对表未接线（公共契约变更须 ADR，建议后续卡）；did-not-run 12 = serial 文件级首测失败传导不入基线；file-tools 时序型 flaky 已注记。
- 验收路径：@qa 亲跑核对（verify-final2.py MATCH=93 + 抽查快照）→ @review 盯基线 diff（后端段未动 + 只增不删 + B/G 抽检）→ @tl merge 回 main（串行门）。
- Final Decision：见 06-review.md（PENDING，review 终审填写）。

## 6. 后续建议

七项后续卡见 05-evidence §7（e2e 接线 ADR / A62 断言修复 / C5 竞态 / F2 SSE / G5 夹具 / E4 400→200 复核 / quick-links 摘除）。
