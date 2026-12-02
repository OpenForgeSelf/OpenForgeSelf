# Mini-Task：全项目手写按钮 → Element Plus el-button 迁移

- **诉求来源**：用户 2026-12-02 频道指令「全项目所有原生按钮通通改为 el-button 组件，区分主/镂空/次要/危险/文字等类型，干完为止」（seq 339），后续「继续」（seq 442）与「先把关于按钮修改这批全部提交并推送 main 分支」（seq 659）为授权与收口。
- **承前**：本批是 2026-12-01「编辑档案按钮文字透明」bug 的治本延伸。该单点已改 el-button（本地提交 c7dbee6d 未 push，仍待批准）；本卡把同类手写按钮全量组件化，从机制上消除「手写按钮借 --el-bg-color 当文字色、背景图模式文字透明」的整类缺陷。
- **Interaction Design**：全部为既有界面的控件替换，不改布局结构、不改交互流程、不新增页面。视觉对齐 Element Plus 类型语义：主操作 → `type="primary"`；镂空/次级强调 → `plain`；普通次要 → 默认按钮；删除/不可逆 → `type="danger"`；文字/幽灵 → `text`；成功/警告 → `success` / `warning`；小尺寸 → `size="small"`。原语义 class 透传保留作视觉兜底。非按钮语义的可点击元素（卡片、列表项、页签、tag 删除叉、自绘开关、下拉菜单项、设计系统展厅样册）一律不动。

## 背景与目标

宿主与 15 个插件前端长期混用原生 `<button class="btn btn-primary">` 等 60+ 套自建 class 体系，样式大量借用 Element Plus 的 CSS 变量（含 `--el-bg-color` 当文字色），在背景图模式下被置 transparent 而出现文字消失。el-button 由组件库统一负责文字色（`--el-color-white`），不再受该变量影响。

## 范围与改动

- 宿主 `ForgeSelf.Web`：82 文件 +1234/-695。
- 插件 `Plugins/*`：15 个插件、100 文件 +1149/-1110。
- 合计：**182 文件 +2383/-1805**，手写 `<button>` 转 `<el-button>` 约 929 处。
- 导入方式随运行形态区分：宿主按需自动导入；插件是独立预编译产物，主入口显式 `import { ElButton }` 并补 `element-plus/es/components/button/style/css`，保证插件自足。
- DesignSystem 补 devDeps `element-plus` / `vue`（对齐宿主版本，仅供其测试环境）；`ReleaseBoard.test.ts` 补 `ElButton` stub（用例只断言文案）。
- 刻意保留的非按钮语义元素与 `innerHTML` 字符串按钮共 139 处，明细见 05。

## 验收对照

- AC1 全项目手写按钮已组件化，剩余原生 `<button>` 仅为非按钮语义保留项，清单可复核 → 05
- AC2 宿主 `pnpm lint` / `pnpm check` / `pnpm test` 全绿 → 05（项目负责人独立复跑）
- AC3 15 个插件前端出树构建 `build-plugin-web` 通过，产物正常 → 05
- AC4 键交互语义不回退：表单提交按钮保留 `native-type="submit"`、`:disabled` 绑定不丢 → 05（抽查）

## 边界

- 允许：`.vue` 模板中按钮标签与 class 的替换、必要的组件/样式引入、测试 stub。
- 禁止：改业务逻辑、改接口、改插件清单冻结字段、动他人未完成的在途改动（`Plugins/AgentHub/plugin.json` 版本号属于他人改动，不并入本批）。

## 风险

- 视觉回归风险：语义 class 透传 + Element Plus 主题变量级联已降低；未做全量三模式视觉走查（见 05 诚实边界）。
- 插件过期构建风险：源码已改，但已安装插件实例仍跑旧 bundle，需走 package-plugin 才对运行实例生效（不在本卡范围）。
