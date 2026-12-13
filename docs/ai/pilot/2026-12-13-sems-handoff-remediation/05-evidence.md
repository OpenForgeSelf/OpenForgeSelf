# Evidence

> 阶段：Stage 5｜证据。Task ID：2026-12-13-sems-handoff-remediation
> 判据一律看**日志正文读数**（重定向后读），不拿 exit code 当证据。

## 来源等级

- **Verified**：本批亲手跑过、读数为日志正文（下列各 AC 的表格与命令读数均属此类）。
- **Verified（沿用前序，已标注基线）**：对比度原始基线（`8a75a011`）、运行时 401/400/404/409/200 语义（`8a75a011` 复跑）。
- **Unknown**：`dotnet test` 的后端用例执行（沙箱阻断 testhost `OpenProcess` → `Win32Exception(5)`）、`9e2a369b` 的 e2e 结果（在 S1 修复前受阻）、AgentHub 挂起的内部死锁点（本批已定位到「非死锁而是同步 IO 风暴」，精确耗时拆分仍为推断）、jsdom 无法证实的「暗色 `html.dark` 免疫」结论。

## AC1 · S1 宿主启动挂起（根因 + 修复）

**根因（已钉死，非死锁）**：dev-only shadow-copy 装载在**插件加载期**对整棵产物树做「全量枚举 + 逐文件 SHA256 + 全量复制」。AgentHub 的 `bin/Debug/net10.0` = **95,539 文件 / 541 MB**（其余插件 7–128）。哈希 ≈70 s + 复制 ≈178 文件/s → **≈10.5 分钟/次启动**，宿主永远走不到 `app.Run()`。CPU ≈60% 单核是**忙等式同步 IO**（死锁会 0% CPU）。失败日志最后一行 = 「插件扫描完成，共发现 N 个插件」。

**修复**（`ForgeSelf.Api/Plugins/Dev/PluginShadowCopy.cs`，+136/−19）：哈希与复制**共用同一份枚举结果**（修前是两次独立枚举，集合可能漂移）；排除项**只按目录名** `node_modules` 命中即整棵子树不进入。`.deps.json` 与全部 NuGet 私有依赖仍整目录复制；宿主共享程序集排除逻辑原样保留。

| 验收项 | 修前 | 修后 |
|---|---|---|
| 宿主绑定 7301（全量 23 插件） | **永远起不来** | **27.2 s**（首跑冷启动 47.3 s） |
| shadow 副本文件数 | 95,539 | **35**（39 减 4 个宿主共享程序集，与理论值精确吻合） |
| shadow 拷贝耗时 | ≈630 s | **1.1 s** |
| 三档 A/B | 空 UP / AIAgent UP / AgentHub HANG | 空 **11.5 s** / AIAgent **16.3 s** / AgentHub **14.6 s**，全 UP |
| OAR Worker | 起不来 | **启动成功**（node 22.15.0 / oar 0.109.0），`/api/agent-hub/runtimes` 返回 claude/codex/codebuddy `available:true` |

Worker 不受影响的**三重佐证**：入口解析到**源码树** `Plugins/AgentHub/RuntimeWorker/dist/index.js`（非 shadow 副本）；Worker 进程的 node_modules 也从源码树解析；shadow 副本里 `RuntimeWorker/index.js` 仍在（只排 node_modules）。

**AC1.5 生产路径零影响**：`FORGESELF_DEV_SHADOWCOPY=0` 时日志**无任何 shadow 装载行**、shadow 根目录数 0→0；`grep 'PluginShadowCopy|forge-dev-shadow' scripts/` 无匹配。

> 子代理**主动作废**了一个自己的读数：第一次跑 `{AgentHub}` 得 2.7 s **无效** —— teardown 早于 dev-stack 写状态文件，探活打到了上一档仍在跑的实例；加固后重跑得 14.6 s。

## AC2 · S2 AgentHub.csproj MSBuild 条件缺陷

**改前复现**：`AgentHub.csproj(111,5): error : RuntimeWorker 依赖安装失败（pnpm install exit=）。` → 1 错误。
**改法**：`<Error Condition="'$(RuntimeWorkerInstallExit)' != '' AND '$(RuntimeWorkerInstallExit)' != '0'">`，并把「未执行」与「执行失败」拆成两条文案。

| 验收项 | 读数 |
|---|---|
| 单工程 build（强制 target 真跑） | **0 错误** / 161 警告 / 1m37s |
| **全仓 `dotnet build ForgeSelf.slnx`** | **0 错误** / 1755 警告 / **4m39s**（日志内含「RuntimeWorker TS 源码有变更…执行 pnpm run build」⇒ 跳过分支被真实走到） |
| 隔离探针 4 场景 | A1 老条件+跳过→复现报错；A2 新条件+跳过→无错；A3 新条件+exit=3→仍拦得住；A4 对照→报错 |
| 同族扫描 | 全仓 `<Error Condition=` 仅 2 处，第二处（Exec 无 Condition）**无缺陷**；`'$(…)' != '0'` 形式在所有 `.csproj` 已无残留 |

**未实测项（如实）**：CI 路径（node_modules 缺失 → 安装 Exec 真跑）未实测 —— 验证它必须删/移 `node_modules`（红线禁止）。

## AC3 · S3-A 加载层 token 污染治标

**实现选择（有据）**：实测已构建的 `ForgeSelf.Api/wwwroot/index.html` 只有**一个** `<link rel="stylesheet">`（主题 / EP base / Tailwind 全打包其中）⇒ 运行期不存在独立的「主题节点」可锚，**A2（锚主题节点）只在 dev 成立**；dev 锚主题 / prod 锚 bundle 会造成两套顺序语义不一致 ⇒ 取「一律排在宿主样式之前」这条两种形态语义相同的规则，用 `insertBefore`（非裸 `head.prepend`，保留 `<meta>` / importmap / favicon 原位），并加「同键节点重定位」覆盖「助手 loader 先插」这条同族入口。

**实测（真实 Chromium + Playwright，`getComputedStyle(document.documentElement)`）**，Sems `/sems` 浅色：

