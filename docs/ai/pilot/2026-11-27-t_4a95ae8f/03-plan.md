# 03 Plan — t_4a95ae8f（0号卡）

## 文件级计划（全部落在真实文件）
| # | 文件 | 动作 | 内容要点 |
|---|------|------|---------|
| 1 | `AGENTS.md` | 重写 | 五段 ~110 行（含 OPENWIKI/CODEGRAPH 原块）；L199/L249 原文迁入；命令契约映射表（双轨）+ 实测块标记 |
| 2 | `scripts/check-agents-md.sh` | 新增 | 三项校验（五段/测试断言/命令实测块+基线对表）；bash 轨道 exit code 判据 |
| 3 | `scripts/test-baseline.txt` | 新增 | 后端段 v1 = 2026-11-27 实测 38 红（真数据）；e2e 段 v0 = Unknown |
| 4 | `ForgeSelf.Core.Tests/SolutionContractSmokeTests.cs` | 新增 | 冒烟测试：slnx 分层工程登记 + Abstractions 反向引用禁令（真实文件断言，Category=Smoke） |
| 5 | `docs/adr/README.md` + `docs/adr/0001-*.md` | 新增 | ADR 落点/规则/索引；ADR-0001 记录收敛决策 |
| 6 | `docs/ai/pilot/2026-11-27-t_4a95ae8f/00-07` | 新增 | 八件工件链（本目录） |

## 实施顺序
1. 盘点（分层 DAG、命令体系、hooks 门禁）→ 2. 四命令实测（test 后台全量 23m → lint 候选淘汰 dotnet format → pnpm eslint）→
3. smoke 测试 + 基线文件 → 4. AGENTS.md 五段重写 → 5. check 脚本 + 变异红绿验证 → 6. 工件链 + 小步提交 → 7. kanban_request_review

## 偏差记录（计划 vs 实况）
- 卡面假设「Abstractions/Core/Api/Host 顺序分层」：实况 Abstractions 引用 Core（Core 才是底层），按实况写 §2
- 卡面「SmartTerminal.Tests 0 自有 .cs」：实况以 `<Compile Include>` 链接 Api.Tests 源码（实测 48 用例），
  无需 sanity_ 占位；check ② 的链接编译解析覆盖该形态
- lint 候选：dotnet format（两种口径）实测 exit 2（存量违规）→ 淘汰；lint 契约定为 `pnpm -C ForgeSelf.Web lint`（前置 pnpm install）
- 测试规模：旧记录 1516/1686 均过时，实测后端中档全量 4399 用例（Api.Tests 4072 + 其余五套件 327）
