# Final Report（07）

## 交付

- **A 依赖单一来源**：16 插件框架/工具链依赖声明全删（含 Sems），脚本统一宿主转发，16 份 pnpm-lock.yaml 与 web/node_modules 清理；宿主 vitest.config.ts 删 4 个包名 alias 改 `resolve.dedupe`；新门禁 `scripts/check-shared-deps.mjs` 挂 `check:shared-deps` 并入 `pnpm check` 链尾；SmartTerminal 出树构建缺陷治本（plugin.json 双路解析 + 脚本拷入）。
- **B 折叠行首组件化**：新增 `Plugins/AIAgent/web/src/agent-core/components/DisclosureHead.vue`，thinking/tool/group 三个折叠行行首收进组件（原生 button + 图标槽/箭头同格叠加，class 透传落根 button）；契约测试升级为文件级白名单，防僵尸豁免。
- 运行验收补齐两处 ElButton 显式导入并更新远程加载冒烟。`Plugins/AgentHub/plugin.json` 他人在途改动未并入。

## Validation

- `pnpm lint` → 0 errors（28 条既有 warning）；`pnpm check` → exit 0（组件约定 PASS、check:shared-deps PASS）；`pnpm test` → **135 文件 / 1376 用例全绿**。
- `build-plugin-web`：AIAgent index.js 112025 B（修复 ElButton 解析后）、SmartTerminal 88597 B（出树首次走通）。
- 提交门禁：design:check PASS、check-theme-tokens PASS（仓库根）、提交卫生与工程规则门禁过闸。
- agent-trust 独立门禁 FAIL(2) 为 HEAD 既有状态，与本批无关，待拍板另立项。

- 隔离宿主新版加载与三种外观冒烟 1/1 通过，后端冒烟 9/9 通过。运行与组件交互截图见频道附件。

## 遗留与后续

- 已安装插件重新打包（package-plugin）后才对运行实例生效。
- agent-trust 基线修绿待拍板。后端全量、其他端到端场景和真实模型执行未覆盖。
