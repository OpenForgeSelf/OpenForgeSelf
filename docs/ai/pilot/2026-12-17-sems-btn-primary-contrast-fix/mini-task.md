# mini-task：Sems 背景图模式 .btn-primary 文字透明修复（1.6.2，2026-12-17）

> 级别：轻量（3 文件：修复本体 1 处 + 双版本 bump）。Intent/Spec/Plan/Task 合并本文件；Evidence/Review 单独产出。
> 风险评估：L1（纯样式 token 引用切换 + 版本号；单语义变更集；门禁全绿后入库）。

## Intent（为什么 / 做什么 / 到什么程度）
- **Problem**：用户开启背景图模式后，Sems 工作台运行页「启动」主按钮只呈现金色（--el-color-primary）底色，文字整体透明不可见（2026-12-14 运行页实证）。
- **Why（根因）**：`.wb .btn-primary` 旧写法 `color: var(--el-bg-color)`；宿主 `ForgeSelf.Web/src/styles/themes/bg-image-mode.css` 在 `.app-layout.has-bg-image` 下把 `--el-bg-color` 重定义为 `transparent`（为透出背景图，语义正确不能动）→ 文字色=透明。普通亮/暗主题该变量为实色，与金色主色有对比，故平时不可见。与宿主侧 2026-11-30 mini-task（--el-bg-color-page 借用族）同族问题，本次是其插件侧同类残留的补齐。
- **Expected Outcome**：背景图模式下按钮文字可见；普通/暗色主题视觉零变化。
- **Constraints**：不改 bg-image-mode.css；不引入中间 token 层；复用宿主已立品牌扩展令牌 `--primary-contrast`（2026-11-30 用户拍板建立，浅色 #F4EEDF / 暗色 #0B0908，已在 scripts/custom-tokens-allow.json 白名单登记；插件页面由宿主主题同一份 CSS 变量供给）。

## Spec（规格）
- **Functional Requirements**：
  1. `Plugins/Sems/web/src/workbench/workbench.css` 的 `.wb .btn-primary` 文字色 `color: var(--el-bg-color)` → `color: var(--primary-contrast, var(--el-bg-color))`（fallback 保留旧值兜底）。
  2. `Plugins/Sems/plugin.json` `Version` 与 `Plugins/Sems/web/package.json` `version` 同步 1.6.1 → 1.6.2（铁律 12d：漏 bump web/package.json ⇒ 发布链构建缓存判 [skip]，旧 dist 直接进 zip，2026-12-05 三插件实证）。
- **Boundary**：纯样式 token 引用 + 版本号；无逻辑/契约/交互变更，无新增依赖。
- **Acceptance Criteria**：
  - AC1：`git grep -n "btn-primary" -- Plugins/Sems/web/src/workbench/workbench.css` 中 `.btn-primary` 规则行含 `--primary-contrast`，不再裸用 `--el-bg-color` 当文字色。
  - AC2：`pnpm run check:theme` PASS（--primary-contrast 在既有白名单，pre-commit 实测 "Theme token check: OK"）。
  - AC3：Sems 前端重建产物 dist/style.css 含 `var(--primary-contrast, var(--el-bg-color))`（vite 出树构建 93 模块成功）。
  - AC4：`pnpm run package:plugin Sems -Force` 成包，包内 plugin.json Version=1.6.2.* 且包内 style.css 含修复串（文件级核验 True）。

## Interaction Design
无界面交互变更——纯 CSS 文字色 token 引用切换 + 版本号 bump；组件结构、事件、动效、可聚焦性均不变，无新增/修改交互流程。

## Plan（具体到文件）
1. `workbench.css`：.btn-primary 的 color 值替换，附根因注释防回退。
2. `plugin.json` / `web/package.json`：各 1 行版本号 1.6.1 → 1.6.2。
3. 不碰：bg-image-mode.css、宿主任何文件、同文件 line 77（.step.current .num）/ line 334（.info-badge）两处同类残留——非本次实证损坏点，留待用户决策单独批处理。

## Task（工作单元）
- **Objective**：背景图模式按钮文字可见，普通主题零视觉变化，版本链一致（1.6.2），可打包交付。
- **Scope Allowed**：上述 3 文件 + 本 Pilot 工件链（docs/ai/pilot/2026-12-17-sems-btn-primary-contrast-fix/）。
- **Scope Forbidden**：改 bg-image-mode.css；改门禁脚本；push（须另批准）。
- **Verification Commands**：
  - `git grep -n "btn-primary" -- Plugins/Sems/web/src/workbench/workbench.css`
  - `pnpm run check:theme`
  - `node ForgeSelf.Web/node_modules/vite/bin/vite.js build --config ForgeSelf.Web/.plugin-build-sems/vite.wrapper.config.ts --outDir <abs>\Plugins\Sems\web\dist --emptyOutDir`（沙箱出树构建兜底，见 plugin-development §3.2）
  - `pnpm run package:plugin Sems -Force` + ZipFile 包内抽查（plugin.json 版本 / style.css 修复串）

expected_files:
  - Plugins/Sems/web/src/workbench/workbench.css
  - Plugins/Sems/plugin.json
  - Plugins/Sems/web/package.json
