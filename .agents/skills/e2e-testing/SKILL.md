---
name: e2e-testing
description: OpenForgeSelf 端到端测试统一技能（应用层 + 插件层归口同一套 e2e）。单 Playwright 配置 + globalSetup 自动构建宿主、起 publish 宿主（真实后端 7102）、起前端 dev server（7002）、解密真实 API 密钥注入浏览器；所有用例零 mock 走真实前后端。含每个插件一个 e2e + 截图读图常规化视觉检查（图标/间距/颜色/留白/对齐/遮挡/溢出）。当用户要求「跑 e2e」「给插件写 e2e」「验证页面」「截图视觉检查」「统一/整合 e2e 测试」时使用。
version: 1.0.0
---

# 端到端测试统一 SOP（e2e-testing）

> 本项目 e2e 是**唯一**的前后端集成测试手段（前端无独立单测体系），故所有 e2e 归口本技能：
> **单一 Playwright 配置 + 单一 globalSetup**，应用层用例（首页/聊天/待办/插件商店…既有 28 个）
> 与插件层用例（每插件一个目录）共用同一真实环境，不再另设独立技能/配置。

## 何时用

- 全量/单功能回归：应用层功能（首页、聊天、待办、插件商店、API 网关…）
- 给某个插件补 e2e：验证其远程界面真实渲染 + 视觉质量
- 截图读图常规化视觉检查（图标/间距/颜色/留白/对齐/遮挡/溢出）

## 快速开始（Level 1）

```bash
cd ForgeSelf.Web

# 全量（应用层 + 插件层，整体回归）
pnpm exec playwright test --config=playwright.config.ts

# 仅某插件
pnpm exec playwright test --config=playwright.config.ts e2e/plugins/sems

# 仅某应用层用例
pnpm exec playwright test --config=playwright.config.ts e2e/app.spec.ts
```

环境全自动：globalSetup 负责构建宿主、起 publish 宿主、起前端 dev、解密真实 token；teardown 只杀本次拉起进程。

## 单一环境（globalSetup 做了什么）（Level 2）

1. **构建宿主**：`dotnet publish` 到 `.temp/e2e/<ts>/publish/`（独立目录，避开运行中宿主对 DLL 的独占锁）；
   ⚠️ **宿主签名（`scripts/sign-publish.ps1`）必须经 `pwsh` 调用**（2026-10-04 起这只是全局规则的局部体现：**执行脚本统一 `pwsh`、禁止 `powershell` 5.1** → AGENTS §2.3 / agent-workflow §B6）：从 Node `spawn` 的 `powershell.exe`（5.1）无 `Cert:` 提供程序（`drive=False certs=0`，2026-10-01 实证），签名必失败；`pwsh` 同语境正常（`global-setup.ts` 已固定 `pwsh`）。开关：`E2E_SIGN_EXE=false` 完全跳过 / `warn` 失败仅告警（默认 `true` 必须签名成功）；
2. **起 publish 宿主**：`ForgeSelf.exe --console`，端口取 `ForgeSetting.config` 的 `PortNumber`（默认 `7102`；`51888` 是历史手动冷启验收端口，非默认，勿硬编码），**必须带实例标识** `FORGESelf_INSTANCE_ID=<id>`（env）或 `--instance-id=<id>`（CLI）——宿主有硬编码全局 Mutex 单例锁，缺省会与开发实例（如用户手动起的 `ForgeSelf.exe`）互斥而「另一个实例已在运行」拒启动；e2e 用独立 id（如 `e2e-<ts>`）即可并存。数据目录经 `ASPNETCORE_ENVIRONMENT=Development` 落到 `publish/Data`（全新、隔离用户 `~/.forgeself`），轮询 `GET /api/health` 直到 200；
   ⚠️ **端口被占 = 测试会悄悄打在旧产物上**（2026-09-30 实测）：7102 上若已有宿主在答（上一次被中断的 e2e 残留、或用户自己起的），
   新宿主绑不上但健康检查照样 200，于是断言读的是**旧构建**——本案里"版本自洽"断言（`plugin.json.Version == meta.modelVersion`）把它抓了出来
   （期望 2.6.7、实际 2.6.6）。所以：跑 e2e 前先确认 7102 空出。
   ⚠️ **红线只护「用户运行中的实例」，不护「宿主进程」这个类别**（ADR-0004）：7102 若被**用户实例**占着，agent 不动它，请用户关闭；若是**自己起的隔离实例**（`FORGESelf_INSTANCE_ID` + 独立 DataRoot + 端口），agent 可直接停/换端口，**无需问用户**。本地验证一律走隔离实例，不要因「宿主不能动」停下问用户。
   用例里保留那条版本自洽断言别删；根治办法（起宿主前探端口 + 打印占用者路径 / 用随机端口）属测试基建，需用户点头。
   ⚠️ **长用例的超时预算要挂在 `test.describe.configure({ timeout })` 上，不是写在体内的 `test.setTimeout()`**
   （2026-09-30 实测红过一次）：`test.setTimeout()` 要等用例体开始执行才生效，而 `page` fixture（起浏览器 +
   首次导航到"要现编译几百 kB 插件产物的 vite dev server"）本身就要十几秒 —— 挂在体内时它仍按默认 30s 被掐，
   报错是 `Test timeout of 30000ms exceeded while setting up "page"`，且**不产出任何截图/证据文件**（看着像代码坏了，其实是预算没给到）。
