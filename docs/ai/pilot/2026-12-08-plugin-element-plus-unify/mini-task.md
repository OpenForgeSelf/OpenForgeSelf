# Mini-Task：各插件前端 Element Plus 统一（confirm/toast + 原生控件收口）

- **诉求来源**：用户要求除合理保留项外，各插件 UI 尽量使用宿主暴露的 Element Plus（EP）共享依赖，替代自研 ConfirmHost/ToastHost/NotifyHost 与大量原生 `<button>`/`<input>`；特性分支 `cursor/f4f71e61`（worktree bpuu，提交 `657e7960`）完成后合并入 `main`。
- **承前**：`2026-12-02-elbutton-migration` 已把手写按钮迁到 `el-button`；本卡扩展到 MessageBox/Message、Dialog、Input、Select、Upload、DatePicker、Drawer 等，并扩展宿主 `exposeSharedDeps` / `public/shared/element-plus.js`。
- **Interaction Design**：不改变信息架构与主流程；危险操作用 `ElMessageBox.confirm`；提示用 `ElMessage`；表单控件替换为 EP 组件时保留原 `disabled`/校验语义。合并冲突处保留 main 新能力（TodoTracker TaskComposer 抽屉新建、AgentHub 委派项目下拉），并补上 EP 版 `confirm`/`toast` 与危险操作确认。

## 背景与目标

插件前端为独立 Vite 预编译产物，EP 须经宿主 `window.__FORGE_SHARED__` 外部化引用。自研 Host 组件与原生控件导致主题不一致、e2e 选择器分裂（`.confirm-box` vs `.el-message-box`）。

## 范围与改动

- 宿主：`ForgeSelf.Web` 共享依赖暴露扩展；e2e 选择器对齐 EP。
- 插件：除 `design-system` 展厅对照与少量结构性保留（看板拖拽按钮、DirectoryPicker 自研树等）外，统一 `confirm.ts`/`toast.ts` 模式，删除 ConfirmHost/ToastHost/NotifyHost。
- 合并：130 文件级 diff（见 merge commit），AgentHub/TodoTracker 冲突以 main UI 为准 + 特性分支 EP 工具文件。

## 验收对照

- AC1 各插件 `confirm`/`toast` 走 EP MessageBox/Message，NotifyHost 等已删除且无运行时引用 → 05
- AC2 宿主 `pnpm -C ForgeSelf.Web lint` 与 `dotnet build ForgeSelf.slnx` 通过 → 05
- AC3 e2e 规格中确认框选择器使用 `.el-message-box` 等与 EP 一致 → 05
- AC4 合并后 AgentHub/TodoTracker 保留 main 功能且危险操作带确认 → 05

## 边界

- 允许：插件 `vite` external、`index.ts` 按需 `element-plus/es/components/*/style/css`、合理保留非 EP 展厅/拖拽/innerHTML 例外。
- 禁止：改 plugin.json 冻结字段、提交 `Plugins/ai-agent/` 发布 DLL、绕过 git hooks。

## 风险

- L2：插件 dist 未 bump 时构建脚本可能 skip，运行实例仍见旧 bundle，需另行 `build-plugin-web -Force` / package。
- 视觉：未做全插件三模式像素走查。