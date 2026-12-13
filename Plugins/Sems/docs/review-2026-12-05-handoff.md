# Sems 功能交付审查 · 问题交接清单（2026-12-12 · 基线 9e2a369b）

> 用途：把《功能交付审查 · 第三轮复核版》的结论拆成**可独立开新会话处理的工作单元**。每张卡自包含：新会话只需读本文件 + 报告 `Plugins/Sems/docs/review-2026-12-05.md` 即可开工，不必带上下文。
> 基线：上游 `github/main` = `9e2a369b`（工作区已对齐）。工作区已有本地改动（审查报告、TODO、技能文件）**勿回退**。
> 红线（AGENTS.md）：不动用户运行中的宿主实例（`:51888`）、不删库/删目录、密钥不入库、PowerShell 一律 `pwsh`、取读数看日志正文不看 exit code。
> 门禁契约四命令：`dotnet test ForgeSelf.slnx --nologo` / `dotnet build ForgeSelf.slnx --nologo` / `pnpm -C ForgeSelf.Web lint` / `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"`（本机 testhost 被沙箱阻断 → 后端测试证据要在 CI/常规机取）。

---

## 收口结论（2026-12-13 · 本批 15 张卡全部落地）

> 证据链：`docs/ai/pilot/2026-12-13-sems-handoff-remediation/`（00–07 八件齐全，`verify-pilot-artifacts.ps1` PASS）。
> **原文一律保留**（下面的卡片正文仍是原始问题描述，便于追溯；结论看本表）。

| 卡 | 结论 | 落地要点（一句话） |
|---|---|---|
| S1 | **已修** | 根因翻案：非死锁，是 dev 模式 shadow-copy 在插件加载期「全量枚举+SHA256+全量复制」（AgentHub bin 95,539 文件 / 541 MB ≈ 10.5 分钟/次启动）→ 哈希与复制**共用同一份枚举** + 只按**目录名**排除 `node_modules`；宿主 **27.2 s 绑 7301**、三档 A/B 全 UP。 |
| S2 | **已修** | `AgentHub.csproj` 的 `<Error Condition>` 补 `!= ''` 并拆两条文案；**全仓 build 0 错误**（4m39s）。 |
| S3-A | **已修（治标）** | 插件 CSS 插到宿主样式**之前**（`insertBefore`）；浅色 `--el-color-primary` `#409eff`→`#B45309`、`--el-bg-color-page` `#f2f3f5`→`#F4EEDF`；暗色不变；AIAgent 同验 ⇒ 类级。 |
| S3-B | **只交思路（待拍板）** | 产物层治本需架构决策（构建期不打包 EP base.css / 宿主统一托管 118 个 EP 变量）—— 属用户拍板项。 |
| S3-C | **已落（故意红）** | 新 `scripts/check-plugin-style-tokens.mjs` 报红 5 插件 10 处 —— **设计意图**，不误伤 DesignSystem；**暂不接 CI**（接了当前基线秒红），已登记 TODO。 |
| S4 | **已修（含前端）** | 后端写与读解耦（`OkWithRefreshFailure`：success 仍 true + `refreshFailed`/`refreshMessage`）；**前端消费由主代理补做**（HTTP 层把信封字段搬到 data + 两视图提示「已提交，但状态刷新失败」+ 单独再刷一次 + 5 例守卫）。 |
| S5 | **已修** | 三个断点全修 + 新增 Git 主链路；**复跑 6 passed / 0 failed（23.6m，日志正文）**；唯一真缺陷（`SpecPanel.vue:91` 按钮不触发 submit）已加 `native-type="submit"`。 |
| S6 | **已修** | 六处表面亮/暗两态**全部 ≥4.5:1**（最差 1.63:1 → 5.71:1）；spinner `animationName` `none`→`git-spin-fcca32fe`；`prefers-reduced-motion` 下归零；交出「S3 修好的 vs 插件自身」拆分表。 |
| S7 | **已修** | 竞态世代守卫 / 总闸合并 / 错误可恢复 + 401 指引 / 分支名行内校验零请求 / 禁用原因可见 —— 真浏览器四场景实测 PASS；插件 vitest 10 文件 / 81 例全绿。 |
| S8 | **已修** | `catch(Exception)` 全兜底 + 取消；`skip` 上限 1000；N+1 消除（`GetAll=0 GetCommands=0 Get=1`）；409 文案区分；分支名语义守卫；审计行进宿主日志。 |
| S9 | **只交思路（待拍板）** | MCP 默认无鉴权属宿主级默认策略变更 → 只交思路，不擅自改。 |
| S10 | **已修** | 新 `GitErrorSanitizer.cs` 单一实现点（URL userinfo 整段 / 盘符 / UNC / POSIX 路径）；探针 8 例全 PASS；**主代理补了 `GitStatusService.cs:416` 残留泄漏**（HTTP 与 MCP 共用出口）。 |
| S11 | **已修** | 折叠深树守卫由**假阳性（永远绿）**改为真守卫 —— 先红后绿反证（32→PASS；改 64→FAIL；改回→PASS）；三端点补 HTTP 层矩阵；前端 3 文件 42 例 → 6 文件 60 例。 |
| S12 | **已修（归因翻案）** | 实测推翻原报告的「实为 64」：上限确为 32，来源是 **ASP.NET Core MVC 的 `MvcJsonOptions.MaxDepth`**（STJ 库侧 0→生效 64）；两份需求文档补视觉条款、`ui-design-brief.md` 新增模块 22；**四处出处已补正（原文保留）**。 |
| S13 | **已修** | 七项全落地；ARIA 照抄仓内 `ModeBar.vue`；面板改 `v-show` 常驻 DOM（`aria-controls` 目标存在）；design:check 色值 466 与 a=170 均未变。 |
| S14 | **已修（剩 1 条需 ADR）** | `classify-risk.ps1` 加 `-Format json` + `-SelfTest`；`dev-stack.ps1` 路径绝对化；构建通道统一为 `scripts/build-plugin-web.ps1`；`check-agent-trust` FAIL **5→1**（剩 AGENTS.md 登记项需 ADR）；`style-token-baseline` 口径改**文件级增量**（空槽 2016→0）。 |
| S15 | **已修** | `workshop-forge.contrast.test.ts` 补运行时级联校验；`it.fails` → 两条硬断言 + **带电证明**；新增 `normalizeStyleSheetOrder()` / `normalizeColor()`。 |

