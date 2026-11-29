# Repository Understanding

> 阶段：Stage 0｜任务：2026-11-29-agent-trust-landing
> 本目录覆盖已读演讲里的全部主张。已完成的只是其中 W1。

## 项目结构

根目录有 `ForgeSelf.slnx`、`ForgeSelf.Api/`、`ForgeSelf.Web/`、`Plugins/`、`scripts/`、`docs/`。相关落点：`scripts/check-agent-trust.cjs`、`scripts/check-agent-trust.test.cjs`、`scripts/agent-trust/baseline.json`、`docs/feature-map/`、`.agents/skills/agent-trust-loop/SKILL.md`、`docs/04-standards/agent-trust-loop.md`、`docs/07-decisions/not-taken-decisions.md` 的 073。演讲事实只在 `docs/ai/research/2026-11-29-agent-trust-loop.md`。

## 技术栈

| 层 | 技术 | 依据 |
| --- | --- | --- |
| 前端 | Vue 3 + Vite + pnpm | `ForgeSelf.Web/package.json` |
| 后端 | .NET，插件清单 `Plugins/*/plugin.json` | `ForgeSelf.Api/ForgeSelf.Api.csproj` |
| 检查 | Node | `package.json` 的 `check:agent-trust` |
| 运行应用 | 已有整栈脚本和 Playwright e2e | `scripts/dev-stack.ps1`，`ForgeSelf.Web/e2e/` |

## 架构特点

带 `frontend.route` 的插件各有一份功能地图。检查已核对依赖方向、散落源文件、选择器反引号，以及「如何进入」的菜单名和路由。`baseline.json` 记类选择器 681；2026-11-29 产品检查数到 683，因此整条检查命令目前失败。073 写明不整库禁注释、不重写应用骨架、不在未获明确要求时做外循环机器人。

## 测试方式

`node scripts/check-agent-trust.test.cjs` 用临时夹具。`node scripts/check-agent-trust.cjs` 扫真实仓库。插件冒烟在 `ForgeSelf.Web/e2e/plugins/<id>/`。

## 构建命令

```bash
node scripts/check-agent-trust.test.cjs
node scripts/check-agent-trust.cjs
```

## 主要目录职责

| 目录 | 职责 |
| --- | --- |
| `docs/ai/research/2026-11-29-agent-trust-loop.md` | 只记已读材料，不记要做的事 |
| `docs/ai/pilot/2026-11-29-agent-trust-landing/02-spec.md` | 全部主张、验收、明确不做 |
| `docs/ai/pilot/2026-11-29-agent-trust-landing/03-plan.md` | 全部工作项、顺序、文件 |
| `docs/feature-map/` | 用户能打开的功能 |

## 代码组织方式

插件按目录隔离。菜单和路由在 `plugin.json` 的 `frontend`。界面文案在插件的 Vue 或 e2e 里。

## 现有工程规范

开发任务按 `docs/04-standards/ai-native-engineering-workflow.md`。问题类检索 `trust`、`功能地图`、`feature-map`，没有命中。禁止智能体停、启、杀用户正在运行的宿主。

## 适用问题类

无。

## 候选低风险任务

见 `03-plan.md`。下一项未开工的是 W2。

## 选择该任务的原因

用户要求一份文档囊括所有要落实的主张，而不是只留下已经做完的进入文案核对。
