# AI-Native Pilot Result（最终汇报）

> 任务：sems git/status 深目录树折叠（修复 STJ MaxDepth=32 序列化中断）+ 前端折叠提示｜状态：**已完成并打包 1.6.1 投递更新源（未提交前状态，提交见本卡 commit）**。

## 1. Repository Understanding

- Sems git/status 链路：`ProjectsController` → `GitStatusService`（porcelain v2 -z 解析 + BuildTree 目录树）→ `Ok(new{success,data})`；`sems_git_status` 工具与 HTTP 封套同构（`ForgeJson.Default`，MaxDepth 默认 32）。
- 交付链：单插件包走 `pnpm run package:plugin` → 统一交付目录 `OpenForgeSelfPluginUpdates`；宿主 `GET /api/plugin/updates` 检查 + `POST /api/plugin/update/{id}` 版本化切换热重载（不重启宿主）。

## 2. Selected Task

修复用户报告的 git/status「返回纯文本」：根因 = 深层未跟踪路径（≥14 段）建出 13+ 层树，序列化中途超 MaxDepth=32 抛异常，响应头已发 → 连接掐断 → 半截 JSON（DevTools 预览降级纯文本）。用户拍板方案 A + 追加「超上限不返回子目录」+「前端加折叠提示」。

## 3. Result

| 项 | 结果 |
|---|---|
| 根因修复 | `MaxTreeDepth=12` 封顶：达上限目录 `folded=true`+`foldedCount=N`，深层子目录不返回；folded 条件序列化省略，浅树字节级零变化 |
| 前端 | 折叠目录「深层 N 项已折叠」徽标 + 点击不展开；零自定义 token |
| 验证 | Sems.Tests 114/114；vitest 42/42；build 0 错误；毒仓库端到端 15952B 断流 → 200/24081B 完整 JSON |
| 交付 | 1.6.1 打包（SHA256 已登记）投递 `OpenForgeSelfPluginUpdates`，与 51888 更新源 LocalDir 逐字一致 |

## 4. Validation & Review

- 工件链门禁：verify-pilot-artifacts.ps1（轻量模式 + Enforce 三开关）全绿后提交。
- 测试：Sems.Tests 114/114（含序列化回归反模式用例——修复前必抛 JsonException）、前端 vitest 42/42、`dotnet build ForgeSelf.slnx` 0 错误。
- 端到端：隔离实例（7301）注册真实毒仓库 IOC_API，修复前同请求稳定断流 15952B（curl exit=18）→ 修复后 200 / 24081B / curl_exit=0 / JSON 合法，树恰 12 层、4 折叠节点字段全正确；浅树响应无新字段（`"folded":false` 出现 0 次）。
- Review 复盘见本卡 06-review.md（Final Decision: APPROVED）。

## 5. 教训

- 这类序列化中断在宿主文件日志完全不落，要去 **Windows 事件日志**（.NET Runtime 来源）找堆栈——排查时绕了弯。
- `build-frontend.ps1` 版本感知增量以 package.json version 为准：改码未 bump 会被 [skip]，本地验证先删 dist 产物强制重建。
- FillCount 重构时文件叶曾返回 0 污染父目录 count——折叠逻辑与计数逻辑必须同卡测试（已有共存用例守住）。

## 6. 遗留

- 51888 安装 1.6.1：等用户页面「检查更新」或明确指令（未触碰运行实例）。
- UI 徽标在发布实例的像素级走查：待安装后补（AC4 已在隔离实例验证产物）。