3. **起前端 dev server**（webServer `pnpm run dev`，`7002`）—— 既有 app spec 走此；vite 代理把 `/api`、`/plugins`、`/plugin-view` 转发到 7102 宿主；
4. **初始化真实 API 密钥**：宿主启动即幂等生成并加密存储 `ApiToken`；globalSetup 调 `GET /api/api-server/init-token`（首启无鉴权）拿明文 → 注入 worker 环境 `E2E_API_TOKEN`；`e2e/helpers/real-auth.ts` 的 `getRealApiKey` 优先用 `E2E_API_TOKEN`，回退 AES 解密 `ForgeSetting.config`（路径由 globalSetup 经 `FORGE_SETTING_CONFIG` 指向临时数据目录）；fixture 自动 `injectRealApiKey` 注入 `localStorage['forge_api_token']`；
5. 写出 `.temp/e2e/<ts>/state.json`：`{ baseURL, apiBaseUrl, apiKey }`；
6. **teardown**：只杀本次拉起的宿主/前端进程，不误杀用户手动实例。

> 现状（已落地）：`playwright.config.ts` 已接入 `e2e/global-setup.ts`/`e2e/global-teardown.ts`；每次运行把宿主 `dotnet publish` 到 `.temp/e2e/<ts>/publish/`，并以 `ASPNETCORE_ENVIRONMENT=Development` 起宿主（数据根 = `.temp/e2e/<ts>/publish/Data`，全新且隔离用户 `~/.forgeself`），应用层与插件层用例共用同一环境。

## 目录与用例布局（Level 2）

```
ForgeSelf.Web/e2e/
  helpers/real-auth.ts        # 真实 token 解密 + 注入（已存在，全局共享）
  global-setup.ts             # 构建+起宿主+起前端+初始化 token → state.json（已实现）
  global-teardown.ts          # 只杀本次拉起进程（已实现）
  fixtures/e2e.ts             # 自动注入真实 token 的插件层 fixture（已实现）
  *.spec.ts                   # 应用层 e2e（既有 28 个，保持不动）
  plugins/
    <插件id>/<id>.spec.ts     # 插件层 e2e（每插件一个目录）
```

- 应用层用例直接 `import { test, expect } from '@playwright/test'`（baseURL 7002 已就绪），零 mock。
- 插件层用例 `import { test, expect } from '../fixtures/e2e'`，认证 `injectRealApiKey(page)`，路由走 `plugin.json` 的 `frontend.route`（sems=`/sems`）经宿主 `/plugin-view/<id>` 命名空间注册。

## 插件 e2e 写法（Level 2）

1. 建 `e2e/plugins/<id>/<id>.spec.ts`，从 `../fixtures/e2e` 导入。
2. 认证：`injectRealApiKey(page)`（真实 token，不 mock）。
3. 真实后端数据驱动，断言真实渲染（不 mock 业务接口）。
4. 截图 + 读图视觉检查（见下）。

## 新增一个插件 e2e（Level 2 细化）

同上「插件 e2e 写法」四步；一个插件一个目录，不堆进应用层 spec。

## 冒烟必须触达执行链（2026-11-05 立 · 铁则）

**每插件冒烟 e2e 必须真实触达一次该插件的核心 POST/执行链，只断言「页面加载/标题渲染」不算冒烟。**

