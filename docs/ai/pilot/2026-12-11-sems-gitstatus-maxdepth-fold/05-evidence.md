# Evidence — sems git/status 深目录折叠修复（1.6.1）

## Verified（实测来源：本机命令直跑，exit code + 输出正文；运行实例观测均只读）

## AC1 折叠形态正确（单测）

- 命令：`dotnet test Plugins/Sems.Tests --nologo`
- 结果：**114/114 通过**（含折叠形态改写 3 条 + 新增「折叠目录与浅文件叶共存」1 条）。
  - 14 段路径 → 树恰 12 层，第 12 层目录节点 `folded=true`、`foldedCount=2`、children 不序列化；
  - 共存场景：`a/b/.../l/m/x.ts` + `m/y.ts` 两条同点折叠 + `top.txt` 浅文件叶，祖先目录 `a` count=2 聚合正确。

## AC2 序列化不再中断

- 序列化回归单测：对 14 段折叠后树执行 `JsonSerializer.Serialize`（默认选项）通过；同输入在修复前实现（无折叠）必抛 `JsonException: The maximum configured depth of 32 was exceeded`——反模式用例守住根因。
- 端到端（隔离实例 7301 + 真实毒仓库：本地 IOC_API 工作区）：
  - 修复前（旧 dll）：`curl exit=18`，chunked 稳定断在 **15952B**、HTTP/1.0 断在 19837B，响应停在 `"path":"` 未完成字符串；
  - 修复后：**HTTP 200 / 24081B / curl_exit=0 / JSON.parse 通过**，树实际最大层级 12（上限 12），4 个折叠节点 `folded/foldedCount/children 缺省` 全部正确，折叠样本 name=`lib/net8.0/System.Text.Encodings.Web.dll`、祖先 `Tools` count=64 聚合正常。
- 根因证据留档：Windows 事件日志 `.NET Runtime` EventId 13 完整堆栈（`$.data.Groups.Tree.Children...` 嵌套 28 层超 MaxDepth=32）。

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