**本批自办的三件事**：① S4 前端消费 `refreshFailed`（卡上原标「归 S6/S7 批」）；② `GitStatusService.cs:416` 残留泄漏（S10 点名、无权改）；③ `SpecPanel.vue:91` 提交语义（S5 e2e 唯一真缺陷）。

**未做（不属本批可决）**：S3-B、S9、AGENTS.md 补信任闭环登记、AGENTS.md lint 基线登记值、CI 空转 install step、DESIGN.md 圆角口径、ADR-0005 / ADR-0006 —— 详见根 `TODO.md`。

---

## 0. 速查表

| # | 卡片 | 优先级 | 阻断什么 | 体量 | 依赖 |
|---|---|---|---|---|---|
| S1 | 宿主启动挂起（AgentHub 单独加载即挂） | **P0** | dev-stack / e2e / 一切 UI 走查与运行时验证 | 中 | — |
| S2 | AgentHub MSBuild 条件缺陷阻断全仓构建 | **P0** | 全仓 `dotnet build` | 小 | — |
| S3 | 插件产物 `:root` 污染宿主 token（类级） | **P0** | 亮色主题全站错乱（4+ 插件） | 大 | S1（需运行时复验） |
| S4 | 「写成功却报失败」问题类（2 处实例） | **P0** | 用户重试拿 409 / 误判远端状态 | 中 | — |
| S5 | 插件 e2e 整体失效 + Git 主链路零覆盖 | **P0** | 交付证据链 | 中 | S1 |
| S6 | 对比度不达标 + spinner 不转 + 无动效降级 | **P0** | 用户可见缺陷 | 中 | S3 |
| S7 | 竞态 / 状态闸 / 错误可恢复 / 错误契约 | **P1** | 界面显示错误状态 | 中 | S4 |
| S8 | 后端健壮性：异常兜底 / 取消 / 分支名语义 / skip 上限 / N+1 | **P1** | 500 空体、游离态、大仓卡死 | 中 | — |
| S9 | MCP 默认无鉴权 + 默认放行 → 任意命令执行 | **P1** | 本机可达即得命令执行权 | 大 | — |
| S10 | stderr 回显脱敏（凭据外泄） | **P1** | 凭据进响应体/DevTools | 小 | — |
| S11 | 测试覆盖缺口（新端点/折叠徽标/推送文案） | **P1** | 回归防线 | 中 | S5 |
| S12 | 文档回填 + 折叠根因归因修正 | **P2** | 验收定义不含视觉/明暗 | 中 | S6 |
| S13 | 前端布局与可访问性（裁切/字号/ARIA/胶囊/tab） | **P2** | 可用性与规范 | 小 | — |
| S14 | 仓库级零散（trust 5 项 / classify-risk / token 基线 / dev-stack 路径） | **P2** | 门禁噪声 | 小 | — |
| S15 | 宿主 token 守卫盲区（只解析主题文件，不校验运行时级联） | **P2** | 守卫形同虚设 | 小 | S3 |

---

## S1 · 宿主启动挂起：单独加载 AgentHub 即挂（上游回归）· P0

**现象（已实测复现 4 次）**：宿主进程 CPU 空转（≈60% 单核）、日志停在「插件扫描完成，共发现 N 个插件」、**从不绑定端口 7301**、stderr 空、无子进程。

**二分证据（受控 A/B）**：

| 插件集合（`dev-stack.ps1 -PluginsDir` + NTFS 联接） | 结果 |
|---|---|
| 空目录 | **UP**（约 10 s 绑定端口） |
| `{AIAgent}` | **UP** |
| `{AgentHub}` | **HANG**（复现 2 次） |
| `{AgentHub,AIAgent}` / 前 5 / 前 11 / 全量 23 | HANG |

⇒ 与数据根无关、与插件数量无关，**锁定 AgentHub 插件加载/初始化**。

**嫌疑点（Inferred，未证实）**：本轮上游把「插件项目概念对齐宿主共享清单」推进到 AgentHub（`AgentHubPlugin.cs:106-112` 在 DI 注册期解析宿主 `IProjectRegistry`），可能与宿主启动顺序互锁；另 `AgentHubPlugin.cs:122-151` 的 `ResolveOarWorkerOptions` 会从 `AppContext.BaseDirectory` 向上探测 `Plugins/AgentHub/RuntimeWorker/dist/index.js`。

