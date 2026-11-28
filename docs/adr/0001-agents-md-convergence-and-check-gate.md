# ADR-0001：AGENTS.md 收敛为五段契约 + check 门禁 + 基线对表

- Status: Accepted
- Date: 2026-11-27
- Deciders: tl（裁决 #17）/ pm（GWT #2 双轨修订 #14）/ impl（执行）
- Task: t_4a95ae8f（铸己匣 0号卡）

## Context

AGENTS.md 膨胀至 62,780 字节 / 477 行：预飞清单、技能表、验证门禁、流程细则混在一份文件里，
新增规则无处安放、冲突条款相互覆盖（specs/speckit 残留曾诱导跳过 pilot）。AI agent 每回合
被迫全量阅读，噪声挤占真实约束；qa 验收四命令缺统一口径（exit code vs 日志正文两轨混用）；
全量测试存在环境依赖红（如 OAR Worker 不可用），"全绿"要求不可达，红/责归属无机制。

## Decision

1. **AGENTS.md 收敛为五段**（~100 行）：`1. 命令契约 / 2. 分层规则 / 3. 公共契约 / 4. ADR / 5. 安全红线`。
   流程细节下沉 `docs/04-standards/agent-workflow/README.md`（Part A/B）；技能清单下沉 `.agents/skills/`；
   pilot 九阶段与 hooks 门禁保持不变（pre-commit 机械强制，无需文字重复）。
2. **命令契约双轨**（pm 修订 #14，tl 裁决 #17 确认）：bash/脚本类命令（dotnet 直调、pnpm、check 脚本）
   以 exit code 为判据；pwsh 入口按仓库铁律重定向读日志正文（PASS/通过数），exit code 仅辅助。
   四命令映射表写入 AGENTS.md，被 `scripts/check-agents-md.sh` 实测块锚定。
3. **基线对表**（替代不可达的 day-0 全绿）：全量测试的环境依赖红记入基线文件
   `scripts/test-baseline.txt`（0号卡实测产出后端段 v1）；check 脚本对 `dotnet test` 的失败用例
   与基线比对——**新增红 = 非零退出，基线红 = 归属放行**。e2e 段 v0 = Unknown（独立基线卡 t_05fa6cdf）。
4. **check 门禁**：`scripts/check-agents-md.sh`（bash，exit code 判据）机械校验
   ①五段齐备非占位符 ②测试存在且断言非空 ③命令实测块逐条可执行（test 段含基线对表）。
   变异验证（删一段/写占位符/挂空断言测试）逐条非零，原版恢复绿。

## Consequences

- AGENTS.md 从 477 行降至 ~110 行；agent 每回合阅读成本下降一个数量级；被删细则仍可从
  git 历史、agent-workflow/README、技能文件找回，去留清单在 merge 时由 tl 贴群供用户过目。
- 基线文件成为长期维护物：新增红必须修或显式入基线（附归属理由），基线只增不减需 review 同意。
- check 脚本绿跑含后端中档全量测试（分钟级到 ~30 分钟）；变异红路径秒级失败（①② 先于 ③）。
- 后续卡的四命令证据可复制贴出（命令 + exit code + 日志正文路径），qa/review 可机械判定。

## 被放弃的备选

- `-warnaserror` 收紧构建：存量 1847 警告非本卡范围，先基线化（对表条款 L249 适用），另卡清理。
- check 脚本用 pwsh：与"bash 类命令以 exit code 为判据"的双轨裁决相悖，且 pwsh 入口需读日志正文，
  不利于变异验证的机械断言。
