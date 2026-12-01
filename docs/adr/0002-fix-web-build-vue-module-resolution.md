# ADR-0002: Web build 修复 —— 插件源码 vue 模块统一解析到宿主 node_modules

- **Status**: Proposed（待 review 放行置 Accepted）
- **Date**: 2026-11-30
- **关联卡**: t_8e3b3b63（源头 t_c3d53312）

## Context

`t_c3d53312` 验收发现 `pnpm --dir ForgeSelf.Web build`（= clean + `vue-tsc -b` solution 四项目 + vite build）exit 2，1231 个 TS 错误，全部位于存量文件：两个插件 SFC（DbAdminView / SmartTerminalView）+ 1 个 e2e spec import 错。

取证结论（证据链见 `docs/ai/pilot/2026-11-30_t_8e3b3b63/05-evidence.md`）：

1. **插件 web 包是独立 pnpm workspace**（自带 package.json/lockfile），本仓构建前置只装 ForgeSelf.Web 依赖 → 插件 SFC 的 `import ... from 'vue'` 在宿主 TS program 内解析失败（TS2307）。
2. 隔离复现证明**文件无类型缺口**：同一 SFC 在 vue 可解析的独立工程 0 错。
3. 崩塌是**双因子**：vue 解析失败 × 宿主 program 全局类型注入（`vitest/globals` 单因子即可复现）→ volar 把 `<script setup>` 的模板上下文推断塌陷为 `{}`，模板全部绑定报 `Property 'X' does not exist on type '{}'`。
4. 插件源码**同时进入 app 与 ct 两个 program**（app 经 story 壳 import；ct 经 `ct/plugins-define.d.ts` 声明的挂载链），两 program 各自重复上报同一批错误（日志程序化 diff：615 唯一站点 ×2）。
5. e2e 的 1 个 TS2305 为独立代码错：spec 从 `fixtures/e2e` 导入 `type Page`，而该 fixture 仅导出 `test/expect`；仓库其余 spec 惯例从 `@playwright/test` 导入。

关键既有事实：`ForgeSelf.Web/ct/vite.config.ts` 早已把共享依赖**别名到宿主 node_modules 的同一份**（注释：「插件前端（Plugins/<X>/web）自己装了…共享依赖别名到宿主的同一份」）——运行层早已决定 vue 用宿主单实例，**类型层此前与运行层不一致**。

## Decision

1. `ForgeSelf.Web/tsconfig.app.json` 与 `tsconfig.ct.json` 的 `paths` 各增加 `"vue": ["./node_modules/vue"]`：插件源码内 `from 'vue'` 统一解析到宿主 node_modules 的 vue，与 vite 运行时别名同源（单实例）。
2. e2e spec 修为仓库惯例：`import type { Page } from '@playwright/test'`。
3. 被否备选（避免复审重提）：
   - **为 build 增加插件 workspace 安装前置**（`pnpm -C Plugins/*/web install`）：多两个安装步骤，CI/新 worktree 易漏；且插件 devDependencies 的 typescript ^5.8.2 与宿主 5.7.3 存在版本漂移，双类型环境引入新风险。
   - **`@ts-nocheck` / 把插件源码排除出 program**：掩盖根因，失去画廊消费面对插件组件的类型检查。

## Consequences

- **收益**：build 恢复绿（1231 → 0，三命令全绿）；vue 全仓单实例与运行时一致；插件组件在宿主 program 的类型检查保留。
- **代价**：paths 指向 `node_modules/vue` 目录，若未来执行构建前未装宿主依赖，报错为 TS2307（语义清晰的环境前置错误，可接受）；若插件 web 包未来需要不同 vue 版本，需引入按包嵌套别名策略，届时另立 ADR。
- **中性**：对宿主自身代码无行为影响（其 `vue` 导入此前经 node_modules 向上查找，解析结果为同一路径）；无新增第三方依赖。