| token | 修前 | 修后 | 宿主主题值 |
|---|---|---|---|
| `--el-color-primary` | `#409eff` | **`#B45309`** | ✅ |
| `--el-bg-color-page` | `#f2f3f5` | **`#F4EEDF`** | ✅ |
| `--el-color-error` | `#f56c6c` | **`#C0392B`** | ✅ |
| `--el-text-color-primary` | `#303133` | `#14110F` | ✅ |
| `--el-fill-color-lighter` | `#fafafa` | `#FFFDF7` | ✅ |
| `--el-border-color-lighter` | `#ebeef5` | `#EFE8D8` | ✅ |

**暗色前后完全一致**（`html.dark` 0,1,1 免疫）；**AIAgent 上同样是宿主值** ⇒ 类级修复。

**AC3.4 无回归**：同页把真实 EP `base.css` 完整 `:root` 块（4867 字符）追加到 head 末尾模拟旧位置 → 复现缺陷（`#409eff`），而**几何/结构属性逐项相同**（height/width/padding/border-radius/font-size/display/gap/margin）；截图对照布局完好。去重/卸载/`?v=` 三语义保持：重复注入 3 次仍**同一节点实例**、`clearPluginViewCache()` 不误伤宿主样式、`href` 的 `?v=` 未变；位置 headIndex 124 → **6**。

## AC4 · S3-C 产物层守卫 + S15 宿主 token 守卫盲区

**产物层守卫**（新 `scripts/check-plugin-style-tokens.mjs`，15,018 B）：自写**深度感知扫描器**取**完整** `:root{}` 块（零截断）；判据 = 块内是否有 `--el-*` **声明**（正则锚定 `(?:^|[;{])\s*(--el-[a-zA-Z0-9-]+)\s*:`，`var(--el-x)` 引用不算）；不按块长判定。

```
扫描 12 个插件产物 CSS，命中 10 处「:root 上定义 --el-*」
  RED  AIAgent      126367 B   Plugins/AIAgent/web/dist/style.css
  RED  AgentHub      54892 B   Plugins/AgentHub/web/dist/style.css
  RED  Home         107268 B   Plugins/Home/web/dist/style.css
  RED  McpCenter    117893 B   Plugins/McpCenter/web/dist/style.css
  RED  Sems         145944 B   Plugins/Sems/web/dist/style.css
  ok   CostScope / DesignSystem / FileTools / ImGateway / QuickLinks / TodoTracker / ToolBridge
每处：:root(0,1,0) 块长 4816 字符 / --el-* 定义 118 个 / 顶回宿主 token 68 个
```

**不误伤**：仓内真实反例 `DesignSystem` 的 3194 字符 `:root`（106 个 `--ds-*`、**0 个 `--el-*`**）判 ok；另构造 7 个样例正反各验（含 1757 字符长块 → RED，证伪截断匹配）。子代理**自抓一个真 bug**：文件首行注释会被切进选择器 prelude 导致漏判 → 用等长注释掩码修掉。

**AC4.2 宿主守卫盲区补强**：原守卫只静态解析主题文件 → 被架空的保证。改为**运行时级联校验**（jsdom 环境，`vitest.config.ts:24`）→ **带电证明**：`it.fails` 临时改回 `it` 立刻红 `expected '#ffffff' to be '#fbf7ee'`，改回即绿。收口时进一步把 `it.fails` 拆成**两条硬断言**（新契约 + 旧顺序机制对照），并新增 `normalizeStyleSheetOrder()` —— **jsdom 的 `document.styleSheets` 按样式节点「挂载顺序」排列，真实浏览器按「DOM 位置」决定层叠**，不归一化则守卫量到的是 append 顺序而非 DOM 位置、**名不副实**；另加 `normalizeColor()`（EP 默认 3 位 `#fff` vs 主题 6 位）。

**AC4.3 jsdom 边界**写入文件头注释：不实现特异性；暗色 `html.dark` 免疫这条结论**不能**用本 harness 断言，需真实浏览器/e2e。

## AC5 · S4 + S8 后端语义与健壮性

**AC5.1 写与读解耦**：写命令退出码决定成败；写已落地后回读失败**不再**改判失败 → SemsResult.OkWithRefreshFailure(data, hint)，success 仍 = 	rue，另带 
efreshFailed:true + 
efreshMessage。两处实例都改了（GitBranchService 建分支、GitRemoteService fetch/push/pull）。契约**向后兼容**：http.ts 仍按 'data' in o && 'success' in o 解封，现有解析不崩；失败体 {success:false,message} **不变**。

**AC5.2 重试不再拿 409 的歧义文案**：实测 HTTP 409 {"success":false,"message":"分支已存在：目标分支名已被占用，本次创建分支未执行。"}。

**AC5.3 非 Win32Exception 异常**：新增可注入执行器 IGitCommandRunner + GitExecStatus（Completed / GitMissing / TimedOut / Cancelled / Faulted），**catch(Exception) 全兜底** + 服务层 Guard<T>() 再兜一层 → 一律 **200 + success=false + 中文原因**。探针实测：HTTP=200 Success=False Error=git 创建分支 执行异常：git 子进程启动失败（InvalidOperationException）：模拟故障；执行器直接抛异常 → HTTP=200 Error=服务内部异常（InvalidOperationException）：…。

**AC5.4 skip 上限**：MaxCommitSkip = 1000，实测 HTTP=400 Error=翻页过深：skip 上限 1000 条（约 20 页），请回到前 1000 条以内翻页，或在终端用 git log 查看更早历史。 分支名语义：拒 HEAD；新增 LocalBranchGuard（须为 
efs/heads/<name> 既有分支 → 拒 origin/main / 同名文件 / 游离头）+ CreateNameGuard（拒远端跟踪名、拒与工作区文件同名）。另实测修正：git switch refs/heads/dev 被 git 拒（ branch is expected）→ 改用短分支名（存在性守卫已排除歧义与游离两种情形）。

**AC5.5 N+1**：100 个项目下单次请求 GetAll=0 GetCommands=0 Get=1（旧实现 = 1 + 100 次）→ ResolveProject 改走 _projects.GetProject(id) 单条查询（ProjectService 增 IProjectService.GetProject(int id) → 
egistry.Get(id)）。

**AC5.5 审计留痕**（宿主日志正文）：
`
[plugin:sems] Sems Git 分支写操作审计 | 操作人=主密钥 | 操作=创建分支 | 项目=1:s4s8-fixture | 分支=s4s8-113225 | 结果=成功 | 耗时=2154ms | 备注=回读失败（写已落地）：…
`
双出口：有 ILogger 用它，否则回退 NewLife XTrace —— 实测**插件跑在宿主子 DI 容器里，容器内无日志服务**（ILogger 恒为 null），故必须有回退。

