# AI-Native Pilot Result（最终汇报）

> 任务结束强制格式｜载体：markdown 正文直发群消息（规范 §5）
> 状态只报事实，禁止模糊表述。

## 1. Repository Understanding

我确认了：成熟 .NET 10 解决方案（ForgeSelf.Abstractions/Core/Api/Host/Bootstrapper + 4 个 *.Tests 工程，`ForgeSelf.slnx`），旧 AGENTS.md 477 行 / 62,780 B（§0-§11 + Cursor Cloud + OpenWiki/CodeGraph 注入块）；验证体系 = dotnet build/test + pnpm lint + pwsh 脚本链；文档细则真源 `docs/04-standards/agent-workflow/README.md` 与 `docs/04-standards/ai-native-engineering-workflow.md`。

## 2. Selected Task

铸己匣 0号卡 t_4a95ae8f：AGENTS.md 收敛（五段）+ 命令契约实测（工程基建卡，不占 RICE 位）。

## 3. Changed Files

- `AGENTS.md` — 收敛重写 **[PENDING：守卫批准按钮，事件链见 05 §11]**
- `scripts/check-agents-md.sh` — 新增（机械门禁：五段结构/占位标记/命令契约块/测试存在+断言非空/③ 全量命令实测对表）
- `scripts/test-baseline.txt` — 新增（38 红 FQN v1 + as-of SHA 证据头）
- `docs/adr/0001-agents-md-convergence-and-check-gate.md` — 新增（Accepted）
- `ForgeSelf.Core.Tests/SolutionContractSmokeTests.cs` — 新增（smoke 9 用例）
- `ForgeSelf.Api.Tests/Unit/ConfigUnifierTests.cs` — 隐式断言显式化（PC-053）
- `docs/ai/pilot/2026-11-27-t_4a95ae8f/00-07 + AGENTS.draft.md` — 工件链

## 4. Validation

Build: `dotnet build ForgeSelf.slnx --nologo` → exit 0（2026-11-27 全量 1847 警告 / 2026-11-28 增量复测 rc=0）

Unit Test: `dotnet test ForgeSelf.slnx --nologo` → 4399 用例 / 38 红 / 23m4s（2026-11-27 落基线 v1；2026-11-28 复跑对表见 05 §6）——**基线对表绿**

Smoke: `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"` → exit 0，9/9（双时点）

E2E: N/A——e2e 基线 v0 = Unknown，拆独立卡 t_05fa6cdf

Lint: `pnpm -C ForgeSelf.Web lint` → exit 0（0 error / 178 warning，双时点）

check-agents-md.sh：红路径三变异（删段/占位符/空断言）逐条 exit 1 且秒级（③ 短路实测）；绿路径 PENDING（守卫按钮后跑正式证据）

## 5. Evidence

`docs/ai/pilot/2026-11-27-t_4a95ae8f/05-evidence.md`——全部条目 Verified/PENDING 分级如实标注；对表算法预注册（集合 diff + 出向归属锚）；13/32/38 三源收口（唯一权威 = `scripts/test-baseline.txt`，38 = 失败用例数）；丢弃清单 19 节去向指针（sanity_* 测试与 check 脚本不在其中）。

## 6. Review

`docs/ai/pilot/2026-11-27-t_4a95ae8f/06-review.md`——八问实现者自答齐；Final Decision 待 review 终审（kanban_request_review）。

## 7. Risk

L1（文档收敛 + 只读门禁脚本 + 测试文件显式化；无产品运行时代码变更）

## 8. Problems Found

1. AGENTS.md 属 Hermes protected agent-instruction file，写入永远人工批准（守卫源码核实），两次写入被拦，按钮待用户聊天渠道点击——事件链与备选命令已记 05 §11 与卡评论。
2. ② 段首跑暴露存量空断言测试 1 例（ConfigUnifierTests.cs，隐式「不抛」）——同卡修复（Record.Exception 显式化）+ 归档 PC-053。
3. 旧基线数字三源分叉（13/32/38）——实测裁决 38 为准，旧数 superseded 注记（留指针不删）。
4. bash `if` 条件失败后 `$?` 陷阱（无 else 分支时 rc 丢失）——check 脚本 attempt-1 已修（直跑存 rc），沙盒验证。

