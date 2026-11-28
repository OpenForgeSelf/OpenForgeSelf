# 02 Spec — t_4a95ae8f（0号卡）

## 一、背景与问题
AGENTS.md 63KB 超重（477 行），规则无分层、冲突无裁决口径、四命令验收无机械判据。
本卡是 0 号工程基建卡（不占 RICE 位），为后续所有卡建立契约地基。

## 二、目标（In Scope）
1. AGENTS.md 收敛为五段：`1. 命令契约`、`2. 分层规则`、`3. 公共契约`、`4. ADR`、`5. 安全红线`，
   ~100 行 toc，全部为可执行内容（非占位符）；仓库铁律 L199（取读数）、L249（基线红对表）原文原样迁入
2. `scripts/check-agents-md.sh`（bash，exit code 判据）三项校验：①五段齐备非占位符
   ②测试存在且断言非空 ③命令实测块逐条执行（test 段含基线对表）
3. 四命令实测证据（test/lint/typecheck/smoke，逐条 exit code）
4. `docs/adr/` 落点 + ADR-0001；基线文件 `scripts/test-baseline.txt`（后端段 v1 + e2e 段 v0=Unknown）

## 三、非目标（Out of Scope）
- 不重构构建体系（build.ps1 保留为打包链，不进契约）
- 不修复存量 1847 构建警告与 38 基线红（对表条款适用，归属记录在案）
- 不跑 e2e、不落 e2e 基线（独立卡 t_05fa6cdf）
- 不动 main（merge 由 @tl 执行，本卡只交付分支）

## 四、Interaction Design（无界面交互）
本卡无用户可见 UI。交互面 = 命令行与门禁脚本：
- `bash scripts/check-agents-md.sh`：仓库根执行；输出逐项 `[ ok ]` / `[FAIL]` 行 + 末行
  `check-agents-md: PASS（exit 0）` 或 `FAIL（N 项失败，exit 1）`；日志落 `${TMPDIR}/check-agents-md/`
- 四命令均可在仓库根复制直接运行，证据 = 命令 + exit code（bash 轨道）或日志正文（pwsh 轨道）
- 空态/错误态：缺 AGENTS.md → exit 2 报「未找到」；缺 dotnet → exit 2 报「不在 PATH」；缺基线文件且 test 有红 → ③ FAIL

## 五、验收标准（AC）
- **AC1** 打开 AGENTS.md：五段齐备且为可执行内容，非占位符（L199/L249 原文在列）
- **AC2** 按 AGENTS.md 命令契约跑 test/lint/typecheck/smoke：每条可复制直接运行，
  bash 类以 exit code 为证（test 段基线对表绿），pwsh 类以日志正文为证
- **AC3** review 对照分层与公共契约段可机械判定越界（diff 中 ProjectReference 对照 §2 清单）
- **AC4** `check-agents-md.sh` 红绿双路径：变异（删一段/写占位符/挂空断言测试）逐条非零，原版恢复绿

## 六、边界与风险
- 风险：收敛误删仍在生效的规则 → 对策：去留清单随 merge 贴群供用户过目；细则下沉 agent-workflow/README 与技能文件，git 历史可溯
- 风险：基线对表被滥用（把真回归写进基线）→ 对策：新入基线必须附归属理由，只增不减需 review 同意（ADR-0001）
- Unknown：e2e 基线（v0 = Unknown，独立卡落地）

## 七、依赖
- qa/review/tl 审核链；@tl merge 后 main 上跑 test+smoke 绿才派下一卡