**AC5.1 运行时实证**（隔离宿主 PID 28864 / 端口 7311 / 数据根 .temp/s4s8-runtime/data，故障注入 = 自建 git.exe 桩让 or-each-ref 失败）：
`
HTTP 200
{"success":true,"data":{"branches":[],"detached":false,"refreshFailed":true,
 "refreshMessage":"已创建分支，但状态刷新失败：git 列出分支 执行失败（退出码 1）：fatal: simulated for-each-ref failure…"},
 "refreshFailed":true,"refreshMessage":"…"}
真 git 复核（git -C .temp/s4s8-gitfixture branch --list）：* main / s4s8-113225 / …
断言：success=True  refreshFailed=True  分支真实存在=True
`

**构建**：dotnet build Plugins/Sems/Sems.csproj → **0 错误 0 警告**；Plugins/Sems.Tests → **0 错误 0 警告**；ForgeSelf.Api.Tests → **0 错误**（需 --artifacts-path .temp/s4s8-artifacts：默认路径的 ForgeSelf.dll 被**别的会话**运行中的宿主锁住，按铁律绕，未杀他人进程）。

**测试执行（探针反射直跑同一 [Fact] 方法体）**：**98 条用例，1 条失败** —— 该条为 Create_ThenSwitch_ThenDelete_FullLoop 撞 15 秒 git 超时（并发构建把机器压满所致，同一用例在前几轮探针均 PASS），非本卡缺陷。**dotnet test 本机被沙箱阻断 → 未执行**；CI 命令：dotnet test Plugins/Sems.Tests/Sems.Tests.csproj --nologo。

**前端未动**：pnpm -C ForgeSelf.Web lint → 0 errors；pnpm -C Plugins/Sems/web test → 8 文件 / 67 例全绿。

⚠️ **一次越界（已复核并接受）**：子代理改动了 Plugins/Sems/Controllers/ProjectsController.cs（不在其清单内）—— 理由是 
efreshFailed 必须落在**响应封套**上；改动仅 2 处 additive（BranchResult / GitOpResult 各加两字段）+ 6 处传 Actor()，不动既有逻辑。若只放进 data，前端消费方式会变（前端当前按顶层封套读），故接受。

**遗留（已登记 Plugins/Sems/TODO.md）**：① **前端成功后刷新逻辑**（最要紧）：
efreshFailed===true 时 data.branches 是**空列表**，前端不识别就会显示「0 个分支」，用户以为没建上 → 须 toast「已提交，但状态刷新失败：…」并**单独再触发一次** GET 列表/状态（归 S6/S7 批）。② GitStatusService 与 GetProjects() 的 N+1 残留（彻底解需给注册表加批量命令查询 → 公共契约变更，须 ADR）。③ HttpContext.RequestAborted 未接进服务层（接上需改控制器 8 处）。④ 审计「操作人」目前只是 API 密钥名（宿主无用户身份体系），MCP 路径未传 actor → 记「未提供调用方身份」。⑤ 插件子容器无 ILogger → 审计靠 XTrace 回退（宿主级修法：把日志服务 seed 进插件子容器）。

## AC6 · S5 插件 e2e 修复与真跑

**三个断点的修法**：① 选择器 `.sems` → `.sems-root`，全部后续断言重写到工作台结构；② 去掉**文件级** `mode:'serial'`（它把「顺序」与「一条红即跳过整文件」绑死 = 病根），改**用例级独立**（每条自建项目目录 + git 仓库）+ **写操作跨进程串行**（`open(…,'wx')` 原子抢锁，陈旧锁自动接管；锁粒度跨 worker/跨文件）；③ MCP 按 `content-type` 分支解析 SSE。

**AC6.2 Git 主链路证据**（日志正文）：分支序列 `main → feature/e2e-… → main → 删除`；请求序列 `GET …/git/branches | POST …/git/branches | POST …/git/branches/switch | POST …/git/branches/switch | DELETE …/git/branches?name=…` —— **取消那次零写请求**。

**AC6.4 分类**：既有 5 条中 4 条全绿；第 1 条由「断言 `.sems`」改工作台结构后从 0 通过变通过 → **陈旧断言**（用例停在 2026-10-30，工作台 2026-11-19 重构），非产品缺陷。另有一处陈旧断言：MCP 工具数 13 → 后端实际注册 **24** → 改成「枚举到的 `sems_*` 集合**完全等于**注册清单」的强断言。**剩余 1 条红 = 真缺陷**（`SpecPanel.vue:91` 反查按钮无 `@click` + `el-button` 默认 `type=button` → 点击不触发 form submit → 点了没反应）—— **主代理已修**（加 `native-type="submit"`），复跑结果见下方补录。

**AC6.3 复跑全绿**（2026-12-13 12:13 · 隔离实例 · 日志正文）：

```
ok 1 [chromium] › e2e\plugins\sems\git-branches.spec.ts:57:3 › 统一 e2e（插件层）：sems Git 分支管理主链路 › 列分支 → 建分支 → 切分支 → 删分支（取消零请求 / 确认生效） (1.2m)
ok 2 [chromium] › e2e\plugins\sems\sems.spec.ts:197:3 › 统一 e2e（插件层）：sems 项目全生命周期… › 界面不依赖其他插件即可完成项目生命周期 (34.5s)
ok 3 [chromium] › e2e\plugins\sems\sems.spec.ts:84:3 › 统一 e2e（插件层）：sems 界面远程加载… › 远程插件界面渲染 + 入口 JS 200 + 工作台标题 + 版本徽标 + 自洽入口 + 无致命报错 (14.3s)
ok 4 [chromium] › e2e\plugins\sems\sems.spec.ts:394:3 › 统一 e2e（插件层）：sems 工具经 McpCenter 对外可达… › list_tools 能枚举全部 24 个 sems 工具，且真调结果与界面同一份数据 (14.1s)
ok 5 [chromium] › e2e\plugins\sems\sems.spec.ts:504:3 › 统一 e2e（插件层）：sems 工具经 McpCenter 对外可达… › 管理面鉴权：无令牌访问 sems 端点必须 401（含新增三端点） (312ms)
ok 6 [chromium] › e2e\plugins\sems\sems.spec.ts:532:3 › 统一 e2e（插件层）：sems 规格主链路 › 项目规格页里创建规格、关联变更、登记用例并反查 (26.1s)

6 passed (23.6m)
```