**修法**：定位真实死锁点后修（优先怀疑：插件初始化期同步解析宿主服务 / 插件 `Initialize` 内阻塞等待）；修法可以是「把宿主服务解析延后到首次请求」「初始化改为异步且不阻塞宿主启动」「或对 AgentHub 单独做启动期跳过」。**不要**用「把 AgentHub 从插件目录挪走」当修法——那是绕过。

**落点**：`Plugins/AgentHub/**`（主）、必要时 `ForgeSelf.Api/Plugins/PluginManager.cs`（加载阶段日志与顺序）。

**验收**：
```bash
pwsh scripts/dev-stack.ps1 -NoOpen          # 必须在 60 s 内绑定 7301
# 二分复测：空插件目录 / {AIAgent} / {AgentHub} 三档全 UP
```
外加：宿主日志出现「插件加载顺序」与「所有插件加载启动完成」两行。

**红线**：不碰用户 `:51888` 实例；只用 dev-stack 隔离实例；teardown 只杀本次进程。

---

## S2 · AgentHub.csproj MSBuild 条件缺陷：全仓构建失败 · P0

**现象**：`dotnet build ForgeSelf.slnx --nologo` → **1 错误**：
`Plugins/AgentHub/AgentHub.csproj(111,5): error : RuntimeWorker 依赖安装失败（pnpm install exit=）。请在该目录手动 pnpm install 后重试。`

**根因（已验证）**：`AgentHub.csproj:106-112`
```xml
<Exec Condition="!Exists('RuntimeWorker\node_modules\typescript\package.json')" ...>
  <Output TaskParameter="ExitCode" PropertyName="RuntimeWorkerInstallExit" />
</Exec>
<Error Condition="'$(RuntimeWorkerInstallExit)' != '0'" ... />
```
安装 Exec **有**跳过条件（typescript 已就位即跳过，注释明写「本地已装则跳过」），但 `<Error>` **没考虑属性未被赋值** → 属性为空串 → `'' != '0'` 成立 → 构建失败，且信息误导（`exit=` 为空）。手工 `pnpm -C Plugins/AgentHub/RuntimeWorker install` 本身是好的（`Already up to date`）→ **不是依赖问题，是条件表达式写错**。

**修法**：`<Error Condition="'$(RuntimeWorkerInstallExit)' != '' AND '$(RuntimeWorkerInstallExit)' != '0'" ...>`（或跳过分支显式把属性置 0）。**顺手**：属性为空时的错误文案要能区分「未执行」与「执行失败」。

**落点**：`Plugins/AgentHub/AgentHub.csproj:106-115`。

**验收**：
```bash
dotnet build ForgeSelf.slnx --nologo      # 期望 0 错误（当前绕过法：先 pnpm -C Plugins/AgentHub/RuntimeWorker run build）
```
回归：删除 `RuntimeWorker/node_modules/typescript` 后重跑 → 应走「自动 pnpm install」分支并成功（不能靠绕过掩盖）。

**红线**：不删用户的 `node_modules`（本机验证可用隔离临时目录）；`.ps1` 保持 UTF-8 BOM。

---

## S3 · 插件产物 `:root` 污染宿主 token（类级）· P0

**现象**：插件页浅色下宿主 token 被整体顶回 EP 默认 → **同一页面两套主题**（宿主暖白顶栏 + 插件冷灰蓝区）。实测浅色 token：`--el-color-primary:#409eff`、`--el-bg-color-page:#f2f3f5`、`--el-color-error:#f56c6c`、`--el-text-color-primary:#303133`、`--el-fill-color-lighter:#fafafa`、`--el-border-color-lighter:#ebeef5`（宿主主题值应为 `#B45309`/`#F4EEDF`/`#C0392B`/`#14110F`）。

**机制（已钉死，非归纳）**：
1. `element-plus/es/components/*/style/css.mjs` **每个**都先 `import "../../base/style/css.mjs"` → `element-plus/theme-chalk/base.css`（7848 B，内含 **1 个** `:root` EP 默认 token 块）⇒ **任何引入哪怕一个 EP 组件样式的插件，产物必带 EP `:root`**。
2. `ForgeSelf.Web/src/utils/pluginViewLoader.ts:73-77` 用 `document.head.appendChild(link)` 把插件 CSS **追加在主题 CSS 之后** → 同特异性（`:root` 0,1,0）后者胜 → 浅色 token 被顶回 EP 默认；暗色因 `html.dark`（0,1,1）幸免。
3. 上游新守卫 `79d19733`（PC-045）**强制**插件显式 `import { ElXxx } from 'element-plus'` + `src/index.ts` 按需引入组件 style/css → **在制度上固化污染**。
4. 产物实证：Sems `web/dist/style.css` 96,919 B → **145,944 B（+50%）**、2 个 `:root` 块；波及 Sems / AIAgent / AgentHub / McpCenter；toast/confirm 迁到 EP Message/MessageBox 后**弹层与 toast 也吃 EP 默认色**。

**修法（三层，缺一不可）**：
- **A 加载层（治标但立竿见影）**：`pluginViewLoader.ts:73-77` 把插件 `<link>` **插到 `<head>` 最前**（`document.head.prepend(link)`），保证宿主主题后置覆盖 → 浅色 token 回到主题值。
- **B 产物层（治本）**：宿主统一托管 EP 主题变量，插件产物**不再自带 EP 基础样式**（`base.css` 的 `:root` 不进产物）——需要上游 EP 侧配合（`element-plus/es/components/*/style/css.mjs` 必然带 base）。
- **C 守卫层（防复发）**：新增门禁脚本，扫描**全部** `Plugins/*/web/dist/style.css`，含裸 `:root` token 块即红。**实现要点**：取**完整** `:root{...}` 块（EP 块实长 4822 字符，用 `[^}]{0,1200}` 截断匹配会漏判——第二轮就因此把 4 个污染插件全报成 clean）。