- 背景：2026-11-05 夜班连出三缺陷（PermissionMode 枚举字符串 400 / 命令执行链 P0 / 持久化 P1）全部逃过了「页面加载型」冒烟——标题渲染绿 ≠ 契约通、执行链通、数据落位。
- 最低标准：`POST 主资源 → POST 执行动作 → 读回断言副作用`（如 smart-terminal：建会话 → run echo → 断言 stdout 含标记 + 命令记录 exitCode==0/completed）。
- 契约回归锚：请求体里带上**最近修过的枚举/字段以字符串交换**（如 `permissionMode: 'AskWrite'`）——让「STJ 只收数字」这类序列化回归当场 400。
- 读回用统一 helper 抛「状态码+原文」，禁止裸 `res.json()`（见下文鉴权节）；断言锚定本用例唯一标记（`e2e-<id>-<ts>`），防读到残留数据假绿。
- 确实无执行链的纯展示插件（极少数）才允许降级为页面加载断言，但必须在 spec 头注释写明「无 POST 面，降级理由：…」。
- **选择器坑（2026-11-05 db-dev db-admin 实证）**：[data-testid^="conn-"] 前缀匹配会撞到容器级 testid（如 conn-list），再叠 hasText 选中容器 → click 落空（无报错、状态不变，且可能被展开态掩蔽）。检查项：前缀匹配 testid 时必须确认唯一性（.locator(...).count() 恒为 1）或改用精确 testid；hasText 命中行后 click 前断言目标可见+可点（enabled）。
- **功能地图**：用户路径和稳定文案以 `docs/feature-map/` 为准。新定位优先 `getByRole`、ARIA 名称或 data 属性。新增 `locator('.class')` 会让 `scripts/check-agent-trust.cjs` 的类选择器棘轮变红。流式输出轮询结束态，不用固定长等待当作完成。

## 跑多深：三档门禁（2026-09-28 定，与 AGENTS §5.6 同源）

**不要每次无脑全量**（全量一轮 ≈38 分钟），也**不要拿定向结果报「门禁绿」**。按改动面选档：

| 档 | 命令 | 何时 |
|----|------|------|
| **快** | `node node_modules/@playwright/test/cli.js test --config=playwright.config.ts e2e/plugins/<id> --output=../.pw-out-<id> --reporter=list` | 每次改完本插件/本页面的代码 |
| **中** | 同上 + 目标应用层入口（如 `e2e/menu-route-consistency.spec.ts e2e/plugin-remote-view.spec.ts`） | 改了 `plugin.json.frontend`、路由注册、菜单声明 |
| **深** | 全量单配置整跑（不带文件参数） | 改了 `e2e/global-setup.ts` / `playwright.*.config.ts` / `e2e/fixtures/**`（全体插件共用）、发版/tag 前、或专跑基线治理批次 |