**6 passed / 0 failed**，零红。三点证据（非「没报错」）：

1. **断言性质**：第 6 条以 DOM 可见性断言收尾 —— `expect(page.locator('.specs__hit', { hasText: created!.specId })).toBeVisible({ timeout: 15000 })`。`.specs__hit` 只在 by-ref 响应回来并被渲染后才存在；修复前（按钮点了没反应）它永远渲染不出来 → 必然超时变红。**这次通过 = 请求真发出、结果真渲染**。
2. **服务端数据源已落库**（隔离数据根内）：`…/publish/Data/plugins/sems/specs/3/ed78f9ac2e51/links.jsonl` → `{"SpecId":"ed78f9ac2e51","Version":1,"Kind":"commit","Ref":"e2e-ref-1","At":"2026-12-13T04:13:45.44Z"}`；同目录 `v1.json`（Title=`e2e 规格`、Criteria=`AC1`）、`cases.jsonl`；另断言 `coverage.items.find(i=>i.id==='AC1').linked === true` 通过 → 前后端同一份真相。
3. **截图** `ForgeSelf.Web/screenshots/e2e/sems/sems-specs.png`（12:13:46 本轮）显示三个成功 toast + 反查表单已填 `e2e-ref-1`；入口 JS 请求 `GET /plugins/sems/web/dist/index.js?import&v=f2b88851471d573cb051b062`，与现 `dist/index.js` 的 sha256 前缀 `f2b88851471da…` 前 13 位 hex 一致 → 跑的就是重建后的产物（**重建前 dist mtime 11:37 早于 SpecPanel.vue 修复的 11:46，必须重建**）。

**产物重建读数**：`index.js` 231292 → **231327** 字节（+35 字节 = 新增 `native-type="submit"`）、`style.css` 147366 字节未变；产物内已核到 `"native-type": "submit"` 落在反查按钮上、位于 `onSubmit` 表单内。

**MCP 工具数断言**：强集合相等（`expect(names.filter(n => n.startsWith('sems_'))).toEqual([...SEMS_TOOLS].sort())`），用例 24 条 vs 后端注册真源（`ToolExtensions.cs` 15 + `SpecTools.cs` 9）24 条，**双向差集为空**。

**残留与隔离**：e2e 用 7002（前端 dev）/7102（宿主）/19483（MCP 网关），数据根 `.temp/e2e/wt-b26d4625/publish/Data`（独立 InstanceId `e2e-wt-b26d4625`）；`ForgeSelf.exe` 残留 0、端口 7102/7002/19483 全部释放、`:51888` **全程无监听**。

**过程留痕**：12:02 曾把自家 publish（PID 91892，PPID = 本轮 playwright 30372）误判为外来并发冲突，经 PPID 核对已纠正 —— 前面 10 分钟耗在 globalSetup 的 `rmDirOS` 清上轮 publish 目录（9 万余文件）。另修正 `sems.spec.ts` 头注释残留「13 个」→24（唯一改动，CRLF 598 行、无 BOM）。

## AC7 · S6 对比度 + spinner + 动效降级

**AC7.1** 真实宿主 + 真 git 夹具（2 分支 / 超长作者名 / 41 天前旧提交 / M·A·D·R·?? 五种改动状态）+ 真实 chromium，`getComputedStyle` 实算 WCAG：

| 表面 | 亮改前 | 亮改后 | 暗改前 | 暗改后 |
|---|---|---|---|---|
| `.br-hint` | 3.99 ❌ | **5.28 ✅** | 5.63 | 5.43 |
| `.br-row__head` | 3.42 ❌ | **5.28 ✅** | 4.81 | 5.43 |
| `.br-row__badge` | 4.70 ✅ | 4.70 ✅ | 8.76 | 8.76 |
| `.br-row__reason` | 3.92 ❌ | **4.95 ✅** | 5.59 | 5.14 |
| 禁用「创建分支」 | 3.19 ❌ | **5.71 ✅** | **2.39 ❌** | **4.83 ✅** |
| `.br-create .el-checkbox__label` | 4.34 ❌ | **8.31 ✅** | 9.25 | 8.79 |
| 分支名 / 计数徽标 | 16.24 / 15.25 ✅ | 同 | 17.47 / 16.54 ✅ | 同 |

**AC7.2 spinner**：`animationName=none` / `getAnimations().length=0` → **`animationName='git-spin-fcca32fe'` / `length=1`**（产物层编译为 `[data-v-…] svg.ic.spin{…}`）。
**AC7.3 动效降级**：`page.emulateMedia({reducedMotion:'reduce'})` → `matchMedia(...).matches=true`、`animationName='none'`、`getAnimations().length=0`；非 reduce 态同元素正常转。

**AC7.4 拆分表**：

| 表面 | 卡片基线 | S3 后实测 | 归因 |
|---|---|---|---|
| `.br-row__badge` | 2.78 / 8.76 | 4.70 / 8.76 | **S3 修好**，插件未改 |
| 复选框标签 | 2.50 / 9.25 | 4.34 / 9.25 | **S3 部分修好**，差 0.16 → 插件改 regular |
| `.br-hint` / `.br-row__head` / `.br-row__reason` | 3.18 / 2.80 / 3.12 | 3.99 / 3.42 / 3.92 | **插件自身**（opacity 降级） |
| 禁用主按钮 | 1.63 / 2.39 | 3.19 / 2.39 | **插件自身 + EP 默认态**（暗色 2.39 的直接成因是 EP `dark/css-vars.css` 的 `html.dark .el-button{--el-button-disabled-text-color:#ffffff80}`） |

两个实测得到的根因：① 禁用按钮暗色不达标源自 **EP 自己的暗色变量**，不是 Sems 自己的色；② 复选框标签第一版只做到 4.34:1 —— EP 的 `.el-checkbox__input.is-checked+.el-checkbox__label` 与 `.el-checkbox__label` **同为 (0,3,0)** 且靠后加载会赢 ⇒ 补 `.is-checked` 选择器后才到 8.31:1。