**落点**：`ForgeSelf.Web/src/utils/pluginViewLoader.ts`（A）、插件构建链与 `element-plus` 打包方式（B）、新门禁脚本 + `scripts/ci/run-gates.ps1`（C）。

**验收**：
```bash
pwsh scripts/build-plugin-web.ps1 -Plugin Sems
# 产物 style.css 不应含裸 :root token 块
# 宿主起来后：
#   getComputedStyle(document.documentElement).getPropertyValue('--el-color-primary')
#   亮色下必须是 #B45309（不是 #409eff）
```
**红线**：不得为了「让守卫变绿」而删掉插件真实需要的 EP 组件样式；改动须覆盖 4 个受影响插件，不只 Sems。

**建议**：走 `problem-class-closure` 做类级归档（与 PC-025 同族新形态）。

---

## S4 · 「写成功却报失败」问题类（2 处实例）· P0

**现象**：写操作成功后**再回读**状态，回读失败 → 整体返回 `success=false`，但操作**已落地** → 用户重试拿 409 / 误判远端没推上去。

**两处实例**：
- `Plugins/Sems/Services/GitBranchService.cs:396-407`（`RunOpsResult` → `ListFor` `:410`）：建分支已成功，`for-each-ref` 回读失败 → 报「分支名已被占用」类失败 → 重试拿 **409**。
- `Plugins/Sems/Services/GitRemoteService.cs:150,169`（`RunGit`/`RunPush` 成功后直接 `return _status.GetStatus(projectId)`）：远端已更新/本地已快进，却报失败。
- 关联：`GitRemoteService.cs:145-149`（pull 失败分支不回读状态）→ 分叉被拒时 fetch 部分已推进 `origin/main`，面板 ↑↓ 仍是旧值，下次手动刷新才突变。

**修法**：**写与读解耦** —— 写操作的成功判定只看写命令自身的退出码；回读失败**不改变**写操作的成败语义，改为「写成功 + 附提示（列表/状态刷新失败）」，列表刷新交给前端单独触发。错误契约建议：`{success:true, data:<写结果>, message?:'已提交，但状态刷新失败'}` 或在响应里加 `refreshFailed:true`。

**落点**：`GitBranchService.cs:396-410`、`GitRemoteService.cs:145-169`；前端 `GitBranchesView.vue` / `ProjectGitView.vue` 的成功后刷新逻辑。

**验收**：
1. 制造回读失败（把 `git` 换成一个会成功但回读失败的桩，或临时改坏 `for-each-ref` 路径）→ 断言写操作仍 `success=true`，且分支真实存在。
2. 重试同一操作**不再**拿到 409（幂等语义：已存在应返回 409 + 「已存在」而非「创建失败」——见 S4 顺带把 409 的文案区分开）。
3. 两处实例都要有单测。

**红线**：不要用「吞掉异常」糊过去——回读失败的**信息**要传给用户。

---

## S5 · 插件 e2e 整体失效 + Git 主链路零覆盖 · P0

**现象**（新基线实测）：`pnpm -C ForgeSelf.Web test:e2e -- e2e/plugins/sems` → **0 通过**（1 failed + 4 did not run），失败点 `sems.spec.ts:195`。三个断点：
1. **选择器陈旧**：断言 `.sems`，真实根类是 `.sems-root`（`Plugins/Sems/web/src/SemsView.vue:22`）+ `.wb`（`WorkbenchView.vue:96`）；`.sems` 只属「经典视图」`LegacySemsView.vue:2`（默认不渲染）。用例最后一次更新 2026-10-30，工作台重构 2026-11-19 → 断言停在重构前。实测补充：首道等待（`:166`，含 `.plugin-view-state--loading`）能通过 → 路由已注册、**不是加载失败**，纯粹是选择器选不中。
2. **`mode:'serial'`**（`:140`）→ 一条失败即吃掉整文件。
3. **MCP 响应解析**：服务器回 SSE（`event: message…`），用例无条件 `res.json()`（`:409`）→ `SyntaxError`；用例自己声明了 `Accept: application/json, text/event-stream` 却只按 JSON 解析。

**修法**：
- 选择器改 `.sems-root`（或加稳定的 `data-test`，别依赖类名）；
- `mode:'serial'` 拆开（共享 SQLite 库会撞写锁 → 改成**文件级串行、用例级独立**或按用例独立数据根）；
- MCP 用例解析兼容 SSE（按 `content-type` 分支）；
- **补 Git 分支管理主链路用例**（`data-test` 埋点已齐全）：列分支 → 建分支 → 切分支 → 删分支（含二次确认取消零请求）；
- 跑前先 `pwsh scripts/build-plugin-web.ps1 -Plugin Sems`（上游已删 `pnpm -C Plugins/Sems/web build`）。

**落点**：`ForgeSelf.Web/e2e/plugins/sems/sems.spec.ts`（+ 可能需要 `ForgeSelf.Web/e2e/helpers/`）。