- **深档跑完先对基线再判责**：本仓全量并非全绿（2026-09-28 实测 102 passed / 82 failed），四类既有红 = 陈旧断言（`chat.spec.ts` 28 等，签名 `.input-textarea`/`.menu-button`/`.hero-section`）、需真实 LLM 通道、依赖 :51888 实跑宿主却跑在隔离配置下（`quick-links` 那批）、4 worker 并发超时。**新增的红才是自己引入的**；非自己的也要贴真实报错 + 归属 + 记 TODO。
- 汇报必须写明**跑的是哪一档、覆盖哪些文件**；跨切面改动停在「快」就报绿 = 流程违规。
- **插件目录的 e2e 在同一宿主库上不可并行（2026-10-03 实测，深档跑法要点）**：全量 `--workers=4` 时 `e2e/plugins/design-system` 红 A1（`试穿/微调不得改动任何已有项目`，收到的 `e2e-mushxak1` 其实是同目录 `design-system.spec.ts` 的项目），而把该目录**单独**升到 4 worker，红的却是**另外两条**（S3 向导超时、工作台 `page.evaluate: Error: 500`）——**红项随时序漂移**；同一份终态源码 `--workers=1` 整目录 33/33 绿。⇒ 深档要么整跑 `--workers=1`，要么并行批次里把插件目录排除后单跑串行；**不要因为 4-worker 的红去收窄用例判据**（那类"任何已有项目都不许变"的守卫本来就是全局的）。另记最新基线：`145 passed / 75 failed / 4 skipped / 1 did not run（15.2m，4 worker，总数 225）`。
- 依赖 :51888 的 spec 与默认隔离配置天然冲突（会 `积极拒绝`）：这类要么显式走 `playwright.live.config.ts`，要么改造成隔离实例可跑。
- **MCP 协议面 e2e 客户端合规（2026-10-17 实测，官方 ModelContextProtocol.AspNetCore SDK 化后的两个必修坑）**：① `initialize` 的 `clientInfo` 缺必填 `version` ⇒ SDK 严格反序列化抛 JsonException ⇒ **HTTP 500**（与有/无状态无关，自研 handler 时代不报所以旧 spec 长期带病）；② SDK 应答统一 SSE（`event: message\ndata: {…}`），直接 `res.json()` 必崩 ⇒ 驱动层用 `parseRpcJson` 按 content-type 解（参照 `e2e/plugins/mcp-center/mcp-center.spec.ts`）；③ `tools.listChanged` 旗标由 SDK 自动推导（有状态=true、无状态=缺键）不可覆写，断言写「tools 存在」而非严格旗标。
- **瞬时 toast 断言要按渲染生命周期写，快照会骗人（2026-10-17 PC-008 修复批实证）**：ElMessage 类反馈约 3s 自动销毁——失败后 error-context 快照里「无任何 message 节点」≠「从未出现过」（可能早已闪现即灭，误导排障 4 轮）。要点：① 断言窗口 内紧接动作后立即 `expect(locator).toContainText(…, { timeout: 30_000 })` 仍会轮询错过瞬时节点——要抓文案截图时在点击后 ≤500ms 内拍；② 区分反馈载体：工具测试台用自定义 `.test-toast` 弹层，而 CRUD 动作反馈多为 `ElMessage`（class `.el-message--success/--error`），断错载体 = 永远等不到；③ 文案真源以 handler 代码为准（读 `ElMessage.success(...)` 实参），不得由「看起来像 toast」反推。
- **宽松 mock 全绿 ≠ 协议合规（同上批教训，PC-008 lens）**：自带 mock MCP 服务器不校验 initialize 必填 clientInfo，单测/集成/e2e 三层全绿仍被真实服务器 -32602 拒绝。合规类结论必须至少一个真实/严格靶子（如 DeepWiki 公开端点 A/B 对照）或规范字段清单直测，禁止拿宽松 mock 绿当合规证据。
- **Browser 子代理走查截图硬阻塞（2026-10-17 两轮实测）**：Qoder 浏览器窗口最小化时报 `NATIVE_BROWSER_VIEWPORT_UNAVAILABLE`（viewport=0×0、`document.hidden=true`），`window.focus/resizeTo`/重新导航均无效——**功能核对可降级为 evaluate 派发真实 `.click()` + DOM 断言完成，但不得把空截图当「已存证」**；在 05-evidence 如实标注缺失原因，并先清测试数据/还原环境再收尾；补拍需用户把浏览器窗口还原前台。
- **间歇红归因「环境竞用」前必须干净窗口证伪（2026-10-18 PC-009 实证）**：「API 直连 poll 通过而浏览器卡片仍在」这类分叉表象确实像双实例竞用，但先查端口矩阵（`Get-NetTCPConnection -State Listen` 目标端口全空）复跑一次（成本 ≈1 分钟）再下结论——本批 T020 被「竞用」假设吸收两轮，实际是宿主 `request.ts` 对 204 空体裸 `res.json()` 被空 catch 吞的**产品缺陷**（干净窗口确定性红）。环境归因必须是排除法终点，不是第一站。
- **中文文案断言以码点为准，不信乱码终端（2026-10-18 实证）**：控制台 GBK 乱码下把快照里「提供商」误读成「提供者」写进正则，致全套用例白红一轮；核对真实文案用 `[System.Uri]::EscapeDataString(...)` 解快照/响应文本，或直接比对 Unicode 转义。
- **降级/优雅分支 = 缺陷温床（2026-10-18 PC-010 第三次命中，升级为铁则）**：旧应用层 e2e 给「stdio npx 连不上」写了优雅降级分支，Windows 启动/帧协商/序列化三层全灭时套件照样绿。规则：**凡真实世界依赖（npx/官方 SDK/外部公开端点）的用例一律零容忍断言（必须 connected/success，无降级 pass）**；同根因修复后用报错逐字同款做红灯锚。配套：自家 mock 靶子必须至少一个**非同构变体**（如 mock-mcp-server.js 的 `--mode stdio-ndjson` 对 LSP 双帧型矩阵），禁止靶子与客户端说同一种方言当合规证据。
- **Playwright 断言不滚动，证据截图前必 `scrollIntoViewIfNeeded`（2026-10-18 读图发现）**：`toContainText` 通过≠目标元素在视口内；直接 `page.screenshot()` 产出的证据图可能根本没拍到被断言条目（图与标注名实不符）。模式：断言链 → `locator.scrollIntoViewIfNeeded()` → 截图 → **读图核验图里真有结论声称的东西**（读图环节是最后防线，不能只存图不读）。