**卡片建议的 `--el-text-color-placeholder` 被实测否掉**（该 token `#8F8478` 在本主题浅色面上最高 3.45:1）→ 改用 `--el-text-color-secondary`（5.75:1），偏离已记录。

**门禁**：`design:check` PASS（硬编码色值 485，基线 2501，减少 2016；compliance 新增 0）；lint 0 error / 32 warning；插件 vitest 8 文件 / 67 例全绿；产物重建 PASS。

## AC8 · S7 前端竞态与状态闸

**改动面**：`GitBranchesView.vue`（主体）、`http.ts`（401 指引 + 错误码）、新测试 2 文件。

| 子项 | 实现 | 判据 |
|---|---|---|
| **竞态 · 请求世代守卫** | `listGen`/`commitsGen`/`refreshSeq` 三个计数器；`refresh()` 取 `gen=++listGen` → 回来先比对世代，不匹配**直接丢弃**（不写 data / unavailable / loadError）；`finally` 里 `if (seq===refreshSeq)` 才清 loading（旧刷新不得提前清掉新刷新的 spinner）；写操作启动时 `++listGen` → 在途刷新作废 | 真浏览器 + 真 git 夹具 |
| **总闸合并** | 写操作期间禁刷新（`refresh()` 开头 `if (busy) { refreshAfterBusy = true; return }`，写完由 `endWrite()` 补刷）；刷新在途时允许写操作并由世代守卫兜底 | 同上 |
| **错误可恢复** | 加载错误块加「重试」（`data-test="branch-load-retry"`）；操作错误面板加「重试」（`data-test="branch-op-retry"`，删除走 `runWithConfirm` 二次确认不被绕过）+ 关闭按钮连带清重试落点与原始异常；401 专门指引行（`data-test="branch-op-error-401"`） | 同上 + 单测 |
| **分支名行内校验** | `validateBranchName()` 只覆盖「明显非法」（空/>255/空白与控制字符/`\ ~ ^ : ? * [`/前导 `-`/`..`/`@{`），**不复制后端整张规则表**；`if (nameError) return` → 非法名**一个请求都不发**；输入框 `:maxlength="255"`、`:aria-invalid`、行内 `role="alert"` 提示 | 同上 + 单测 |
| **禁用原因不再无声** | `gateReason` 按 `create`/`switch:x`/`delete:x`/`loading` 分别给文案；可见横幅 `data-test="branch-busy-hint"` + 刷新按钮 `title` + 其它行按钮 `title` | 同上 + 单测 |
| **401 错误契约** | `http.ts` 新增 `ApiError`（带 status + 可选 code）、`UNAUTHORIZED_HINT`、`isUnauthorizedError()`；错误体 `code` 带出但**前端不按码分流**（拿不到按文案兜底） | 单测 5 例 |

**AC8.1 真浏览器竞态**（隔离实例 dev-stack：`InstanceId=s7-race`、`DataRoot=.temp/s7-race/data`、后端 :7301 / 前端 :7399，真 git 夹具 main + feature/x + feature/y）——请求流水（脚本日志 `.temp/s7-race/evidence/s7-race-check.log`）：

```
04:12:33.572Z GET  /api/projects/1/git/branches      ← 刷新，被拦截延迟 500ms
04:12:33.865Z POST /api/projects/1/git/branches/switch ← 刷新仍在途时点的「切换」（+293ms）
```

判定输出：

```
[竞态] 迟到刷新落地后： feature/x 徽标数 = 1 ； main 徽标数 = 0
[竞态] 判定： PASS（当前徽标 = 目标分支 feature/x）
```

**AC8.2 错误可恢复 + 401**（真浏览器）：

```
[错误500] 错误块文案 = "读取失败：请求失败(500): 注入的 500：读取分支列表失败\n重试" ；「重试」按钮数 = 1
[错误500] GET 计数：刷新前 2 → 失败刷新后 3 → 点「重试」后 4 ；列表已恢复
[错误500] 判定： PASS
[401] 文案 = "读取失败：请求失败(401): 未通过身份验证（宿主 API 令牌缺失或已过期）——请重新登录，或到宿主「设置 → 安全」检查 API 令牌后重试\n重试"
[401] 判定： PASS（专门的令牌指引，不是「未知错误」）
```

**AC8.3 行内校验（零请求）**：

```
[行内校验] 提示 = "分支名不能包含空格或控制字符" ；aria-invalid = true ；maxlength = 255
[行内校验] 创建按钮禁用 = true ；POST 创建请求数 0 → 0
[行内校验] 判定： PASS
```

**AC8.4 状态闸**：

```
[状态闸] 总闸提示 = "正在切换分支「feature/y」，其它操作暂不可用"
[状态闸] 刷新按钮禁用 = true ；title = "正在切换分支「feature/y」，其它操作暂不可用"
[状态闸] 旁支行切换按钮禁用 = true ；title = "正在切换分支「feature/y」，其它操作暂不可用"
[状态闸] 判定： PASS
```

**AC8.5 三道门禁**：`pnpm -C Plugins/Sems/web test` → `Test Files 10 passed (10)` / `Tests 81 passed (81)`（基线 8 文件 / 67 例 → +2 文件 / +14 例，**无红**）；`pnpm -C ForgeSelf.Web lint` → `0 errors, 32 warnings`（与基线**完全一致**）；`pnpm -C ForgeSelf.Web design:check` → `[style-tokens] 硬编码色值合计 485（基线 485）… PASS`、`[design-compliance] … PASS`（色值数与基线持平，未新增硬编码色值）。

**AC8.6 产物**：`pwsh scripts/build-plugin-web.ps1 -Plugin Sems` → exit 0，`index.js 235849 bytes` / `style.css 147614 bytes`（dist mtime 12:15 晚于源码 11:50）。

**隔离与红线**：全程只起自己拉起的实例；teardown 前核对 PID 50384(dotnet, 听 7301) / 75876(node, 听 7399) 归属我方 DataRoot，`dev-stack.ps1 -Stop` 后两端口均已释放；`:51888` 全程未交互；未删任何目录/数据库，临时产物全在 `.temp/s7-race/`。

