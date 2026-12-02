# Evidence（05）

> 来源等级：除「诚实边界」外均为 Verified（本机实跑，命令 + 输出正文；2026-12-02 傍晚复跑，Sems 功能两条提交入库后的最新 HEAD 之上）。

## AC1 依赖单一来源与门禁（Verified）

- `git diff --cached --stat`：基础治理改动 38 文件，+239/-17780（删除主体为 16 份插件 pnpm-lock.yaml，约 1.77 万行）。
- `pnpm check` 链尾新门禁输出原文：

```
[check:shared-deps] PASS — 插件无框架/工具链依赖声明，全仓单一 Vue/EP 实例
```

- 16 个插件 package.json 中 build/dev/gallery 脚本已删；有测试的 7 个保留 test 转发（模板 `pnpm -C ../../../ForgeSelf.Web exec vitest run ../Plugins/<X>/web/src`），4 个保留 check/typecheck 转发。

## AC2 lock 清理（Verified）

- `git status`：15 份插件 lock 为 D；Sems lock 为本批清理后又被 `pnpm install` 重新生成的零依赖空壳（`importers: .: {}`），本批一并删除，16/16 收口。
- 插件 web/node_modules 删除属磁盘清理（未跟踪产物）；验证期间 Sems/web/node_modules 被再次拉起（疑本地调试所致，未跟踪，不影响依赖声明层面的单一来源结论）。

## AC3 宿主 vitest 去 alias 后全量绿（Verified）

```
pnpm check  → exit 0：vue-tsc 通过；eslint 28 problems (0 errors, 28 warnings，均为既有)
              [component-conventions] PASS（story 6 个 / ct.spec 6 个）
              [check:shared-deps] PASS
pnpm test   → Test Files 135 passed (135) / Tests 1376 passed (1376)
pnpm lint   → 0 errors（28 条既有 warning）
```

- vitest.config.ts 现仅存 '@' 路径别名；vue/element-plus/@vue/test-utils 等靠 `resolve.dedupe` 钉到宿主实例，无包名 alias。

## AC4 出树构建（Verified，本机复跑）

```
build-plugin-web -Plugin AIAgent        → index.js 112029 B / style.css 54249 B（与 elbutton 迁移批次字节一致）
build-plugin-web -Plugin SmartTerminal  → index.js 88597 B / style.css 17816 B（出树构建首次走通）
```

- 15 插件全量出树构建绿由前端开发侧本日实跑（频道 seq 772/774 记录）；本卡负责人抽查上述两个受本批源码/配置影响的插件复现一致。

## AC5 DisclosureHead 契约（Verified）

- `Plugins/AIAgent/web/src/agent-core/components/DisclosureHead.vue`：根元素原生 `<button type="button">`，图标槽与折叠箭头同格叠加，aria-expanded/aria-controls 齐备；class 由调用方传入并落根 button。
- `BlockRenderer.vue` thinking/tool/group 三处行首改用该组件；blocks.css 三条 hover/focus 规则零改动。
- `widget-contract.test.ts` 重写为文件级白名单：5 个登记结构性控件（折叠行行首、历史列表项、补全 option、菜单行、chip 删除×）之外出现手写 `<button>` 即红；白名单文件不再含手写 button 也红。全量测试含 AIAgent 组件测试 153 用例全绿。

## 提交门禁（Verified，本批提交前实跑）

```
check-style-tokens.mjs    → PASS：无新增硬编码色值，较基线减少 2045 处
check-design-compliance   → PASS：a(token族)=170 ≤ 基线 209，b/c/d 均 0
check-theme-tokens.mjs    → PASS（仓库根执行）：已校验 568 个 Element token；
                            自定义 token 白名单 6 命名空间 + 39 独立 token；文件级豁免 23 个
```

- 注意：check-theme-tokens 需在仓库根执行；从 ForgeSelf.Web 子目录执行时相对路径带 `..\` 前缀，文件级豁免匹配失效会报假红（TodoTracker tailwind.css 桥接层三处），pre-commit 从仓库根执行不受影响。


## AC6 运行与截图（Verified）

- Playwright 隔离宿主冒烟 1 项通过。新入口 HTTP 200、MIME 为 JavaScript、响应与本地构建的 SHA-256 一致。会话栏、输入区与执行记录面板均可见，未捕获页面异常及 HTTP 5xx。
- 浅色、深色及山雾背景图均已逐一切换，背景图加载成功。频道附件为 workspace-light.png、workspace-dark.png、workspace-image.png。
- 组件画廊用示例数据验证思考、工具调用、步骤分组的鼠标展开与 Enter 收起，悬浮时图标横坐标为 90 px。折叠和展开截图见频道附件。
- 后端冒烟 9/9 通过。其他端到端场景、后端全量和真实模型执行未覆盖。
- 运行初测暴露两处缺少显式 ElButton 导入。补齐后复跑，未再出现组件解析告警。宿主仍记录既有路由告警。
## 诚实边界

- `agent-trust` 独立门禁当前 FAIL(2)：持久化写入文件 42 vs 基线 41、AGENTS.md 技能表未登记信任闭环。经核验两项均为 HEAD 既有状态，本批未触碰任何 `.Save(`/`.InsertAsync(`；该脚本不在 `pnpm check` 链内、不拦提交，修绿需改基线并登记，待拍板。晨间报告中「pnpm check 挂在 agent-trust」表述有误——`pnpm check` 全链实测 exit 0，该项为独立脚本。
- 已安装插件实例仍加载旧 bundle，重新打包后才对运行实例生效。