## 9. Process Evaluation

| 环节 | 评价 |
| --- | --- |
| Repository Understanding | PASS |
| Intent → Spec | PASS |
| Spec → Plan | PASS |
| Plan → Code | PASS |
| Code → Test | PASS |
| Test → Evidence | PASS（绿路径证据 PENDING 已如实标注，守卫按钮后补齐） |
| Evidence → Review | PASS |

### 9.5 本批自复盘（必填）

- **经验提取（保留打法）**：
  1. **守卫事件链留痕**：受保护文件写入被拦后，读守卫源码确认机制 → 把终稿维护为非保护快照文件（draft）→ 备选一行命令交给用户 → 等待窗口全速做守卫无关工作（四命令/三变异/工件链），解锁后零等待收尾。
  2. **可测性覆盖入口**：`AGENTS_MD` 环境变量一行增强让变异验证免改仓库根（守卫免冲突 + qa 可复现），默认行为零变化。
  3. **红路径短路设计**：①② 结构红跳 ③ 全量，变异验证从「每变异 23 分钟」降为「秒级」，qa 红绿双路径验收成本可接受。
- **待改进（1-3 条）**：
  1. attempt-1 首次全量基线落盘时未同步写 as-of SHA（#59 缺口 2）——机制修正已生效：基线文件证据头模板含 as-of 行，review 审计面覆盖基线文件变更。
  2. 受保护文件写入应在**动手前**核实守卫名单（源码/配置），先沟通批准通道再触发写入；本卡两次触发消耗两个等待窗口。

## 10. 问题类归档

PC-053（新建，首见）——隐式断言测试（机械守卫不可判定）；case：`docs/11-troubleshooting/cases/2026-11-28-configunifier-implicit-assertion.md`；台账 index 已加行。同类扫查 = check ② 段全仓扫描（首跑仅此 1 例）；守卫 = ② 段（本卡产物，长效）。

## 11. 重构提案

R0——本次收敛本身即文档重构（63KB→五段），无需追加；`dotnet format` 存量违规治理与 e2e 基线 v0 均不属重构提案（前者未立项的独立工程决定，后者已拆卡 t_05fa6cdf）。

## 12. 悬空教训清单（必须为空）

（空——所有发现项均已落位：AGENTS.md 落位卡点 → 05 §11 + TODO.md worktree 副本注记 + 卡评论；ConfigUnifierTests → PC-053；e2e 基线 → 独立卡 t_05fa6cdf；dotnet format → 05 Known Limitations。）

### 9.6 追加复盘（2026-11-28 ③ 预演序列）

1. **对表算法实战背书**：③ 预演两轮各抓到一批真新增红（PC-053 注册违规 ×3 → InstallGitHooks 解码红 ×2），「新增红归当卡」机制不是纸面条款——落盘文档本身也会被台账注册测试抓，测试侧环境敏感红也会被集合 diff 暴露。
2. **先查台账再修红**：InstallGitHooks 红的首修（StandardOutputEncoding=UTF8）重蹈了 PC-011 已实证并禁用的缺陷模式（固定码页解码必坏一侧）——PC-011 台账与 ProcessOutputEncodingGuardTests 守卫早已写明正确范式（ProcessOutputText 真源裁决）。教训固化为纪律：**任何新增红处置前，先 grep problem-classes 台账找同类 PC；有 PC 则按其裁决修法执行**。错修窗口约 10 分钟，撤销干净（patch 可回退），无生产面影响。
3. **预演期并行纪律**：预演运行期间并行跑定向 dotnet test 会以构建锁/.temp 竞争制造 flaky（ForgeConfigTests 一例实证）——预演/全量验证期间零并行 dotnet，定向验证要么提前要么等预演结束。
