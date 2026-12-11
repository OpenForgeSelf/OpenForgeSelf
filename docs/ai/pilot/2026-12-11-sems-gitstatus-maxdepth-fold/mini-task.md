---
risk: L1（Sems 插件内 bug 修复：后端树构建折叠 + 前端折叠提示；零宿主改动、零契约破坏——新增可选字段向后兼容，浅树项目响应字节级零变化；无数据迁移）
feature: none                        # 线上 bug 修复，无特性卡；根因与方案记录在 Plugins/Sems/TODO.md
rollback: 还原本批文件即可（折叠逻辑与前端提示均可独立回退；回退后须重建 web/dist 并重新打包 1.6.0，无库表/配置迁移）
expected_files:
  - Plugins/Sems/Services/GitStatusService.cs
  - Plugins/Sems.Tests/GitStatusParserTests.cs
  - Plugins/Sems/web/src/gitApi.ts
  - Plugins/Sems/web/src/workbench/views/ProjectGitView.vue
  - Plugins/Sems/plugin.json
  - Plugins/Sems/web/package.json
  - Plugins/Sems/TODO.md
---

# Mini Task — sems git/status 深目录树折叠：修复 STJ MaxDepth=32 序列化中断（响应断流半截 JSON）+ 前端折叠提示（1.6.1）

> Task ID：2026-12-11-sems-gitstatus-maxdepth-fold｜轻量形态（bug 修复）｜risk: L1

## Intent

用户报告 sems git/status「无改动返回纯文本」。排查定性：报告现象与工作区干净与否无关，真身是**响应中途断流**——仓库含深层未跟踪路径（如 IOC_API `Tools/dotnet-counters/.store/**`，最深 14 段）时，`BuildTree` 建 13+ 层目录树，System.Text.Json 默认 `MaxDepth=32` 在序列化中途抛 `JsonException`（Windows 事件日志 `.NET Runtime` 完整堆栈实证），此时响应头已发出 → 连接被掐 → 浏览器拿到半截 JSON → DevTools 预览解析失败降级纯文本。curl 实测：chunked 模式稳定断在 15952B（HTTP/1.0 断在 19837B），curl exit=18。

用户拍板方案 A（数据源头封顶折叠），追加指令「可以在序列化前判断，超过上限的深度就不要返回子目录」+「把前端也加上折叠节点提示」。

## Spec

- `GitStatusParser.MaxTreeDepth = 12`：树构建深度封顶。数学依据——HTTP 端点与 `sems_git_status` 工具封套同构 `Ok(new{success,data})` + `ForgeJson.Default`（MaxDepth 默认 32），第 k 层树节点占 JSON 深度 2k+4；12 层 → 最深 30 < 32，留余量。
- 折叠形态（按用户指令）：达上限深度的**目录节点**标记 `folded=true` + `foldedCount=N`，深层子目录不返回（children 不序列化）；组 count 仍真实。
- `GitTreeNode` 新增 `folded` / `foldedCount` 字段，`[JsonIgnore(WhenWritingDefault)]`——false/0 省略，浅树项目响应与旧版字节级一致。
- `FillCount` 重构：文件叶计 1（不落 count，保 G-AC3.1 语义），折叠条目按 foldedCount 计入祖先 count。
- 前端：`gitApi.ts` 类型补 `folded?/foldedCount?`；`ProjectGitView.vue` 折叠目录渲染「深层 N 项已折叠」徽标（仅 --el-* token + color-mix，零自定义 token），点击不展开、chevron 隐藏、去 button 语义。
- 交付：版本 bump 1.6.0 → 1.6.1（铁律 12d：plugin.json + web/package.json 同步），`pnpm run package:plugin sems` 打包投递统一交付目录。

## Interaction Design

- 折叠目录行：目录名右侧渲染金色徽标「深层 N 项已折叠」（title 提示同文案），N = foldedCount 真实总数。
- 折叠目录点击不展开（toggle 拦截 + 行去掉 role=button/tabindex 语义）、chevron 隐藏——与 500 条截断（G-AC9.4）同一设计精神：极深内容不展开，展示层封顶，完整路径信息不丢失（根目录树中仍有祖先目录）。
- 浅树项目（无折叠节点）UI 与旧版完全一致，零感知。

## Plan / Allowed

- Allowed：上列 expected_files 7 文件（后端 1 + 测试 1 + 前端 2 + 版本 2 + TODO 1）+ 本 pilot 目录 4 工件。
- Forbidden：不动宿主与其他插件；不动工具路径封套（同构自动受益）；不改 Truncated（500 条）语义；不 push。

## Task

1. 后端：`BuildTree` 折叠 + `GitTreeNode` 字段 + `FillCount` 重构（中间版文件叶返 0 缺陷当即修正）。
2. 单测：折叠形态改写 3 条 + 新增「折叠目录与浅文件叶共存」+ 序列化回归（修复前必抛 JsonException 的反模式用例）。
3. 前端：类型 + 视图徽标/禁展开；sems dist 经 `build-frontend.ps1 -PluginsOnly -Plugin Sems` 重建。
4. 验证：Sems.Tests 全绿 → 全量 build → 隔离实例（7301）注册真实毒仓库 IOC_API 端到端。
5. 交付：版本 bump → 打包 → 投递 → 核对更新源配置一致。

## 验收标准

- AC1：折叠形态正确——≥14 段路径树恰 12 层，第 12 层目录 `folded=true` + `foldedCount=N` + 无 children 序列化；折叠目录与浅文件叶共存时 count 聚合正确（单测覆盖）。
- AC2：序列化不再中断——序列化回归单测通过（同输入修复前必抛 JsonException）；真实毒仓库端到端 200 / 完整 JSON / curl_exit=0。
- AC3：浅树兼容——`folded:false`/`foldedCount:0` 不出现在响应（实测出现 0 次），旧消费方零感知。
- AC4：前端折叠提示——徽标渲染、点击不展开、dist 产物含新代码（grep 实证）；前端 vitest 全绿。
- AC5：交付闭环——plugin.json 与 web/package.json 同步 1.6.1，插件 zip 产出且 SHA256 登记，投递目录与 51888 插件更新源 LocalDir 一致（配置实测核对）。
