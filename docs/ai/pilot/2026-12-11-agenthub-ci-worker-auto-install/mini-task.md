---
risk: L1（单文件修复：AgentHub.csproj 的 RuntimeWorker 构建前置依赖补装；零宿主逻辑改动、零契约变化、零数据迁移；本地已装依赖场景行为不变）
feature: none                        # CI 发布链环境自足性修复，无特性卡
rollback: 还原 AgentHub.csproj 单文件即可（新增的 install 分支带条件守卫，回退后 CI 退回原失败态，无库表/配置迁移）
expected_files:
  - Plugins/AgentHub/AgentHub.csproj
  - docs/ai/pilot/2026-12-11-agenthub-ci-worker-auto-install/mini-task.md
  - docs/ai/pilot/2026-12-11-agenthub-ci-worker-auto-install/05-evidence.md
  - docs/ai/pilot/2026-12-11-agenthub-ci-worker-auto-install/06-review.md
  - docs/ai/pilot/2026-12-11-agenthub-ci-worker-auto-install/07-final-report.md
---

# Mini Task — AgentHub RuntimeWorker CI 构建自足：node_modules 缺失时自动 pnpm install（修复 tag 触发 Release 构建失败）

> Task ID：2026-12-11-agenthub-ci-worker-auto-install｜轻量形态（CI 构建链修复）｜risk: L1

## Intent

打 tag `v2.4.22.2612111730` 触发 GitHub Release 构建（仓库重建后首个 tag），CI 在 AgentHub 插件失败：

```
[AgentHub] RuntimeWorker TS 源码有变更（或产物缺失），执行 pnpm run build
'tsc' is not recognized as an internal or external command
WARN  Local package.json exists, but node_modules missing, did you mean to install?
AgentHub.csproj(107,5): error : RuntimeWorker 构建失败（pnpm run build exit=1）
```

定性：**环境自足性缺陷**，非本次 Sems 改动引入。`RuntimeWorker/dist` 不入库（gitignore 实证），CI fresh checkout 下 `BuildRuntimeWorker` target（Inputs/Outputs 判 dist 缺失）必然触发构建，但该目录无 node_modules（此前从未有 install 步骤），tsc 不存在 → publish 整链失败。本地能过纯因开发机已装依赖。

用户指令：tag 触发构建可用全插件 exe 版本。构建失败修复是达成该目标的必要路径。

## Spec

- `BuildRuntimeWorker` target 内、`pnpm run build` 之前：以 `RuntimeWorker\node_modules\typescript\package.json` 是否存在为判据（tsc 提供者，devDependencies 核心），缺失则执行 `pnpm install --frozen-lockfile`（有 pnpm-lock.yaml，可复现安装）。
- install 失败即 Error（与 build 失败同语义，不出包）。
- 幂等：本地已装 → 条件不满足 → 跳过 install，构建行为与改前逐字节一致。

## Interaction Design

无界面交互：本卡为构建链（MSBuild target）修复，无任何 UI/交互面变更。

## Plan / Allowed

- Allowed：`Plugins/AgentHub/AgentHub.csproj` 单文件 + 本 pilot 目录 4 工件。
- Forbidden：不动 RuntimeWorker 源码/tsconfig/package.json；不动其他插件与宿主；不改 target 的 Inputs/Outputs 判据；不 push（提交与 tag 重推经用户「直接推」授权链）。

## Task

1. csproj：BuildRuntimeWorker 前置条件 install 分支 + 失败 Error。
2. 本地冒烟：dotnet build AgentHub.csproj（XML 合法性 + 已装场景幂等路径不破坏）。
3. 提交（Pilot: trailer）→ push main → 重打新时间码 tag → 推送触发 Release → 监控至完成。

## 验收标准

- AC1：CI 全新环境下 RuntimeWorker 自动补装依赖并完成 tsc 构建（Release run 全绿为终判）。
- AC2：本地已装场景零回归（dotnet build 0 错误；node_modules\typescript 在位时 install 分支跳过）。
- AC3：产物 Release 含全插件可运行整包（QQNT layout）。
