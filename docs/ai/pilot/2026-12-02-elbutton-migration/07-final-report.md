# Final Report（07）

## 交付

- 宿主 `ForgeSelf.Web` 82 文件、15 个插件 100 文件，手写 `<button>` 约 929 处改为 Element Plus `<el-button>`，按主/镂空/次要/危险/文字/成功/警告映射，原语义 class 透传保留视觉兜底（合计 182 文件、+2383/-1805）。
- 插件主入口显式引入 `ElButton` 与 button 样式，保证预编译产物自足；DesignSystem 补测试期 devDeps 与 `ElButton` stub。
- `ForgeSelf.Web/vitest.config.ts`：测试期 alias 增加 `element-plus → 宿主`，消除插件自带 Vue 与宿主 Vue 的双实例。
- AIAgent 折叠行行首（thinking/tool/group）保留原生 `<button type="button">`：EP 的内层 span 会破坏「图标槽为行首第一个元素」的版式契约，契约测试守护。
- `docs/ai/pilot/2026-12-02-elbutton-migration/`：本工件链（mini-task + 05/06/07）。

## Validation

- `pnpm lint` → 0 errors（28 条既有 warning）；`pnpm check` → exit 0、组件约定门禁 PASS；`pnpm test` → **134 文件 / 1353 用例全绿**（修复前实测 55 红，见 05）。
- `build-plugin-web -Plugin AIAgent` → 构建通过（index.js 112 029 B / style.css 54 249 B）。
- 迁移覆盖计数：宿主原生 `<button>` 22 行 / `<el-button>` 411；插件原生 121 / `<el-button>` 530。
- 未做全量三模式视觉走查、未跑后端与 e2e（详见 05 第 6 节）。

## Review

- Final Decision：APPROVED（自评 + 项目负责人独立复跑），两处偏离（vitest alias、AIAgent 三个行首保留原生按钮）理由见 06。
- 待用户决定：`package-plugin` 重新打包让运行实例生效；旧按钮样式类清理；`c7dbee6d` 与此批的关系。
