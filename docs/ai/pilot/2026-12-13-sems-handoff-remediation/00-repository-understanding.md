# Repository Understanding

> 阶段：Stage 0｜事实盘点，只写实测到的事实。Task ID：2026-12-13-sems-handoff-remediation

## 仓库与基线

- 仓库：`OpenForgeSelf`（铸己匣），.NET 10 + Vue 3 + Element Plus 的插件宿主；前端 `ForgeSelf.Web`，插件在 `Plugins/<X>`。
- 远端名 `github`（github.com/OpenForgeSelf/OpenForgeSelf），跟踪分支 `main`；`origin` 是 Gitee 镜像。
- 本批基线：`github/main` = `9e2a369b`（上游两次强推重写后的结果）；本批起点 HEAD = `f8271455`（上一批审查产物，已推送）。

## 本批改动的边界

- **只动 Sems 插件切片 + 宿主 dev 工具链 + 门禁脚本**；不改 `plugin.json` 冻结字段、不改宿主 HTTP API 形状。
- 宿主层改动限于：`ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs`（dev-only 装载路径）、`ForgeSelf.Web/src/utils/pluginViewLoader.ts`（插件样式注入顺序）、`ForgeSelf.Web/src/styles/themes/workshop-forge.contrast.test.ts`（守卫用例）。

## 与本任务相关的关键事实（实测）

- 插件前端产物由 `scripts/build-plugin-web.ps1` 出树构建（宿主树内 vite 驱动），产物为 `web/dist/index.js` + `web/dist/style.css`；上游已删除 `pnpm -C Plugins/<X>/web build`。
- `element-plus/es/components/*/style/css.mjs` 每个都先 `import "../../base/style/css.mjs"` → `element-plus/theme-chalk/base.css`（7848 B，含 1 个 `:root` EP 默认 token 块）⇒ 任何引入哪怕一个 EP 组件样式的插件产物必带 EP `:root`；Sems 产物含 **2 个** `:root` 块、145,944 B。
- 宿主 `ForgeSelf.Web/src/utils/pluginViewLoader.ts` 原用 `document.head.appendChild(link)` 把插件样式追加在主题 CSS 之后 ⇒ 同特异性后者胜 → 浅色 token 被顶回 EP 默认。
- 生产态已构建的 `ForgeSelf.Api/wwwroot/index.html` 只有**一个** `<link rel="stylesheet">`（主题 / EP base / Tailwind 全打包其中）⇒ 运行期不存在独立的「主题节点」可锚。
- `Plugins/AgentHub/AgentHub.csproj` 原把 `RuntimeWorker/node_modules/**` 整棵拷进构建产物 ⇒ AgentHub 的 `bin` = 95,539 文件 / 541 MB，其余插件仅 7–128 文件。
- 宿主 dev 模式的 shadow-copy 装载（`ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs`）在**插件加载期**对整棵产物树做「全量枚举 + 逐文件 SHA256 + 全量复制」。
- ASP.NET Core MVC 的 `MvcJsonOptions.JsonSerializerOptions.MaxDepth` 默认 **32**（STJ 库侧 `MaxDepth=0` → 生效 64）；宿主 `AppBuilder.cs` 的 `AddJsonOptions` 只改 Encoder、未改 MaxDepth。
- 宿主 vitest 为 jsdom 环境（`ForgeSelf.Web/vitest.config.ts:24`）；但 jsdom **不实现特异性**，只按样式节点**挂载顺序**后者胜（真实浏览器按 DOM 位置）。
- `ForgeSelf.Web/vitest.config.ts:31-41` 的 `exclude:['**/*.spec.ts']` 优先于 `include` ⇒ `*.spec.ts` 用例永不执行。

## 本机环境限制（实测，反复命中）

- `dotnet test` 被沙箱阻断：testhost 对父进程 `OpenProcess` 被拒 → `Win32Exception(5)`；单工程 / `--filter` / `dotnet exec vstest.console.dll`（含 `--ParentProcessId:0`）四条路同错。
- `Remove-Item` / 删文件被安全策略拒；工作区相对路径写入被拦（须绝对路径）。
- 宿主**用户运行中的实例在 `:51888`**，禁止停/启/杀。