## 运行态宿主（51888）手工走查：token 注入标准入口（2026-09-24 内置）

e2e 全自动场景已由 globalSetup 覆盖（自动解密 + `injectRealApiKey`）。**运行态宿主手工走查**
（如验证用户正在用的 :51888 实例）需 token 时，一律用仓内工具，**禁止每次现写解密探针**：

```bash
# 1) 拿当前宿主明文 token（读 ~/.forgeself/Config/ForgeSetting.config，支持 --config 覆盖）
node scripts/get-forge-token.cjs

# 2) 注入浏览器 localStorage['forge_api_token'] = <上一步输出> 后导航（bu / 任意浏览器通道）
```

- 注意：宿主每次启动轮换 `ApiToken`、`init-token` 一次性 —— 走查前确认目标宿主为当前运行实例；
  宿主重启后须重新 `get-forge-token.cjs`（旧 token 立即失效）。
- DLL 字符串验证（发布产物是否含/不含某实现）用 `node scripts/probe-dll-string.cjs <dll> <str> [--expect-absent]`。
- 发现缺正规入口的场景 → 先补工具/用例再走（AGENTS §5.0：不写一次性 temp 脚本当验证手段）。

### 对运行实例写 `*.live.spec.ts`：四个时序铁律（2026-10-26 AIAgent 工具卡验收实证）

对 `:51888` 这类运行实例做「开页即断言」的验收（`playwright.live.config.ts` 只 `testMatch '**/*.live.spec.ts'`，
默认配置 `testIgnore` 掉它，否则会拿 7102 隔离实例跑错靶子），四条都踩过、都表现为**假红**（看着像产品缺陷，其实是时序）：

1. **定向不要用文本**：历史会话可能同名（实例上有两条「查看当前项目结构」），`.sess__item` 的 `title` 就是 sessionId →
   用 `.sess__item[title="<sessionId>"]`；更稳的是把 id 注入 `localStorage['forgeself-agent-session-id']` 后直接打开，少一次点选。
2. **会改消息区的请求一律 `waitForResponse`，不要 `waitForTimeout`**：首屏与 reload 都走 `loadHistory → hydrate`；
   点会话后立刻统计会读到空态欢迎语（`bots=1 toolCards=0` 的经典假红）。先注册 `waitForResponse` 再 `reload()/click()`。
3. **boot 要等 onMounted 的 hydrate 落定**：history 响应回来 ≠ mounted 结束，末尾还有一次 `hydrate(messages)` 会**覆盖**消息区；
   抢在它之前发送，用户消息与流式内容会被一起清掉（表现为「断流后半截正文丢失」「流中只剩欢迎语」）。做法：响应 + 固定 settle（2s）。
4. **不可现场自证的项用端点级故障注入，并标注**：实例若 `/api/ai-agent/**` 不校验 token（实测无 token 也 200），真实 401/断流/挂死
   只能靠 `page.addInitScript` 包一层 `window.fetch` 拦单一 SSE 端点；证据与汇报必须写「故障注入」而非「通过」。
   注入「断流」用 `controller.close()`（不发 done），**不要 `controller.error()`** —— 后者会让浏览器清空未读队列，连已发的那帧都丢。

## 交互确认类用例（危险操作 / 可见状态突变，Level 2 必做）

凡「点一下立即生效、且用户看得见状态变化」的按钮（归档 / 删除 / 发布 / 批量改 / 取消运行…），
**先确认该动作是否该有二次确认**，再按两条路径各写一条断言，缺一不可：

| 路径 | 必须断言 |
|------|----------|
| 取消 | 弹窗可见（`expect(box).toBeVisible()`）→ 点取消 → 弹窗消失 + **列表/DOM 未变** + **后端状态未变**（用 `request.get` 复核，不能只看 UI） |
| 确认 | 点确认 → 状态按预期变更（同样用 `request` 复核后端真实状态，而非只信 UI 消失） |

- **只测确认路径会漏掉「确认根本没接上、点一下就执行」这类回归**——AIAgent 归档按钮 2026-09-22 即此（用户实测反馈）。
- 弹窗定位：Element Plus → `.el-message-box`；按钮在弹窗内 scope 后 `getByRole('button', { name })`，避免命中页面同名按钮。
- 文案也要断言一条关键语义（如软标记动作必含「消息会完整保留」），防止将来被简化成「确定吗？」而丢掉风险说明。
- **真实宿主走查（Level 3）遇到不可逆 / 无 UI 回退路径的动作，只点「取消」，不要点确认**，并在汇报里写明「确认路径已由 e2e 在隔离宿主验证」——不要在用户真实数据上执行不可回退操作。

