---
task: t_05fa6cdf
risk: { level: L2, reason: 改动仓库唯一基线对表来源 scripts/test-baseline.txt（check-agents-md.sh BASELINE 接线）；错误落盘将污染后续全部卡的判责——故每红附 error-context 快照证据并接受 review/qa 双审计；不动业务代码，main 未动 }
expected_files:
  - scripts/test-baseline.txt
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/00-repository-understanding.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/01-intent.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/02-spec.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/03-plan.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/04-task.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/05-evidence.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/06-review.md
  - docs/ai/pilot/2026-11-28-t_05fa6cdf/07-final-report.md
feature: none
rollback: git revert 本分支提交序列（单分支原子回滚）；基线文件回到 v0=Unknown 行即恢复 0号卡时点；无运行时耦合，回滚零副作用
---

# 04 Task — t_05fa6cdf（任务拆解与边界）

## Allowed
- 追加/替换 `scripts/test-baseline.txt` 的 e2e 段（v0 Unknown 行 → v1 段）；后端段 45 行逐字节不动
- 新增 `docs/ai/pilot/2026-11-28-t_05fa6cdf/` 工件链（00-07）
- 运行 e2e 全量、预检探针、日志提取与归属分析（产物落 `.temp/` 会话内证据，不入库）
- 小步 conventional commits（test:/docs: 前缀），提交带 `Pilot: 2026-11-28-t_05fa6cdf` trailer

## Forbidden
- 修改 e2e/生产代码、门禁脚本（check-agents-md.sh / verify-pilot-*）——对表接线属公共契约变更须 ADR
- 新建 docs/ai/ 下第二个基线文件（单一来源红线）
- 删除/绕过 pre-commit 与 pilot 门禁；将环境红三类或 did-not-run 计入基线红
- 提交 `.temp/` 下任何日志/脚本/快照/JSON

## 执行记录（T1-T9）
| # | 任务 | 状态 |
|---|------|------|
| T1 | §0 预飞日记 | done |
| T2 | 串行门 + merge 父卡分支 | done（4a16726d） |
| T3 | 预检① NO_PROXY | done（502→rc=7） |
| T4 | 预检② TEMP | done |
| T5 | 预检③ 缺件 | done（15/15 插件 dist） |
| T6 | 深档全量 e2e | done（254/144/93/5/12，8.9m） |
| T7 | 红名单提取 + 逐红归属（A-G 七类） | done（93/93，快照实证） |
| T8 | 基线 e2e 段 v1 追加 + 证据头 + 82 裁决 | done（161 行；MATCH=93） |
| T9 | pilot 00-07 + commit + request-review | done（本提交） |
