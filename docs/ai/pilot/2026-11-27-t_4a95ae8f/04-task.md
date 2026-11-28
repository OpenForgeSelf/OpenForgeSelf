---
task: t_4a95ae8f
risk: { level: L2, reason: 重写仓库唯一工作契约 AGENTS.md 并新增门禁脚本；影响所有后续卡验收口径，但不动业务代码与 main }
expected_files:
  - AGENTS.md
  - scripts/check-agents-md.sh
  - scripts/test-baseline.txt
  - ForgeSelf.Core.Tests/SolutionContractSmokeTests.cs
  - docs/adr/README.md
  - docs/adr/0001-agents-md-convergence-and-check-gate.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/00-repository-understanding.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/01-intent.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/02-spec.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/03-plan.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/04-task.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/05-evidence.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/06-review.md
  - docs/ai/pilot/2026-11-27-t_4a95ae8f/07-final-report.md
feature: none
rollback: git revert 本分支提交序列（单分支原子回滚；AGENTS.md 与 check 脚本无运行时耦合，回滚即回到 477 行旧契约）；main 未动，无远程影响
---

# 04 Task — t_4a95ae8f（0号卡）

## Allowed
- 重写 `AGENTS.md`（收敛五段，保留 OPENWIKI/CODEGRAPH 块与 L199/L249 原文）
- 新增 `scripts/check-agents-md.sh`、`scripts/test-baseline.txt`
- 新增 `ForgeSelf.Core.Tests/SolutionContractSmokeTests.cs`（冒烟：解决方案契约断言）
- 新增 `docs/adr/`（README + 0001）与 `docs/ai/pilot/2026-11-27-t_4a95ae8f/`（本工件链）
- 小步 conventional commits（docs:/test:/chore:ci 前缀），提交前跑 pre-commit 全门禁

## Forbidden
- 不改任何业务代码（Api/Host/Core/Abstractions/Plugins/Tray/UpdateAgent/Bootstrapper 源码零改动）
- 不动 `ForgeSelf.slnx`、`build.ps1`、CI workflow、pre-commit/commit-msg hooks
- 不 merge main、不 push、不执行 tl 职责（merge 归 @tl）
- 不把未实测命令写进命令契约；不把无归属理由的红写进基线
- 不得删除/绕过既有门禁（temp 探针禁令、pwsh 7 规约等以压缩形式保留）

## 验证命令（qa 逐条亲跑，bash 类 exit code 为证）
```
dotnet test ForgeSelf.slnx --nologo          # 基线对表绿（38 红全部命中 scripts/test-baseline.txt）
dotnet build ForgeSelf.slnx --nologo         # exit 0（1847 存量警告不属新增红）
pnpm -C ForgeSelf.Web lint                   # 前置 pnpm install；exit 0
dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"   # exit 0
bash scripts/check-agents-md.sh              # 绿路径 exit 0
# 变异红路径（逐条非零后还原）：删五段之一 / 段内写占位符 / 挂空断言测试
```

## AC ↔ 证据映射
- AC1 → 05-evidence §1（AGENTS.md 五段 + L199/L249 在列）
- AC2 → 05-evidence §2（四命令逐条命令+exit code+日志路径）
- AC3 → 05-evidence §3（分层 DAG 实测来源）+ AGENTS.md §2
- AC4 → 05-evidence §4（check 绿 + 三变异红 + 还原绿，逐条 exit code）
