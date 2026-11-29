# Intent

> Task ID：2026-11-29-agent-trust-sources ｜ 日期：2026-11-29

## Problem

`docs/ai/research/2026-11-29-agent-trust-loop.md` 把第三方转写、中文意译、用户总结和本仓库的实施计划写在同一份文件里。标准和技能又把用户总结里的五条规则写成演讲内容。

## Why

调研负责材料是否真实。要做的事必须进需求、设计和任务工件，再按工件改。混在一份文件里，下次会把没核对过的句子当成原话。

## Expected Outcome

调研文档只保留已读材料、口述要点和「转写里没有」的清单。实施顺序和进度只出现在本目录。执行标准仍保留现有检查，但写明哪些能对上转写、哪些只是本仓库的约束。

## Constraints

不改 `scripts/check-agent-trust.cjs` 的判定。不改功能地图。不改业务代码。不提交 git。不把未播放的视频说成已经逐字核对。

## Success Criteria

- 调研文档不再出现实施顺序、待落实、要落地。
- 标准写明：唯一写入方和例外复审没有出现在已读英文转写里。
- `pnpm run check:agent-trust` 仍打印两行 PASS。
