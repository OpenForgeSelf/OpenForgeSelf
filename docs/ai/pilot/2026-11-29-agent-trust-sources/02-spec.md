# Spec

> Task ID：2026-11-29-agent-trust-sources

## Functional Requirements

1. 调研文档按材料分开：英文转写、中文意译、用户总结、未看的视频。
2. 口述只引用转写时间点。转写里没有的句子单独成节，并写明「没有看视频，不能证明现场没有」。
3. 调研文档不写本仓库的计划、进度和验证命令结果。
4. 执行标准保留现有检查，并写明出处：转写能对上的，与只来自本仓库或用户总结的，分开写。
5. `docs/README.md` 的定位行指向调研的事实记录和本目录的工件，不再指向调研里的实施顺序。

## Input

已读的 TextPurr 英文转写、已读的中文意译页面、用户粘贴的总结。

## Output

事实记录一份。本目录 00–07。标准、技能和 README 的出处表述。

## Business Rules

- 第三方转写不是主办方逐字稿。
- 中文页面自称为意译，不能升格成逐字稿。
- 本仓库已经在跑的检查可以保留，但不能改口说成演讲原话。

## Boundary Conditions

本任务停止在出处纠偏。不新增驱动应用的命令行，不重写功能地图，不放宽或收紧检查。

## Error Handling

技能文件必须仍包含「先复现」和 `node scripts/check-agent-trust.cjs`，否则现有接线检查失败。

## Compatibility

`pnpm run check:agent-trust` 的通过条件不变。

## Non-functional Requirements

调研正文不出现本机绝对路径，也不把工作区身份写进入库文档。

## Failure Modes

无已知问题类。`docs/11-troubleshooting/problem-classes/README.md` 没有 `trust` 或功能地图条目。本次不修缺陷。

## Interaction Design（交互设计）

无界面交互。本任务不改页面、不改插件视图、不增加用户可点的入口。验收只看文档表述和 `pnpm run check:agent-trust` 的输出。

## Acceptance Criteria

1. `docs/ai/research/2026-11-29-agent-trust-loop.md` 不含「实施顺序」「待落实」「要落地」。
2. 该文件写明视频未播放，并列出转写里没有的五条编号规则。
3. `docs/04-standards/agent-trust-loop.md` 写明唯一写入方和例外复审不是已读转写里的原话。
4. `docs/README.md` 不再把实施顺序指向调研文档。
5. `pnpm run check:agent-trust` 两行均为 PASS。

## Unknown

视频和原帖没有打开。幻灯片上是否出现过那五条规则，仍然未知。