## 截图读图常规化视觉检查（Level 3，每插件必做，应用层可选）

> 截图产物固定：`ForgeSelf.Web/screenshots/e2e/<插件id>/<场景>.png`。截图后**必须读取图片**逐项核对，不限于以下清单：

| 检查项 | 检查内容 | 判定 |
|--------|----------|------|
| 图标 | 菜单/卡片/按钮图标是否渲染（无破图/占位方框/emoji 乱码） | 图标类是否出现且非空 |
| 间距 | 卡片/列表项间距均匀，无挤压/重叠 | 目测 + 必要时 getBoundingClientRect 断言 gap |
| 颜色 | 主题色/文字色/背景色对齐 `--el-*` tokens，无纯白闪屏 | 计算样式对比 |
| 留白 | 页面四周/标题下合理留白，无贴边 | 目测 |
| 对齐 | 标题/按钮/文本左右对齐一致 | 目测 |
| 遮挡 | 弹窗/浮层不遮挡关键内容，元素不被裁剪 | 目测 |
| 溢出 | 长文本不溢出容器/不出现横向滚动条 | 目测 + scrollWidth>clientWidth 断言 |
| 响应 | 窄屏下布局不崩溃（可选） | resize 后截图 |
| **数值自洽** | 界面显示的字节/占比/合计彼此对得上（**光看 DOM 断言过不代表数对**） | 批次C 实测：e2e 全绿时截图里是「总占用 29B / 行 160KB / 占比 564965%」 |
| **版本徽标** | 插件自带页面标题旁有 `v<X.Y.Z>`（铁律13） | `.ft-version` 类徽标文本非空且匹配 `/^v\d+\.\d+\.\d+$/` |

纯视觉问题（无法用 DOM 断言）用截图对比替代并记录原因（AGENTS §6.2）。

### 视觉取证用例必须锚定「截图里这条就是我建的那条」（2026-10-08 todo-tracker V1 实测）

- **踩到的形态**：取证用例**先用接口建数据、再 `locator('.xx-item').first().click()`**，然后截图 + 断"详情可见"。
  被测页面**不轮询**（§3.4 防闪要求），所以接口建的东西在界面上根本不会出现 —— 它能绿，
  只因为库里躺着**别人留下的残留**；截的图、断的详情全都属于另一条数据。库里一干净就红。
- **两条判据（缺一即算假绿）**：① 建完数据后**显式触发刷新**（点页面上的「刷新」按钮，顺带覆盖这个入口）
  或**先建后 `goto`**（挂载即拉到）；② 定位一律用本用例的**唯一标题**，进详情后再把界面渲染的
  **身份字段**（如 taskKey/uuid）与 `GET /api/<资源>/<id>` 的回读值断**相等** —— 只断"存在/可见"锁不住"是哪条"。
- **同类排查动作**：写"接口建 → 界面读"的用例时，`grep -n "\.first()\.click()"` 本文件，
  凡是裸 `.first()` 且数据来自接口直建的，都要按上面两条补锚点。

## 三条硬规矩（批次C 五跑 e2e 换来，2026-09-28）

1. **跑完必须读截图，且要为「中间态」写断言。** 只断言终态或只看 DOM 存在性会系统性放过时序缺陷：
   进度/部分结果类功能要在 `Running`/`Cancelled` 态回读接口原值，断言不变式（如 `Σ行 + 其他 + 本级 == 总量`、
   `占比 ≤ 100`）。单测侧同理 —— 把**每一个**轮询到的中间视图收下来断言，比只断言终态强，且不 flaky。
2. **大树夹具用「固定路径 + 完成哨兵」复用，不要每次 UUID 新建。** 实测同一份 12000 文件树首建耗时
   40s ↔ 150s 波动，会把用例超时吃光（三跑就是这么红的）。小样本（几百文件）秒扫完，
   取消/进度类用例的取消键已置灰 → **小样本会掩盖时序缺陷**，必须有一棵"扫得慢"的树。
   铁律10（只建不删）本就允许复用，`%TEMP%/ForgeSelfE2E_<插件>_big/.fixture.json` 作完成哨兵。