**S7 待决项（交用户拍板，见根 TODO.md）**：① 分支名规则的共享契约（前端只镜像「明显非法」子集；终态应是前后端同源，超出本卡范围）；② 前端是否按 `code` 分流（待 code 词表定稿）；③ 总闸方向性（实现为「写期间禁刷新 + 刷新在途允许写打断」，严格双向互斥会让卡片验收场景不成立）；④ `dev-stack.ps1` 状态文件写死 `.temp/dev-stack.json`（并发会话互抢，建议参数化 `-StatePath`）；⑤ 插件前端没有 lint 门禁（宿主 eslint 不覆盖 `Plugins/*/web`）。

## AC8b · S4 前端消费 `refreshFailed`（主代理补做，S4+S8 遗留的最要紧项）

**缺陷事实**（`Plugins/Sems/TODO.md`【P1·前端】）：后端 S4 已把「写命令已落地、但操作后的回读失败」改成 `success=true` + `refreshFailed=true` + `refreshMessage`，但**前端没有任何消费方**：

- HTTP 层 `request()` 拆封 `{success, data}` → `data`，**信封上的 `refreshFailed`/`refreshMessage` 被丢弃**（远端路径 `GitStatusData` 内无此字段 → fetch/pull/push 完全拿不到）；
- 分支路径虽在 `data` 内带同名字段（`GitBranchListData.RefreshFailed`），但前端没读；
- 后果：回读失败时后端返回的 `data` 是**兜底值**（分支 = 空列表；远端 = 两组空分组、计数全空），界面直接铺上去 → 用户看到「0 个分支」「0 项待提交」，**误以为写操作没生效** → 去重试 → 拿 409「分支已存在」。

**修法（前端单点改，后端契约不动）**：

1. `http.ts` 新增 `carryRefreshMeta()`：拆封成 `data` 时把信封上的 `refreshFailed`/`refreshMessage` **搬到 data 上**（data 自带同名字段时以 data 为准 —— 分支路径后端在业务层写的值；信封只补空缺）；`data` 非普通对象时不动。
2. `gitApi.ts`：`GitBranchListData` / `GitStatusData` 增两个可选字段；新增 `refreshFailedOf()` / `refreshMessageOf()` 两个判据（`refreshMessageOf` 剥掉后端原文的前导从句「已X，但状态刷新失败：」，只取原因，前端自己拼统一文案）。
3. 两个视图各加 `handleRefreshFailed()`：命中时 ① toast「<动作>已提交，但状态刷新失败：<原因>」（warning，**不说「失败」**）；② **单独再触发一次** GET 列表 / 状态，用真实数据覆盖兜底值。分支面板的刷新走 `refreshAfterBusy` → `endWrite()` 在 busy 闸放开后发出（写后读解耦，不在写操作中途并发刷新）。

**AC8b.1 守卫（新增 2 文件 5 例）**：

| 用例 | 断言 |
|---|---|
| 创建分支回读失败 | toast 走 **warning** 且含「已提交」+「状态刷新失败」；**不含**「创建分支失败」；`getGitBranches` 调用数 **+1**（单独再刷一次） |
| 切换分支回读失败 | 同上（warning + 已提交 + 列表再刷一次） |
| 分支正常路径 | **无** warning；仍走「已切换到分支」成功文案；`getGitBranches` 调用数**不变**（不多发） |
| 远端获取回读失败 | warning + 「已提交」+「状态刷新失败」；**不含**「获取失败」；`getGitStatus` 调用数 **+1** |
| 远端正常路径 | 无 warning；仍走「已获取」成功文案；`getGitStatus` 调用数**不变** |

**AC8b.2 门禁**：`pnpm -C Plugins/Sems/web test` → **`Test Files 12 passed (12)` / `Tests 86 passed (86)`**（基线 10/81 → +2 文件 / +5 例，**无红**）；`pnpm -C ForgeSelf.Web lint` → `0 errors, 32 warnings`（与基线一致）；`pnpm -C ForgeSelf.Web design:check` → PASS（色值 485 = 基线 485、a(token族)=170）。

**连带修的一处**：`ProjectGitView.tabs.test.ts` 的 `gitApi` mock 缺 `refreshFailedOf`/`refreshMessageOf` 两个新导出 → 组件取不到 → 抛「No export is defined on the mock」→ 既有断言失败。**补 mock（不改既有断言）** 后该文件 5 例全绿。

## AC9 · S10 stderr 回显脱敏

**单一实现点**（新 `Plugins/Sems/Services/GitErrorSanitizer.cs`），后端两 Service 共用 + 前端镜像一层：

| 规则 | 实现 |
|---|---|
| URL 内嵌凭据 | `(?<=://)[^\s/@'"<>]+@` → `***@`（userinfo **整段**替换） |
| Windows 盘符路径 | `(?<![A-Za-z0-9_])[A-Za-z]:[\\/][^\r\n'"<>]*` → `<项目根>` |
| UNC 路径 | `(?<![A-Za-z0-9_\\])\\\\[^\r\n'"<>]*` → `<项目根>` |
| POSIX/MSYS 路径 | `(?<![A-Za-z0-9_:/\\])/(?:[^\s/'"<>\\]+/)+[^\r\n'"<>]*` → `<项目根>` |

**AC9.2 探针 8 例全 PASS**：凭据遮蔽 / 网络不可达类不带原文 / 绝对路径占位 / **普通信息逐字不变**（不误伤）/ 退出码保留 / 多行只回首行 / 分支服务兜底 / 幂等。分类表补 `unable to access`、`could not read from remote repository` → 网络不可达类（**不带原文**）；显式认证失败仍走更精确文案。

**AC9.3 前端**：`gitApi.ts` 新增 `sanitizeGitMessage()` 镜像，5 处展示点全部改走分类文案 + 脱敏。**插件 vitest 6 文件 / 60 例全绿**；lint 0 error。

**主代理补的一处残留泄漏**（S10 点名、无权改）：`GitStatusService.cs:416` 的 `GitStatusText.Describe` git-error 分支仍把 `detail` 原样拼进文案（HTTP 与 MCP 工具两个消费面共用该出口）→ 改走 `GitErrorSanitizer.Sanitize(FirstLine(detail))`；`dotnet build Plugins/Sems/Sems.csproj` → **0 错误 0 警告**。

## AC10 · S11 测试覆盖缺口

**AC10.1 假阳性 → 真守卫（先红后绿反证）**：原反模式用例用裸 `JsonSerializer.Serialize`（上限 64）→ 14/15 段路径**根本不抛** → 永远绿。改为 `new JsonSerializerOptions { MaxDepth = 32 }`（与 MVC 出参管道实际行为一致），并新增「用**生产 DTO** 构造未折叠 14 层深树 → 断言必抛 `JsonException`」。

