# Specification

> 阶段：Stage 2｜从真实仓库事实与 Intent 推导；不确定处显式记 Unknown。Task ID：2026-12-12-sems-feature-review

## Functional Requirements

本任务交付三件物：**（1）新技能 `plugin-feature-review`**、**（2）Sems 本切片逐项审查报告**、**（3）可分派的交接卡 + 两处登记（根 TODO / 工作日志）**。

## Input

- 审查对象：`Plugins/Sems` 的 `ff6da0f`（v1.4.0 Git 页签化 + 分支管理）与 `5c02afc`（v1.5.0 提交列表分页）；需求源 `Plugins/Sems/docs/04-git-branches-requirements.md`（16 条 AC）。
- 基线：上游 `github/main`（本批两次强推，终点 `9e2a369b`）。
- 环境约束：本机 `dotnet test` 被沙箱阻断（testhost `OpenProcess` 被拒）；dev-stack / e2e 依赖宿主可启动。

## Output

- `.agents/skills/plugin-feature-review/SKILL.md`（八分区 65 项；CRLF；UTF-8 无 BOM；`.agents/skills/` 被忽略 → 需 `git add -f`）。
- `Plugins/Sems/docs/review-2026-12-05.md`（审查报告，第三轮复核版）。
- `Plugins/Sems/docs/review-2026-12-05-handoff.md`（15 张交接卡）。
- `Plugins/Sems/TODO.md`（插件级问题条目）、根 `TODO.md`（任务队列登记）、`.forgeself/memory/2026-12-12.md`（工作日志）。
- 三处技能登记：`plugin-development` / `plugin-compliance-audit` / `agent-workflow-core`。

## Business Rules

- 每条结论必须带证据等级：**Verified**（亲手跑过）/ **Inferred**（读码推断）/ **Unknown**（需运行时）。
- 基线漂移用「上游是否改过该文件」机械判定，不用「感觉没变」。
- 审出问题按归属分流：插件侧进 `Plugins/Sems/TODO.md`；宿主/仓库级进根 TODO 的宿主级小节；跨插件同类走问题类台账。
- 技能与 `plugin-compliance-audit` 分工：功能层（对不对/好不好用）↔ 插件层（合不合规/坏不坏宿主），两套都跑。

## Boundary Conditions

- 上游强推重写时用 `git stash push -u` + `reset --hard` + `stash pop`，冲突文件**两侧保留合并**（不丢上游新条目）。
- 宿主起不来时（实测：新基线单独加载 AgentHub 即挂）→ 相关复测记 **Unknown（上游阻断）**，不得沿用旧数值冒充本轮实测。
- 落盘文件不得含绝对路径（提交内容卫生门禁）。

## Error Handling

- 子代理结果迟到/失败 → 自己取（`task_output`），不向用户要。
- 写文件被「文件已变更」拦下 → 先 `read` 确认差异再重写，不绕过。
- 扫描脚本自身缺陷（如正则长度上限导致漏判）→ 当场修正并在报告「反自欺」节留痕。

## Compatibility

- 新技能不改动既有插件与宿主代码；仅新增文档/技能文件与三处登记行。
- `plugin-compliance-audit` 只加分工说明，不改其既有检查项。
- 上游新铁律 12d（改插件须 bump `plugin.json` + `web/package.json` 两处）作为合规判据使用。

## Non-functional Requirements

- 报告与清单必须能被**新会话零上下文**接手：每张卡含现象+证据 / 修法 / 落点 / 验收命令 / 红线 / 依赖。
- 提交须过机械门禁（卫生 + pilot 工件链 + 工程规则），不得 `--no-verify` 绕过。

## Interaction Design（交互设计）

**本任务自身无用户界面交互**（产出为文档、技能与清单；不新增任何页面或 UI 改动）。

被审查对象 Sems 的界面交互判据（已写入报告 I/V 区）：分支管理页签的「触发 → 结果」五态（loading / loadError / unavailable / empty / detached / opError / commits-loading / commits-error / commits-empty / commits-end）、删除分支二次确认（文案含 `branch -d` / 未合并会被拒 / 不动工作区 / 不影响远端）、错误态必须有重试入口、401 需给出「检查令牌」指引、加载指示器必须真的在转。

## Acceptance Criteria

- AC1 技能 `plugin-feature-review` 落盘，含八分区 ≥65 条检查项与证据等级要求。
- AC2 该技能在 plugin-development / plugin-compliance-audit / agent-workflow-core 三处登记。
- AC3 Sems 报告覆盖 70 项逐项结论，每项带证据等级与 file:line。
- AC4 报告含亮/暗两态对比度实测数值（WCAG 实算，非目测）。
- AC5 报告含后端运行时实测证据（401/400/404/409/200 语义）。
- AC6 报告结论可对上游两次强推复核（逐文件 diff 判定）。
- AC7 交接卡 ≥12 张，每张含现象 / 修法 / 落点 / 验收 / 红线。
- AC8 问题分流落 `Plugins/Sems/TODO.md`（插件级）与根 `TODO.md`（任务队列 + 宿主级）。
- AC9 工作日志落 `.forgeself/memory/2026-12-12.md`，含证据等级与决策记录。
- AC10 落盘文件通过提交内容卫生门禁（绝对路径 0 命中）。
- AC11 技能文件与三处登记须以 `Pilot: 2026-12-12-sems-feature-review` trailer 提交（技能不在豁免表内）。
- AC12 宿主不可用时相关复测记 Unknown，且报告明示「未做」而非沿用旧值。