3. **管道 / 后台通知的 `exit 0` 不是证据。** 首跑后台通知写 exit 0，落盘日志真实是 6 failed。
   判定成败只读 `--output` 之外的**落盘日志摘要**（`X passed` / `已通过! - 失败: 0，通过: N`）。

选择器口径两处高频坑：自绘 tablist 的页签是 `role="tab"`（不是 `button`）；
弹窗按钮名要用 `exact: true`（`name:'取消'` 会子串命中确认键「取消扫描」→ strict mode 撞 2 个）。
同名 class 跨面板复用（如 `.rank-table` 同时是排行表和快照表）时，断言必须限定父容器（`.folders-panel > .rank-table`）。

## 鉴权改造后必查前端 fetch 调用方（2026-09-24 教训）

后端控制器加 `[Authorize("ApiKeyPolicy")]` 后，**前端所有裸 `fetch()` 都会 401**（管理页/远程视图空态，
曾把插件管理页空态误判为「浏览器自动化环境问题」）。改造鉴权时必须：
1. `grep "await fetch(" ForgeSelf.Web/src/services` 列出全部裸 fetch；
2. 对应已鉴权控制器的 service 一律改走 `src/services/authFetch.ts`（自动带 Bearer token，与 request.ts 同键；
   **跨域/第三方 URL 禁用**）；
3. 用 `e2e/plugin-store.spec.ts`（插件管理页鉴权回归守卫：渲染非空态）回归验证；
4. 重发前端：改前端后必须 `build.ps1` 全量重建 wwwroot 再起宿主走查（dev 修复 ≠ 发布态生效）。

另：Playwright 的 globalSetup 与 worker 是独立进程，globalSetup 写的 `process.env.*` 不会传到 worker ——
token 兜底走 `real-auth.ts#readLatestStateToken()`（读 state.json，跨进程真源）。

### 鉴权改造后，**e2e 自己发的 fetch 也算前端**（2026-10-07 PILOT-054 实测）

给 `api/todos*` 全类加 `[Authorize("ApiKeyPolicy")]` 后，应用层用例 `e2e/todo.spec.ts` 里的
`fetch(TODOS_BASE, { method: 'POST' })`（不带 token）当场 401，而 `await res.json()` 把它糊成一句
**`SyntaxError: Unexpected end of JSON input`**，看不出成因。两条口径：
1. 用例内的直连请求一律带 `Authorization: Bearer ${getRealApiKey()}`（`getRealApiKey` 与浏览器注入同源）；
2. 读响应统一走一个"空体/非 JSON 就把**状态码 + 原文**抛出"的小函数，禁止 `res.json()` 裸用 ——
   否则 401/404 永远伪装成 JSON 解析错误。

### 界面"没数据"要能区分四种成因：用响应收集器，不要只看 DOM

`暂无待处理待办` 这一种界面表现至少有四种成因：① 401 被拒 ② 500 ③ 200 但空表 ④ **前端根本没发请求**。
只看 DOM 一种都分不出。做法：`page.on('response')` 把 `/api/` 的 `方法 状态 URL 响应片段` 收进数组，
塞进断言消息（`expect(item, \`面板没有这条待办；浏览器实际响应：${todosOnly(seen)}\`)`）。
实测收益：本批靠它当场把 3 条首页红定性成「首页共发了 0~2 个 `/api/` 请求、其中**没有** `/api/todos`」，
从而排除"被新鉴权拒掉"，把归属落到 `Plugins/Home/web` 的初始化上（另立 TODO）。

## 失败排查（Level 4）

- **全新 worktree 首跑插件 UI e2e 必红的两件缺件（先排环境再判责，2026-10-07 实测）**：
  ① `global-setup.ts:250` 缺 `System.Data.SQLite.dll` / `e_sqlite3.dll` —— 注释声称的仓内
  `build/runtime/Plugins` **不在仓库里**（`git ls-files build/runtime` 为空），新 worktree 也没有 gitignored 的
  `publish/` ⇒ 直接中止。就地解封：从 `ForgeSelf.Api/bin/Debug/net10.0-windows/`（及其 `runtimes/win-x64/native/`）
  复制到 `build/runtime/Plugins/`。
  ② **所有** `Plugins/*/web/dist` 是 gitignored ⇒ 新 worktree 一个插件前端产物都没有，远程入口 404，表现为
  「`menu-route-consistency` 某路由停在 `.plugin-view-state--error`」「首页面板 `.todo-panel` 不存在」，
  **与被测改动无关**。先逐插件**出树构建**（上游 2026-12-03 已删插件 web 的本地 `build` 脚本与独立 devDeps，依赖统一进宿主树）：
  ```powershell
  Get-ChildItem Plugins -Directory | Where-Object { Test-Path (Join-Path $_.FullName 'web/vite.config.ts') } | ForEach-Object {
    pwsh scripts/build-plugin-web.ps1 -Plugin $_.Name
  }
  ```
  产物 = `Plugins/<X>/web/dist/index.js` + `web/dist/style.css`（宿主按「入口同目录 style.css」注入）。