| MaxDepth | 结果 |
|---|---|
| 32 | 两例 PASS，exit=0 |
| **临时改 64** | `Unfolded_DeepTree_...` **FAIL**：`No exception was thrown` / `Expected: typeof(JsonException)`，exit=1 |
| 改回 32 | 两例 PASS，exit=0 |

**AC10.2**：三端点（`git/fetch`/`git/push`/`git/pull`）补 HTTP 层矩阵（200+data / 200+success=false 且断言无 `data` 字段 / 404 / 409）+ 反射断言路由前缀与 `HttpPost`；折叠徽标组件级 5 例（含「同型非折叠目录点击后**确实会展开**」⇒ 证明「折叠目录不可展开」那条不是空断言）；`pushBranchMessage` 等 6 例放**新建** `confirmOps.test.ts`（`.test.ts` 才不被 `exclude` 静默跳过）。
**AC10.3**：前端 **3 文件 42 例 → 6 文件 60 例全绿**。

**未执行（如实）**：后端用例受 `dotnet test` 沙箱阻断 → 「写了但未执行」，CI 命令 `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~Sems"`。

## AC11 · S12 文档回填 + 折叠根因归因修正

**AC11.3 归因实测裁定（推翻原审查结论的「归因」部分）**：

| 项 | 原审查记录 | 实测裁定 |
|---|---|---|
| 生效上限 | 「STJ 默认 32」与「MS 文档默认 64」互斥，必有一错 | **32 对、归因错**：来源是 **ASP.NET Core MVC 的 `MvcJsonOptions.JsonSerializerOptions.MaxDepth` 默认值**；STJ 库侧 `MaxDepth=0` → 生效 64 |
| 临界层数 | 未测 | **13 层成功 / 14 层抛错**（三档运行时 .NET 10.0.12 / 8.0.27 / 7.0.20 一致），与线上「≥14 段击穿」精确吻合 |
| 异常文案 | pilot 自引 `The maximum configured depth of 32 was exceeded` | 三档实测均为 `A possible object cycle was detected. ... maximum allowed depth of 32.`；pilot 文案属 ≤.NET 6 时代措辞（该运行时本机无，**未复测**） |
| 原证据数字 | 「嵌套 28 层超 MaxDepth=32」 | **不自洽**（28 < 32）；临界是第 14 层节点（深度 2×14+4=32） |

**AC11.1** 两份需求文档改前 grep「对比度\|视觉\|暗色\|WCAG\|色差」= **0 命中** → 改后 `04` 18 处 / `05` 17 处，且含可测阈值（`B-VIS1~4` / `R-VIS1~4`）。
**AC11.2** `ui-design-brief.md` 新增「模块 22 · Git 分支界面」：10 状态表 + 亮/暗实测表 + 7 条 token 约定 + 基线声明（明写「8a75a011 实测 / 9e2a369b 未复测」）。

**AC15.1 归因补正留痕**：主代理把结论更正回**四处出处** —— 审查报告 N-6 / P2-10、交接卡 S12、`Plugins/Sems/TODO.md`、pilot `05-evidence.md`（追加独立「归因补正」节，**原文不改写**）。

## AC12 · S13 前端布局与可访问性

**七个子项全落地**：长作者名（`title` + `max-width:120px` + 省略链 + `min-width:0`）/ 日期列定宽 96px（**未改文案**，改文案需动 `gitApi.ts`，属另一卡的落点）/ 字号 `12.5px`→`12px` + 补 `line-height` / 胶囊 `999px`→`var(--radius-md)`（同文件另 2 处一并修）/ 页签 WAI-ARIA（**照抄仓内 `Plugins/DesignSystem/web/src/shell/ModeBar.vue`**）/ `.git-tabs` 加 `flex:none` / 反馈统一为 `showToast` + 页内失败留痕。

**面板常驻 DOM（`v-show`）**：否则未选中页签的 `aria-controls` 会指向不存在的 id；**分支管理子组件仍 `v-if` 按需挂载**，不预取分支数据。

**AC12.3 组件级断言**（`ProjectGitView.tabs.test.ts` 5 例）：选中页签 `tabindex="0"` / 未选中 `"-1"`；两页签 `aria-controls` → `#git-panel-changes` / `#git-panel-branches` **均真实存在**且 `role="tabpanel"` + `aria-labelledby` 回指；`keydown.right` 后 `aria-selected` 翻转、`tabindex` 互换、`document.activeElement` 跟随。

**AC12.2** `design:check` PASS（色值 466 与 a=170 **均未变**）；lint 0 error / 32 warning；插件 vitest 8 文件 / 67 例全绿。

## AC13 · S14 仓库级零散

| 项 | 读数 |
|---|---|
| **b** `classify-risk.ps1 -Format json` | 改前崩（`类型 'System.Collections.Hashtable' 不支持字典的序列化`）→ 改后合法 JSON（`"byLevel": { "L0": [...], "L2": [...] }`，键已是字符串）；`-SelfTest` 冒烟 PASS；text 模式与改前**逐字一致** |
| **d** `dev-stack.ps1 -DataRoot` 相对路径 | 隔离探针：旧逻辑落进 `ForgeSelf.Api\bin\Debug\net10.0\.temp\...` → 新逻辑 `<repo>\.temp\...`（与 CWD 无关）；脚本新增回显「数据根（生效）/ 插件源（生效）」 |
| **e** 构建通道统一 | 全仓 `pnpm (run )?build` 命中 69 处 / 49 文件 → 58 处 / 42 文件；`.agents/skills/**` 21 处 / 7 文件 → 11 处 / 4 文件；改动范围内**旧命令残留 = 0** |
| **a** `check-agent-trust.cjs` | 改前 FAIL **5**（原文含 feature-map 失配 ×3、single-writer 41→42、AGENTS.md 未登记）→ 改后 FAIL **1**（仅剩 AGENTS.md 登记项） |
| **c** `style-token-baseline` 口径 | 目录计数 → **文件级增量**：基线总量 2501 → 485（实测 485），**空槽差 2016 → 0**；覆盖粒度 13 个目录 → **41 个文件**逐文件；同改动对照实验：旧口径 PASS（抵消漏洞）/ 新口径 FAIL |