**验收**：`pnpm -C ForgeSelf.Web test:e2e -- e2e/plugins/sems --reporter=list` → 落盘日志正文「X passed」（**5/5 + 新增 Git 用例**），不以 exit code 当证据。

**依赖**：**S1 必须先解**（宿主起不来，e2e 跑不了）。

---

## S6 · 对比度不达标 + spinner 不转 + 无动效降级 · P0

**实测（亮/暗两态，`getComputedStyle` 实算 WCAG）**：

| 表面 | 选择器 | 亮色 | 暗色 | 判据 |
|---|---|---|---|---|
| 提示文案 12px | `.br-hint`（`GitBranchesView.vue:340`） | **3.18:1** ❌ | 5.63:1 ✅ | <4.5 |
| 提交短 SHA 12px | `.br-row__head`（`:373`） | **2.80:1** ❌ | 4.81:1 ✅ | 连非文本阈值都不到 |
| 「当前」徽标 11px | `.br-row__badge`（`:369-372`） | **2.78:1** ❌ | 8.76:1 ✅ | 白字 on `--el-color-primary` |
| 当前行原因 12px | `.br-row__reason`（`:375`） | **3.12:1** ❌ | 5.59:1 ✅ | |
| **「创建分支」禁用按钮** | `.br-create .el-button--primary span` | **1.63:1** ❌ | **2.39:1** ❌ | 两态都不达标 |
| 复选框标签 14px | `.br-create .el-checkbox__label` | **2.50:1** ❌ | 9.25:1 ✅ | |
| 分支名 / 计数徽标 | `.br-row__name` / `.br-list-count` | 11.73 / 10.99 ✅ | 17.47 / 16.54 ✅ | |

**另两项**：
- **spinner 不转**：`.spin{animation:br-spin}`（`:396`）在 `<style scoped>` → 编译为 `.spin[data-v-…]`，而图标由 `v-html` 注入（`icons.ts:40`）**拿不到 scope 属性** → 选择器永不匹配（产物层实证 + 运行时 `animationName=none`、`getAnimations().length=0`）。
- **`prefers-reduced-motion` 命中 0 次**（Sems 是仓库唯一例外，AIAgent/DbAdmin/DesignSystem/AgentHub 都有）。

**修法**：
- 被污染 token 造成的部分 → **走 S3**（宿主层），插件侧不要自己写死颜色去「对冲」污染；
- 插件自身项：次要文案（`.br-hint`/`.br-row__head`/`.br-row__reason`）把 `opacity:.5~.55` 降级改成**实色 secondary token**；禁用主按钮文字色改 `--el-text-color-placeholder`；
- spinner：`:deep(svg.ic.spin)` 或全局化 `.wb svg.ic.spin`；
- 补 `prefers-reduced-motion` 降级块。

**验收**：真实宿主 + 真 git 夹具仓库，六处取 `getComputedStyle` 实算 ≥4.5:1（亮暗各测一遍），数值写进 `Plugins/Sems/docs/ui-design-brief.md`；spinner 取 `animationName !== 'none'`。

**依赖**：**S3**（token 层）、**S1**（要起宿主复测）。

---

## S7 · 竞态 / 状态闸 / 错误可恢复 / 错误契约（前端）· P1

**逐条**：
1. **竞态**：`GitBranchesView.vue:106-127`（refresh）、`:79-98`（commits）**无请求世代守卫** → 刷新中点「切换」，迟到的 GET 覆盖 POST 的新列表 → 界面显示错误的「当前」分支；`resetCommits()`（`:62-64`）被在途响应打穿（违反需求 C-AC3.2）。
2. **`busy` 与 `loading` 未合并闸**（`:109/135/152/170`）→ 刷新与写操作可并发（需求 B-AC6.2 只要求禁写操作）。
3. **错误态无重试入口**：加载错误块（`:214`）与操作错误面板（`:240-245`）都无「重试」按钮；401 → `http.ts:88-99` 退化为「请求失败(401): 未知错误」，无「重新登录/检查令牌」指引。
4. **分支名无行内校验**：前端只判非空 → 非法名必须先发请求才被后端 400 拒；输入框无 `maxlength`、无 `aria-invalid`。
5. **禁用原因文案不随 busy 类型变化**；其它行按钮在别的操作进行中被**无声禁用**（`:236/280/285`）。
6. **错误体无 `code`、文案不带分支名** → 前端只能靠文案匹配（与 S8 的后端契约同源）。

**修法**：① 每个请求带自增序号/世代号，响应回来先比对再落地；② `busy`/`loading` 合成一个总闸，写操作与刷新互斥；③ 错误块加「重试」按钮，401 给专门文案与「检查令牌」指引；④ 把后端 12 条校验规则镜像到前端（可从前端常量导出并由后端单测对齐，或做共享契约）；⑤ 禁用原因随 busy 类型变化。

**落点**：`Plugins/Sems/web/src/workbench/views/GitBranchesView.vue`、`web/src/http.ts`、`web/src/gitApi.ts`。

**验收**：拦截 GET 延迟 500ms，点「刷新」→ 立刻点「切换」→ 断言当前徽标与目标分支一致；非法分支名**不发请求**即给行内提示。

---

## S8 · 后端健壮性（异常 / 取消 / 语义 / 上限 / N+1）· P1