- `宿主构建失败` → 看 globalSetup 报错；多为编译错误需 `dotnet restore`。
- `等待宿主启动超时` → 看 `.temp/e2e/<ts>/backend.log`（DB 连不上、插件加载崩多在此暴露）。
- `401 鉴权失败` → token 唯一真源是 `ForgeSetting.config` 的 `ApiToken`（AES 解密），非 appsettings 的 `ApiKey`（易错点，见 MEMORY）。
- `插件页面 404` → 确认 `plugin.json` 的 `frontend.route` 与宿主 `/plugin-view/<id>` 命名空间一致；宿主须加载新鲜产物（陈旧快照会 404，见 MEMORY 插件快照部署铁律）。
- `500 IPlugin 类型分裂` → 插件快照混入宿主共享 DLL（`ForgeSelf.*`/`NewLife.*`/`XCode.dll`）→ ALC 加载第二份类型 → `Apply` 永不执行。清理快照重发（见 `plugin-publish-verify`）。
- 用例失败但环境正常 → `pnpm exec playwright test --config=playwright.config.ts e2e/plugins/<id> --headed --debug` 复现。

## 代码事实速查（不凭记忆，改机制前先 grep 复核）

- **后端端口**：默认 `7102`（`ForgeSetting.Current.PortNumber`，`ForgeSetting.config` 可改）；`51888` 是历史手动冷启验收端口，非默认，勿硬编码。
- **前端 dev 端口**：`7002`（Vite，`ForgeSelf.Web/vite`）。
- **认证**：`localStorage['forge_api_token']` = 宿主 `ApiToken`（AES-256-CBC 解密）；globalSetup 经 `init-token` 拿明文注入 `E2E_API_TOKEN`，`e2e/helpers/real-auth.ts`（`getRealApiKey` 优先 `E2E_API_TOKEN`/`injectRealApiKey`）注入浏览器。
- **插件前端**：`plugin.json` 的 `frontend.{route,menu,entry,icon}`；宿主经 `/plugin-view/<id>` 命名空间注册（id=kebab-case）。**插件路由取 `frontend.route` 直接注册**（如 sems=`/sems`），仅当与宿主静态路由冲突才回退 `/plugin-view/<id>`；e2e 导航应读 `plugin.json.frontend.route`，勿硬编码 `/plugin-view` 命名空间。
- **宿主实例标识**：`Program.cs` 硬编码全局 Mutex 单例锁；多实例并存需 `FORGESelf_INSTANCE_ID`（env）或 `--instance-id=`（CLI）覆盖 Mutex 名，否则「另一个实例已在运行」拒启动（e2e 用独立 id 与开发实例并存）。
- **宿主必须从 publish 运行**（Production → 数据根 `~/.forgeself`；dev → `程序目录/Data`，两者不互通）。
- **既有 e2e 基线**：`ForgeSelf.Web/e2e/*.spec.ts`（28 个，dev server 7002 + 手动/预发布后端），`playwright.config.ts`（webServer `pnpm run dev`，baseURL 7002）。本技能将其与插件 e2e 统一到同一 config + globalSetup。

## 机制备忘（改机制前先读）

- `e2e/fixtures/e2e.ts` —— 从 `state.json` 解析 baseURL/apiKey
- `e2e/global-setup.ts` —— 构建目录 / 起宿主 / 解密 token / state.json
- `e2e/global-teardown.ts` —— 只杀本次拉起进程
- `playwright.config.ts` —— 单一配置；`globalSetup` 开关（`E2E_SKIP_GLOBAL_SETUP=1` 走手动模式）

## 与现有技能的关系

- 发布/热更新验证 → `plugin-publish-verify`（先发对，再测对）
- 新建插件前端 → `plugin-frontend-scaffold`
- 架构/能力接缝设计 → `architecture-design`
- 本技能聚焦：**应用层 + 插件层 e2e 统一归口**，含截图读图视觉检查。
- （历史）曾单列 `plugin-e2e-testing` 技能，已并入本技能，避免多套 e2e 流程分裂。