**AC13.4 剩下的 1 条**：「AGENTS.md 未登记信任闭环」—— 该行是 2026-11-30 合并时被丢的（合并说明原文：「origin 新增的 agent-trust-loop 注册行因保护文件写入审批未通暂未并入，原文已交用户手工补」）。**AGENTS.md 是五段工作契约，改它需 ADR** ⇒ 本批不擅自改，已登记为待决项。

**AC13.5 收紧后仍绿**：`design:check` 全量 PASS（`硬编码色值合计 485（基线 485，文件级增量口径）` / `compliance a=170 b=0 c=0 d=0`）；`classify-risk.ps1 -SelfTest` PASS。

## AC14 · S1-b AgentHub 构建产物瘦身

**调研结论**：三条发布/打包入口 —— 链 A `package-plugin.ps1`（插件更新包，自带装 prod 依赖 + robocopy，**不依赖 csproj**）、链 B `publish-host.ps1`（宿主发布包，走 `StageAllPlugins` 从 bin 整树 staged，**依赖 csproj**）、链 C `publish-plugin.ps1`（publish 输出从不带 RuntimeWorker）。`.forgeself-plugin` 已退役（真实产物是 `.zip`）。

**决定性事实**：`StageRuntimeWorkerAssets` 把 src/dist **拍平**进 `RuntimeWorker/`（**没有 `dist/` 子目录**）→ 宿主按 `<base>\...\RuntimeWorker\dist\index.js` 找不到 bin 副本 → 逐级上溯命中**源码树** ⇒ **bin 里那 9.5 万文件对 Worker 是纯死重**。

**改动**：csproj 删除 Build 期拷贝、换一次性自清理 target（`RemoveDir` + `ContinueOnError` 降级为告警，不让 housekeeping 打红构建）；`publish-host.ps1` 新增出包时刻 stage RuntimeWorker（`pnpm install --prod --hoisted` → 校验 `@botiverse/oar` + `dist/index.js` → robocopy，**任一失败即 fail closed**）。

| 验收项 | 读数 |
|---|---|
| **AC14.1** 产物文件数 | 95,539 → **39**（Debug 与 Release 同）；旧副本自愈清理 |
| 增量构建耗时 | 1m37s → **6.7s**（首次 246.7 s 全耗在一次性删 9.5 万文件） |
| **AC14.3** 守卫 | `check-plugin-bin-size.ps1` **exit 0**：`ok Plugins/AgentHub/bin/Debug/net10.0 文件数 39`，54 个输出目录全过 |
| **AC14.2** 插件更新包 | exit 0（569.9 s），35.8 MB，包内 `RuntimeWorker/node_modules` 18,719 条 / 126.6 MB，`@botiverse/oar` ✅ |
| **AC14.2** 宿主发布包 | exit 0（428.8 s），日志 `==> agenthub: stage RuntimeWorker (dist + prod node_modules) into publish output`；`dist\index.js` ✅ + node_modules 18,648 文件 / 126.6 MB ✅ |
| Worker 仍能启动 | 隔离实例（端口 7401）health 200；`OAR Worker 启动成功`；`/api/agent-hub/runtimes` 200 → 5,495 字符真实 JSON |
| 全仓 build | exit 0 / 0 错误 / 1,919 警告 / 155.7 s |

**红线遵守（值得记录）**：子代理发现 `scripts/dev-stack.ps1` 启动时会**无条件强杀** `.temp/dev-stack.json` 记录的 PID，而那台是并发会话的**活实例**（PID 35940 / 7301）⇒ 它**没有用 dev-stack**，而是按同一套隔离契约自起实例（端口 7401、独立数据根），teardown 只杀自起 PID 52480 + 其子 node，**并发会话的 7301/7399 全程未受影响**。

**三个既有缺陷（标出但未越界改）**：① 插件更新包缺 `RuntimeWorker/dist/index.js`，且 `package-plugin.ps1:257` 的三件套校验以 `RuntimeWorker/src/index.ts` 为条件 → **整段永不触发（死校验）**；② `ForgeSelf.Api/bin/{Debug,Release}/net10.0/plugins/AgentHub/RuntimeWorker/node_modules` 各留 95,500 文件陈旧副本（不影响守卫/启动/发布输出，清理需 `dotnet clean ForgeSelf.Api`，会打断并发会话故未做）；③ 两条发布链会在源码目录跑 `pnpm install --prod --hoisted` 剪掉 devDeps（既有行为，csproj 的 `BuildRuntimeWorker` 会自愈）。

## AC15 · 归因补正（见 AC11.3 与 AC11 的留痕说明）

四处出处全部更正为「上限 32 来自 MVC `JsonOptions.MaxDepth` 默认值」，pilot `05-evidence.md` 另加独立「归因补正（2026-12-13 · 隔离探针实测）」节，**历史原文保留不改写**。

## 命令契约实测（本批）

| 命令 | 读数 |
|---|---|
| `dotnet build ForgeSelf.slnx --nologo` | **0 错误**（多轮：1755 / 1919 / 618 警告，基线存量差） |
| `dotnet build Plugins/Sems/Sems.csproj --nologo` | **0 错误 0 警告** |
| `pnpm -C ForgeSelf.Web lint` | **0 error** / 32 warning |
| `pnpm -C ForgeSelf.Web design:check` | **PASS**（色值 485、a=170） |
| `pnpm -C Plugins/Sems/web test` | **全绿**（3 文件 42 例 → 8 文件 67 例） |
| `pnpm -C ForgeSelf.Web test` | 148 文件 / 1504 例 → 1 failed（既存 PC-045 5 s 超时）/ 1503 passed，**红从 2 降到 1，无新增红** |
| `node scripts/check-agent-trust.cjs` | FAIL **5 → 1** |
| `pwsh scripts/classify-risk.ps1 -SelfTest` | PASS |
| `pwsh scripts/check-plugin-bin-size.ps1` | **exit 0**（红→绿） |
| `node scripts/check-plugin-style-tokens.mjs` | exit 1（**故意红**：5 插件 10 处 EP `:root`，正是它要拦的） |
| `dotnet test` | **本机不可用**（沙箱阻断 testhost `OpenProcess` → `Win32Exception(5)`）→ 后端测试证据须在 CI/常规机取 |
