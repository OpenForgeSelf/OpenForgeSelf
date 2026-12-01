# mini-task：主色实底文字改用 --primary-contrast，修复背景图模式文字透明（2026-11-30）

> 级别：轻量（15 文件、每处 1-2 行机械替换 + 1 个 token 定义 + 1 条白名单登记）。Intent/Spec/Plan/Task 合并本文件；Evidence/Review 单独产出。
> 风险评估：L1（纯样式 token 语义归位，视觉零变化，前端三段门禁 + 主题 token 门禁全绿）。

## Intent（为什么 / 做什么 / 到什么程度）
- **Problem**：用户开背景图模式后，「所有功能」页主色（橙）实底元素文字全透明——分类选中标签「全部」与每张功能卡片的「打开」按钮只剩橙色色块。像素级检查：按钮内部 1500 像素 100% 主色、0 文字像素。
- **Why（根因）**：12 个视图 18 处把 `color: var(--el-bg-color-page)` 借来当主色实底上的文字色；而 `ForgeSelf.Web/src/styles/themes/bg-image-mode.css` 在背景图模式把 `--el-bg-color-page` 重写为 `transparent`（为透出背景图，该行为正确且被 30+ 处背景用途依赖，不能动）→ 文字色=透明。普通亮/暗主题该变量为实色，恰好与主色有对比，故平时不可见。
- **Expected Outcome**：新增主色对比文字色 token 并归位 18 处语义；背景图模式下文字可见，普通亮/暗主题视觉零变化。
- **Constraints**：不改 bg-image-mode.css；不改门禁脚本；不引入 --fs-*/--surface-* 中间 token 层；不提交他人在途改动（McpCenter/AgentHub 5 文件）。
- **方案（用户拍板"治本"）**：主题亮/暗两段各加 1 行对比色 token，18 处 color 引用替换；背景用途保持原样。

## Spec（规格）
- **Functional Requirements**：
  1. `ForgeSelf.Web/src/styles/themes/workshop-forge.css` 亮色段新增 `--primary-contrast: #F4EEDF;`（紧随 #B45309 主色组）、暗色段新增 `--primary-contrast: #0B0908;`（html.dark 区）——两值取原 `--el-bg-color-page` 实色，普通主题视觉零变化。
  2. 12 个视图 18 处 `color: var(--el-bg-color-page)` → `color: var(--primary-contrast)`（每处均与 `background: var(--el-color-primary)` 成对，逐一人工核过上下文）。
  3. `--primary-contrast` 属品牌扩展 token（EP 无 primary 对比文字档，`--el-color-white` 恒白不随主题反色，暗色主色 #F59E0B 上白字对比不达标），登记 `scripts/custom-tokens-allow.json`（check:theme 门禁要求）。
  4. 计划外必要修复：`ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts` 的 `type Page` 改从 `@playwright/test` 导入（6de0f655 入库时即坏，HEAD 上 pnpm check 即红，非本次引入；与仓库其余 20+ spec 惯例一致）。
- **Boundary**：无运行态输入；纯前端样式 token 语义修正 + 1 行 e2e 导入修复。不改组件结构/交互逻辑/主题门禁行为。
- **Acceptance Criteria**：
  - AC1：旧写法 `^\s*color:\s*var\(--el-bg-color-page\)` 全前端 0 处；新写法恰 20 处（18 引用 + 2 定义）
  - AC2：`pnpm -C ForgeSelf.Web lint` 0 errors；`check` 全绿；`test` 1338 用例全过（既有 38 红基线为后端套件，零交集）
  - AC3：`node scripts/check-theme-tokens.mjs` PASS（新 token 已登记白名单）
  - AC4：背景图模式下暗/亮主题「全部」标签与「打开」按钮文字可见（computed color + 截图像素复核）

## Interaction Design
无界面交互变更——纯样式 token 语义归位（文字色取值），组件结构、事件、动效、可聚焦性均不变；无新增/修改交互流程。

## Plan（具体到文件）
1. `workshop-forge.css` 亮/暗两段各加 1 行 `--primary-contrast`（原实施用 `--el-color-primary-contrast` 名，pre-commit 主题 token 门禁拒绝未知 --el-* 引用——EP 官方清单不含该名，改名入品牌扩展白名单，语义不变）。
2. 12 视图 sed 批量替换 `--el-color-primary-contrast` → `--primary-contrast`（18 处）。
3. `scripts/custom-tokens-allow.json` tokens 数组登记 `--primary-contrast`（带理由与拍板日期）。
4. `e2e/trust/feature-map-reach.spec.ts` 一行导入修复。
5. 不碰：bg-image-mode.css、devtools/MessageInput 等 30+ 处背景用法、宿主运行实例、他人在途 5 文件。

## Task（工作单元）
- **Objective**：背景图模式下主色实底文字可见，普通主题视觉零变化，全部门禁绿。
- **Scope Allowed**：上述 15 文件 + 本 Pilot 工件链。
- **Scope Forbidden**：改门禁脚本行为；改 bg-image-mode.css；提交他人在途改动；push（须另批准）。
- **Verification Commands**：
  - `pnpm -C ForgeSelf.Web lint` / `check` / `test`
  - `node scripts/check-theme-tokens.mjs`
  - `rg -n "^\s*color:\s*var\(--el-bg-color-page\)" ForgeSelf.Web/src`（应 0 处）
  - dev :7013 + 背景图模式 + /all-features 读 computed color、截图
