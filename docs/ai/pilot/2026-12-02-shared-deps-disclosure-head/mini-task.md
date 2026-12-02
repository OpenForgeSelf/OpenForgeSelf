# Mini-Task：插件依赖单一来源（A）+ AIAgent 折叠行首组件化（B）

- **诉求来源**：用户 2026-12-02 频道指令「不能一直用兼容做法」（seq 725）与「按永久解决的方案去完善」（seq 736）；方案定稿见频道 seq 748–756。
- **承前**：86e76304（手写按钮全量组件化为 el-button）落地后，宿主 vitest 靠 4 个包名 alias 把插件测试期的 vue/element-plus 钉到宿主实例——属兼容层；16 插件各自 pnpm install、各持 lock 与 node_modules，依赖漂移（宿主 EP 2.14.3 vs 插件 2.9.5/2.14.5、Vue 3.5.38 vs 3.5.42）。本卡按已批准的 A→B 永久方案收口。
- **Interaction Design**：无新增界面与交互。A 为构建/依赖治理（用户不可见）；B 为 DOM 等价替换——三个折叠行行首仍是原生 button，点击展开/收起、aria-expanded/aria-controls、图标槽与箭头同格叠加的版式契约全部保持，视觉与替换前一致（blocks.css 三条 hover/focus 规则未动）。

## 背景与目标

目标一（A）：全仓只保留宿主一份 Vue / Element Plus / vitest 工具链，删除测试期包名 alias 兼容层，改用 vite 官方 `resolve.dedupe` 钉单实例，并以新门禁 `check:shared-deps` 防回潮。目标二（B）：把 AIAgent 三个折叠行（思考/工具/分组）行首的「原生 button + 图标槽/箭头同格叠加」结构收进 `DisclosureHead.vue` 组件，消除 el-button 迁移中唯一的结构性例外，并把契约测试从软闸升级为文件级白名单。

## 范围与改动

- 16 插件 `package.json`：删除全部框架/工具链依赖声明（含 Sems），scripts 统一为宿主转发（test 7 个、check 4 个），删除误导性 build/dev/gallery，构建唯一入口 `scripts/build-plugin-web.ps1`。
- 删除 16 份插件 `pnpm-lock.yaml`（含 Sems 清理后重新生成的零依赖空壳）与 web/node_modules。
- 宿主 `ForgeSelf.Web/vitest.config.ts`：删 4 个包名 alias（保留 '@'），改 `resolve.dedupe`（vue/vue-router/pinia/element-plus/@element-plus/icons-vue/@vue/test-utils）。
- 新门禁 `scripts/check-shared-deps.mjs`：扫描插件 package.json，命中框架/工具链违禁清单即红；挂 `check:shared-deps` 并入 `pnpm check` 链尾。
- SmartTerminal 出树构建治本：vite.config 改 plugin.json 双路解析（原位 `../`、出树 `./`），`build-plugin-web.ps1` 把 plugin.json 拷入临时目录。
- 新增 `Plugins/AIAgent/web/src/agent-core/components/DisclosureHead.vue`；`BlockRenderer.vue` 三个折叠行行首改用；`widget-contract.test.ts` 契约测试升级为文件级白名单（5 个登记结构性控件之外出现手写 `<button>` 即红，登记后不再使用的文件也红）。
- 运行验收发现 AIAgent 两处模板的 ElButton 未显式导入，补齐共享组件导入，并将远程加载用例迁到现行工作区布局。

## 验收对照

- AC1 16 插件 package.json 无框架/工具链依赖声明，`check:shared-deps` PASS 且并入 check 链 → 05
- AC2 插件 lock 清理完毕（15 删 + Sems 空壳删），依赖声明单一来源 → 05
- AC3 宿主 vitest 无 alias、靠 dedupe 全量测试绿 → 05
- AC4 受影响插件出树构建通过（SmartTerminal 首次出树走通；AIAgent 产物与迁移批次字节一致）→ 05
- AC5 DisclosureHead 三处替换后契约测试（文件级白名单）全绿，DOM 结构等价 → 05

- AC6 当前工作区在浅色、深色和背景图模式可打开执行记录，加载的脚本与本地构建一致 → 05

## 边界

- 允许：插件 package.json/lock 清理、宿主 vitest 配置、新门禁脚本、AIAgent 组件与契约测试、远程加载用例、build-plugin-web 兼容性修复。
- 禁止：改业务逻辑与接口、动公共契约（Abstractions/plugin.json 冻结字段/宿主 API 形状）、动他人在途改动（`Plugins/AgentHub/plugin.json` 版本号不并入本批）、停启用户运行中的实例。

## 风险

- 删插件本地依赖后，开发期工具链完全依赖宿主：已用全量测试 + 出树构建双重验证；插件原位 build/dev 脚本已删，误用路径收敛到 build-plugin-web。
- dedupe 仅覆盖测试期；构建期插件 external 裸名本就不解析，单一实例由宿主 import map 保障（既有机制，未改动）。
- 已安装插件仍加载旧 bundle，需 package-plugin 重新打包才对运行实例生效（不在本卡范围）。
