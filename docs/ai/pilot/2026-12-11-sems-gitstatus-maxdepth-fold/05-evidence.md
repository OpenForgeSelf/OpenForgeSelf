# Evidence — sems git/status 深目录折叠修复（1.6.1）

## Verified（实测来源：本机命令直跑，exit code + 输出正文；运行实例观测均只读）

## AC1 折叠形态正确（单测）

- 命令：`dotnet test Plugins/Sems.Tests --nologo`
- 结果：**114/114 通过**（含折叠形态改写 3 条 + 新增「折叠目录与浅文件叶共存」1 条）。
  - 14 段路径 → 树恰 12 层，第 12 层目录节点 `folded=true`、`foldedCount=2`、children 不序列化；
  - 共存场景：`a/b/.../l/m/x.ts` + `m/y.ts` 两条同点折叠 + `top.txt` 浅文件叶，祖先目录 `a` count=2 聚合正确。

## AC2 序列化不再中断

- 【2026-12-13 补正】序列化回归单测：**原用例用裸 `JsonSerializer.Serialize`（默认选项 → 生效上限 64）断言「必抛 JsonException: The maximum configured depth of 32 was exceeded」——两处都错**：① 裸 STJ 默认 MaxDepth=0 → 生效 64，14/15 段路径实测**都不抛** ⇒ 该用例是**假阳性、永远绿、锁不住根因**；② `The maximum configured depth of 32 was exceeded` 是 ≤.NET 6 时代措辞，.NET 7/8/10 实测均为 `A possible object cycle was detected. ... maximum allowed depth of 32.`。**正确归因**：生效上限 32 来自 **ASP.NET Core MVC 的 `MvcJsonOptions.JsonSerializerOptions.MaxDepth` 默认值**（宿主 `AppBuilder.cs` 的 `AddJsonOptions` 只改 Encoder 未改 MaxDepth），STJ 库侧默认 0 → 生效 64。**修法（已派单）**：该用例改用 `new JsonSerializerOptions { MaxDepth = 32 }`（与 MVC 默认行为一致）断言「未折叠深树必抛」。
- 端到端（隔离实例 7301 + 真实毒仓库：本地 IOC_API 工作区）：
  - 修复前（旧 dll）：`curl exit=18`，chunked 稳定断在 **15952B**、HTTP/1.0 断在 19837B，响应停在 `"path":"` 未完成字符串；
  - 修复后：**HTTP 200 / 24081B / curl_exit=0 / JSON.parse 通过**，树实际最大层级 12（上限 12），4 个折叠节点 `folded/foldedCount/children 缺省` 全部正确，折叠样本 name=`lib/net8.0/System.Text.Encodings.Web.dll`、祖先 `Tools` count=64 聚合正常。
- 【2026-12-13 补正】根因证据留档：Windows 事件日志 `.NET Runtime` EventId 13 完整堆栈（`$.data.Groups.Tree.Children...`）。**原记「嵌套 28 层超 MaxDepth=32」数字不自洽**（28 < 32）：按第 k 层树节点占 JSON 深度 2k+4 计，**临界是第 14 层树节点（深度 2×14+4=32）**，13 层（深度 30）仍安全 —— 与 2026-12-13 隔离探针实测一致（13 层成功 / 14 层抛错）。

## AC3 浅树兼容（字节级零变化）

- 端到端响应体 `grep -c '"folded":false'` = **0**、`"foldedCount"` 仅随 `folded:true` 出现（`[JsonIgnore(WhenWritingDefault)]` 生效）。
- 浅树项目（如项目 1/9）响应结构与旧版一致，无任何新字段。

## AC4 前端折叠提示

- `ProjectGitView.vue`：折叠目录行渲染「深层 N 项已折叠」徽标（--gold-tint + color-mix，零自定义 token）+ title 提示；`toggle` 拦截折叠目录；`is-folded` 行隐藏 chevron、去 role=button/tabindex。
- 前端单测：`vitest run`（Sems web src）**42/42 通过**；lint 通过。
- dist 产物：`build-frontend.ps1 -PluginsOnly -Plugin Sems` 重建（8:42），`grep "深层.*已折叠"` 与 `is-folded` 在 `dist/index.js` / `dist/style.css` 命中实证。
- 教训记录：`build-frontend.ps1` 版本感知增量以 package.json version 为准，改码未 bump 会被 [skip]——先删 dist 产物强制重建（已记日志）。

## AC5 交付闭环

- 版本：`Plugins/Sems/plugin.json` 与 `Plugins/Sems/web/package.json` 同步 **1.6.0 → 1.6.1**（铁律 12d）。
- 打包：`pnpm run package:plugin sems` → `软件工程管理系统-1.6.1.2612110842.zip`，SHA256=`3AEE985B7179E51ADEF6D340FF9971BAFEE862FAB967E14400DBC5268D29C59A`，exit=0。
- 投递核对：统一交付目录 `OpenForgeSelfPluginUpdates`（仓库根上级）与 51888 插件更新源配置（运行实例数据根下 `config/plugin-update-settings.json`）的 `LocalDir` **逐字一致**（实测读取）。
- 宿主消费机制核实（源码）：`GET /api/plugin/updates`（只读检查）→ `POST /api/plugin/update/sems`（版本化切换 + 热重载，不重启宿主，side-by-side 可回滚）；运行实例未做任何写动作（用户指令「即可」）。

## 归因补正（2026-12-13 · 隔离探针实测）

> 起因：功能交付审查第三轮记「代码与 pilot 称『STJ 默认 MaxDepth=32』，而 MS 文档称默认生效 64，两者互斥必有一错」。本节以实测裁定，**原始记录不改写、只补新证据**。

- **生效上限确为 32，数字对；但归因错** —— 来源是 **ASP.NET Core MVC 的 `MvcJsonOptions.JsonSerializerOptions.MaxDepth` 默认值**，不是 System.Text.Json 库默认（库侧 `MaxDepth=0` → 生效 64）。
- 因果链（已钉死）：插件控制器 `Ok(new{success,data})` → 经宿主 `ApplicationPartManager` 注册进宿主 MVC → `SystemTextJsonOutputFormatter` 写出 → 宿主 `AddJsonOptions` 只改 Encoder、未改 MaxDepth → 上限 32。
- 探针实测（隔离控制台程序，.NET 10.0.12 / 8.0.27 / 7.0.20 三档一致）：同一包络形状下 **13 层树序列化成功、14 层树抛 JsonException**（JSON 深度 2k+4，第 14 层 = 32 命中上限）→ 与线上「≥14 段路径击穿」精确吻合；折叠封顶 12（最深 28）余量成立。
- 三档运行时的异常文案均为 `A possible object cycle was detected. ... maximum allowed depth of 32.`；本 pilot 自引的 `The maximum configured depth of 32 was exceeded` 属 ≤.NET 6 时代措辞（该运行时本机无，**未复测**）。
- **连带发现**：`GitStatusParserTests.cs:357-369` 的反模式用例用裸序列化（上限 64）→ **14/15 段不抛** → 守卫是假阳性、永远绿、锁不住根因。修法：改用 `new JsonSerializerOptions { MaxDepth = 32 }`。