| 子项 | 事实 | 修法 | 落点 |
|---|---|---|---|
| 异常逃逸 | `Execute`（`GitBranchService.cs:432`）**只捕获 `Win32Exception`**（`:451`）→ 其余异常逃出服务层；宿主无全局异常中间件 → 生产 **500 空响应体**，前端拿不到 `{success:false,message}` | 补 `catch(Exception)` → 转 `SemsResult.Fail` + 保留中文原因 | `GitBranchService.cs:432-470` |
| 无取消 | `Execute` 无 `CancellationToken`，超时只靠 `Kill(entireProcessTree:true)`（`:463`） | 接入取消令牌，超时与取消分别给不同文案 | 同上 |
| 分支名语义过宽 | 12 条规则（`:46-79`）只管字面不管指向：`HEAD` / `origin/main` / 与文件同名（如 `README.md`）全通过 → `git switch` 后**游离头**，界面仍按「本地分支」呈现 | 切换/创建前校验目标属于 `refs/heads/*` 既有本地分支，剔除 `HEAD` 与远端跟踪名 | `GitBranchNames` |
| `skip` 无上限 | `:341` 只 `Math.Max(skip,0)`（`take` 有上限 200，`:333/:340`）→ `--skip=999999` 遍历整段历史 | `skip` 设上限并给中文提示 | 同上 |
| N+1 | `:374`/`:387` 都走 `_projects.GetProjects()` → `ProjectService.cs:165-174` = `registry.GetAll()` 全表 + 每项目一次 `GetCommands(id)`；每次请求重做一遍 | 按 id 直取项目；或 `GetProjects()` 单次批量补齐 Commands | `GitBranchService.cs` + `ProjectService.cs` |
| 写操作无留痕 | `Plugins/Sems/Services` 下 `XTrace` **零命中** → 「谁在何时删了哪个分支」不可追溯 | 建/切/删写审计日志（操作人、项目、分支名、结果、耗时） | `GitBranchService.cs` |

**验收**：① 构造一个非 `Win32Exception` 异常 → 接口返回 200 + `success=false` + 中文原因（不是 500 空体）；② `skip` 超限 → 返回明确提示而非长阻塞；③ 压 100 个项目 → 单次请求的 SQL 次数不随项目数线性增长；④ 写操作后能在日志里查到审计行。

---

## S9 · MCP 侧默认无鉴权 + 默认放行 → 任意命令执行 · P1（存量升级）

**已核实链路**：
- `Plugins/McpCenter/Services/McpGatewayConfig.cs:20` `DefaultToken = ""`、`:42` `Token { get; set; } = DefaultToken` → **默认空令牌**；
- `Plugins/McpCenter/Services/McpGatewayServer.cs:215-224` `IsAuthorized`：**令牌为空直接 `return true`**（放行）；
- `ForgeSelf.Api/Services/PermissionProfileService.cs:81-83`：无匹配规则 → `PermissionEffect.Allow`（默认放行）；
- `Plugins/Sems/Services/RunnerService.cs:244-246`：Windows 分支 `new ProcessStartInfo("cmd.exe", "/c " + script)` → **字符串拼接交给 cmd 解释**；
- 工具链：`sems_add_command`（任意 `script`）→ `sems_run_command` → 任意命令执行。

**边界（如实）**：网关默认监听 `127.0.0.1`（`McpGatewayConfig.cs:18`）→ **本机任何进程/本机用户可达即得命令执行权**；监听地址一旦改成 `0.0.0.0` 即升级为局域网可达。

**修法（建议按「最小闭环」拆两步）**：
1. **止血**：网关默认**必须**有令牌（无令牌则拒绝启动，或至少拒绝 `/mcp` 请求）；`IsAuthorized` 空令牌不再默认放行；
2. **权限**：`PermissionProfileService` 无匹配规则时改为**默认拒绝/需审批**（注意这是宿主级策略变更，影响面大，需评估既有 agent 流程）；
3. **执行面**：`RunnerService` 的 `cmd.exe /c` 字符串拼接改为 `ArgumentList` 逐参数传参，或对白名单命令做校验；
4. 插件侧：`sems_add_command` 增加脚本白名单/长度/字符集校验。

**落点**：`Plugins/McpCenter/Services/McpGatewayConfig.cs`、`McpGatewayServer.cs`、`ForgeSelf.Api/Services/PermissionProfileService.cs`、`Plugins/Sems/Services/RunnerService.cs`、`Plugins/Sems/ToolExtensions.cs:300-314`。

**验收**：无令牌访问 `/mcp` → 401/403（不是 200）；`sems_add_command` 带 `; whoami` 之类命令 → 被拒或不可执行。

**红线**：改宿主默认鉴权策略会波及其他插件与 agent 流程 → **先出方案再改**，别单方面收紧。

---

## S10 · stderr 回显脱敏（凭据外泄）· P1

**事实**：`Plugins/Sems/Services/GitRemoteService.cs:65` 兜底 `$"git {operation}执行失败：{oneLine}"`，分类表只覆盖 8 组关键词（`:31-64`）。远端 URL 内嵌 token（`https://user:token@host/x.git`）时，git 的 `fatal: unable to access '...'` **不在表内** → 含凭据的整行 URL 进响应体与浏览器 DevTools。同型问题在 `GitBranchService` 也有（stderr 原样回显带本机绝对路径）。

