# Evidence

## Task

2026-11-29-agent-trust-sources

## Changed Files

- `docs/ai/research/2026-11-29-agent-trust-loop.md`：只保留已读材料、口述时间点和转写里没有的内容。
- `docs/04-standards/agent-trust-loop.md`：检查保留，写明第 3、5 条不是已读转写原话。
- `.agents/skills/agent-trust-loop/SKILL.md`：写明「先复现」来自本仓库缺陷流程。
- `docs/README.md`：定位行改到本目录。
- 本目录 00–07。

## Build

未改编译目标。未跑 `dotnet build`。

## Unit Test

命令：`pnpm run check:agent-trust`

结果：失败。等级：Verified。正文：

```text
[trust] FAIL trust.selector ForgeSelf.Web/e2e: e2e 类选择器从 681 增到 682。新定位优先用角色、ARIA 或 data 属性
check-agent-trust: FAIL (1)
```

这次改动的文件不参与类选择器计数。另一次计数：当前工作区 682，`HEAD` 686。唯一与 `HEAD` 不同的 e2e 文件是 `ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts`，该类选择器从 28 减到 24。基线 681 记在未入库的 `scripts/agent-trust/baseline.json`。本任务不允许改基线或该 e2e 文件。

## Integration Test

未跑。

## E2E

未跑。

## Static Analysis

在调研文档中检索「实施顺序」「待落实」「要落地」，没有命中。

## Screenshots

无界面改动。

## Known Limitations

英文材料是 TextPurr 的第三方转写，不是主办方逐字稿。视频和原帖没有打开。幻灯片上是否出现过那五条规则，仍然未知。

## Unresolved Issues

`pnpm run check:agent-trust` 未通过。原因在既有类选择器计数，不在本任务允许修改的文件里。
