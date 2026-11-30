# Repository Understanding

> 阶段：Stage 0｜任务：2026-11-29-agent-trust-sources

## 项目结构

根目录有 `ForgeSelf.slnx`、`ForgeSelf.Api/`、`ForgeSelf.Web/`、`Plugins/`、`scripts/`、`docs/`。信任闭环的现有落点是 `scripts/check-agent-trust.cjs`、`scripts/agent-trust/`、`docs/feature-map/`、`.agents/skills/agent-trust-loop/SKILL.md`、`docs/04-standards/agent-trust-loop.md`。

## 技术栈

| 层 | 技术 | 依据 |
| --- | --- | --- |
| 前端 | Vue 3 + Vite + pnpm | `ForgeSelf.Web/package.json` |
| 后端 | .NET，插件在 `Plugins/` | `ForgeSelf.Api/ForgeSelf.Api.csproj` |
| 本任务 | 文档与技能文案 | 不改 `.vue`、`.cs`、检查脚本 |

## 架构特点

插件按目录隔离。宿主引用插件时带 `ReferenceOutputAssembly="false"`（`ForgeSelf.Api/ForgeSelf.Api.csproj`）。`scripts/check-agent-trust.cjs` 用固定短语检查技能是否仍写着「先复现」和 `node scripts/check-agent-trust.cjs`。

## 测试方式

本任务只跑 `pnpm run check:agent-trust`。它执行 `node scripts/check-agent-trust.cjs` 和 `node scripts/check-agent-trust.test.cjs`。

## 构建命令

```bash
pnpm run check:agent-trust
```

## 主要目录职责

| 目录 | 职责 |
| --- | --- |
| `docs/ai/research/` | 外部材料的事实记录 |
| `docs/ai/pilot/2026-11-29-agent-trust-sources/` | 本任务的需求、设计与执行记录 |
| `docs/04-standards/` | 仓库里正在执行的约束 |

## 代码组织方式

检查脚本按规则函数分块。功能地图一个插件一份 Markdown。本任务不改这些文件的行为。

## 现有工程规范

开发任务只走 `docs/04-standards/ai-native-engineering-workflow.md`。本任务不改变用户可见界面。`docs/11-troubleshooting/problem-classes/README.md` 检索 `trust`、`功能地图`、`feature-map`，没有命中。

## 适用问题类

无。本次是出处纠偏和文档职责拆分，不是缺陷修复。

## 候选低风险任务

把调研文档里的计划和进度挪走，并改标准与技能的出处表述，使「转写里说过」和「本仓库自己的检查」分开。

## 选择该任务的原因

用户要求调研只保留核对过的事实，计划进入需求、设计和工件，再按工件实施。检查脚本和功能地图已经在跑，本任务不改它们的判定。