**修法**：
- 兜底分支只回 `git {op} 退出码 {exit}` + **经脱敏的首行**（`://[^/@\s]+@` → `://***@`；本机绝对路径 → `<项目根>`）；
- 分类表补 `unable to access` / `could not read from remote repository` → 「网络不可达」类（不携带原文）；
- 前端展示层再兜一层：只显示后端给的**分类文案**，不显示原始 stderr（现在前端直接展示 `message`）。

**落点**：`GitRemoteService.cs:31-65`、`GitBranchService.cs` 错误分类处、`Plugins/Sems/web/src/gitApi.ts` 错误展示。

**验收**：构造远端 URL 含 `user:token@`，触发失败 → 响应体与界面均**不含** token 字符串。

---

## S11 · 测试覆盖缺口 · P1

| 缺口 | 事实 | 修法 | 落点 |
|---|---|---|---|
| 新三端点零 HTTP 层测试 | `ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs:372,407` 只有分支端点矩阵；`git/fetch`/`git/push`/`git/pull` 无路由前缀/状态码/封套断言（前端 `gitApi.ts:172-182` 完全依赖该形状） | 照抄既有范式补三端点矩阵（200+data / 200+success=false / 404 / 409） | `SemsControllerTests.cs` |
| 折叠徽标零前端测试 | `ef6e0207` 只改了 `gitApi.ts(+4)` 与 `ProjectGitView.vue(+22)`，徽标渲染/toggle 拦截/is-folded 样式无守卫 | 补渲染用例 | `Plugins/Sems/web/src/**/*.test.ts` |
| `pushBranchMessage` 零测试 | `confirmOps.ts:89-99` 无用例；天然落点 `confirmOps.spec.ts` 会被宿主 vitest `exclude` 静默跳过 | 用例放**新建** `confirmOps.test.ts`（勿再放 `.spec.ts`） | 同上 |
| 门禁缺口（宿主级） | `ForgeSelf.Web/vitest.config.ts:31-41` `exclude:['**/*.spec.ts']` 优先于 include → Sems 仍有 **9 个 spec 文件 ≈67 例**永不执行 | `include` 收 `**/*.{test,spec}.ts`、`exclude` 收窄为 `**/*.ct.spec.ts`，并加守卫（Plugins 下出现未收录的 `*.spec.ts` 即红） | `ForgeSelf.Web/vitest.config.ts` + 新守卫脚本 |
| 序列化回归没锁住根因 | `GitStatusParserTests.cs:357-369` 只测折叠后结果，没有构造「未折叠深树断言抛错」的反模式用例 → 回退修复后仍绿 | 补一条反模式回归用例 | `Plugins/Sems.Tests/` |

**验收**：`pnpm -C Plugins/Sems/web test` 从 3 文件 42 例 → 覆盖全部 Sems 前端用例；`dotnet test` 在 CI 上全绿（宿主级新增守卫脚本纳入 `scripts/ci/run-gates.ps1`）。

**红线**：改 `vitest.config.ts` 的 include/exclude 会改变**全仓**用例集合 → 改完必须重跑全量并对基线（`scripts/test-baseline.txt`）。

---

## S12 · 文档回填 + 折叠根因归因修正 · P2

**事实**：
- `Plugins/Sems/docs/ui-design-brief.md` 只有一条通用 WCAG 条款（`:41`），**未**覆盖 Git 分支界面的五态与亮暗实测数值；`04-git-branches-requirements.md` / `05-git-remote-requirements.md` grep「对比度\|视觉\|暗色\|WCAG\|色差」= **0 命中** → 色差与明暗态**从未进入验收定义**（这是两份 pilot「全部 Verified」在定义上就不覆盖色差的根因）。
- 折叠切片根因归因（**2026-12-13 实测补正：数字对、归因错**）：原记「代码与 pilot 称 STJ 默认 MaxDepth=32，与 MS 文档（默认生效 64）冲突，必有一错」。实测裁定 —— 生效上限确为 **32**，但来源是 **ASP.NET Core MVC 的 `MvcJsonOptions.JsonSerializerOptions.MaxDepth` 默认值**（STJ 库侧 MaxDepth 默认 0 → 生效 64；宿主 `AppBuilder.cs` 的 `AddJsonOptions` 只改 Encoder 未改 MaxDepth → 插件控制器经宿主 MVC 管道出参 → 13 层树成功、**14 层树抛错**，与线上「≥14 段击穿」精确吻合）。原「实为 64」对宿主实际出参路径**不成立**。pilot 自引的异常文案 `The maximum configured depth of 32 was exceeded` 属 ≤.NET 6 时代措辞，非本运行时逐字文案（该运行时本机无，未复测）——**数字对、文案非实测**。

**修法**：
- `ui-design-brief.md` 补 Git 分支界面章节：五态（loading/loadError/unavailable/empty/detached/opError/commits-loading/error/empty/end）、亮/暗两态**实测数值**、token 用法约定；
- 两份需求文档补「视觉与明暗态」条款（可测化：写死「亮/暗两态实测对比度 ≥4.5 并进 05-evidence」这类判据）；
- 折叠根因以**实测**确认 writer 实际深度计数与生效上限（把真实异常文案与事件日志原文贴进 05-evidence），据此同时修正代码注释与 pilot 文档。

**落点**：`Plugins/Sems/docs/ui-design-brief.md`、`04-git-branches-requirements.md`、`05-git-remote-requirements.md`、`Plugins/Sems/Services/GitStatusService.cs:147`、对应 pilot 05-evidence。

**验收**：需求文档 grep「对比度\|暗色」> 0 命中且含可测阈值；`ui-design-brief.md` 有实测数值表。

---

## S13 · 前端布局与可访问性 · P2

| 项 | 事实 | 落点 |
|---|---|---|
| 长作者名静默裁切 | `.br-commit__author` 无 `max-width`/省略/`title`，父级 `.br-list{overflow:hidden}` | `GitBranchesView.vue:303` |
| 绝对日期撑宽 | `.br-commit__time` 无 `max-width`，>30 天时切「2026年12月2日」宽度跳涨挤掉 subject | `GitBranchesView.vue:394` |
| 非主题字号 | `12.5px` 非主题字号；提交面板 12/12.5/13px 混用；整个组件无 `line-height` | `GitBranchesView.vue:386,395` |
| 胶囊徽标 | `border-radius:999px` 违反 DESIGN.md「禁胶囊」，design-compliance 规则 B 因「行内无 btn 字样」漏放 | `GitBranchesView.vue:352` |
| 页签可访问性 | 缺 `aria-controls` / roving `tabindex`（实测两个页签都在 Tab 序） | `ProjectGitView.vue` 页签段 |
| `.git-tabs` 布局 | 缺 `flex:none`（PC-019 家族） | `ProjectGitView.vue` |
| 新切片反馈范式 | 远端结果用页内 `opNote`，同页分支管理用 `showToast` → 同一页两套反馈 | `ProjectGitView.vue:129,239-242` |

**验收**：`pnpm -C ForgeSelf.Web design:check` 绿；Tab 键遍历页签时行为符合 ARIA 规范；窄屏下长作者名/长日期不破版。

---

## S14 · 仓库级零散 · P2

| # | 事实 | 落点 | 修法 |
|---|---|---|---|
| a | `node scripts/check-agent-trust.cjs` → **FAIL 5**：3× feature-map 选择器失配（`docs/feature-map/clock-badge.md` ×2、`memory-system.md` ×1）+ single-writer 41→42 + AGENTS.md 未登记信任闭环 | `scripts/check-agent-trust.cjs`、`docs/feature-map/*` | 前 3 项是**上游漂移**（选择器与实现对不上）→ 对齐实现或更新 selector-sources；后 2 项是存量 → 登记信任闭环 / 更新 `persistence-writers.json` 后再更新基线 |
| b | `scripts/classify-risk.ps1 -Format json` 崩溃（Hashtable 键非字符串 → `ConvertTo-Json` 不支持）；CI 用 text 模式故未暴露 | `scripts/classify-risk.ps1:196` | 键转字符串或用 `[ordered]`；补一条 json 模式冒烟 |
| c | `scripts/style-token-baseline.json` 里 Sems 基线 **178** 而实测 **12** → 166 个空槽，裸色值棘轮对 Sems 几乎无约束力 | `scripts/style-token-baseline.json` | 跑一次 `--update` 收紧；口径从目录计数改到**文件级增量**（现口径「别处减少可抵消此处新增」） |
| d | `scripts/dev-stack.ps1 -DataRoot` 传**相对路径**时被解析到宿主 bin 目录下（`.temp/...` 落进 `ForgeSelf.Api/bin/Debug/net10.0/`） | `scripts/dev-stack.ps1:35,60` | 内部统一 `Resolve-Path` 成绝对路径；并在输出里打印实际生效的数据根 |
| e | 插件前端构建通道：`pnpm -C Plugins/Sems/web build` 已被上游删除，现走 `pwsh scripts/build-plugin-web.ps1 -Plugin Sems`（出树构建，产物 `index.js` + `style.css`） | `scripts/build-plugin-web.ps1` | 文档与技能（`e2e-testing`）前置检查单要同步更新（TODO 里已有该条） |

---

## S15 · 宿主 token 守卫盲区 · P2（建议并入 S3）

**事实**：`ForgeSelf.Web/src/styles/themes/workshop-forge.contrast.test.ts:176-199` 的「表面 token 接管守卫」断言 `--el-bg-color-page` 等 6 个 surface token 在**主题文件里** ≠ EP 默认 → 它**通过**，但运行时该 token 恰被插件 `:root` 覆盖回 `#f2f3f5` → **保证已被架空**。

**修法**：守卫补运行时级联校验：① 产物层扫描（见 S3-C）；② 或加一条「页面级」用例：注入插件 CSS 后回读 `getComputedStyle(document.documentElement)` 的 token 值，断言等于主题值。

**落点**：`ForgeSelf.Web/src/styles/themes/workshop-forge.contrast.test.ts`（或新守卫文件）。

---

## 给新会话的通用开场白（可直接复制）

```
在本仓库（OpenForgeSelf/铸己匣，仓库根目录）处理交接清单
Plugins/Sems/docs/review-2026-12-05-handoff.md 里的卡片 S<N>。
先读该卡 + 报告 Plugins/Sems/docs/review-2026-12-05.md 对应条目，
基线 github/main = 9e2a369b（已对齐，勿回退工作区本地改动：
审查报告 / Plugins/Sems/TODO.md / .agents/skills/plugin-feature-review/）。
遵守 AGENTS.md 五段契约与分层 DAG；命令取读数看日志正文不看 exit code；
PowerShell 一律 pwsh；不碰用户 :51888 实例；不删库删目录；密钥不入库。
按卡片「验收」逐条自证，最后把结果写回 Plugins/Sems/TODO.md（完成即移除条目，不留 ✅ 堆积）。
```
