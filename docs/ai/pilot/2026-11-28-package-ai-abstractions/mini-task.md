# mini-task：2026-11-28-package-ai-abstractions（轻量工件链，Intent/Spec/Plan/Task 合并）

## Intent
51888 实例插件更新到打包新版后，MCP 网关「启动失败，网关降级为不可用」。宿主日志（15:48:37，`[McpCenter]` tag）原文报错：`Could not load file or assembly 'Microsoft.Extensions.AI.Abstractions'`。根因：打包脚本 `scripts/package-plugin.ps1` 的宿主共享剥除规则把 `Microsoft.Extensions.*` 一刀切剥除，但 AI 抽象包是独立 NuGet 包、不在任何 .NET 共享框架内，宿主（ForgeSelf 2.4.22）目录零 `Microsoft.Extensions.*.dll`——"宿主已提供"前提对 AI 系列不成立；MCP C# SDK（ModelContextProtocol.*）依赖它，缺了插件即加载失败。旧包能用是因旧安装流程把它带进了插件目录。

## Spec（含边界）
- `Test-HostSharedPackageFile`（scripts/package-plugin.ps1）拆两档：`Microsoft.Extensions.AI*` 返回不剥除（随插件打包）；其余 `Microsoft.Extensions.*` 维持剥除（DI/Logging/Configuration 等属 ASP.NET Core 共享框架，宿主运行时提供，插件本地副本为死重）。
- 剥除判定顺序：ForgeSelf.*/NewLife.* 优先（宿主类型共享，绝不入包）→ AI* 豁免 → 其余 Microsoft.Extensions.* 剥除 → XCode/MX 剥除。
- 决策留痕：脚本内注释写明坑因与日期，防后人"优化"回去。
- 交互：无界面交互（纯打包工具改动，零产品代码触碰）。

## Plan
1. 定位根因：宿主真日志 `~/.forgeself/log/` 插件 tag 失败行 + 宿主目录 DLL 清单核对。
2. 补丁 scripts/package-plugin.ps1（7 行）。
3. 重打包 McpCenter → `2.9.1.2611281558`，落统一交付目录。
4. 用户授权下浏览器页签点更新（宿主不重启）。
5. 验证链五步：API 版本/state → updates 清零 → 日志启动行 → netstat 18890 → 网关探针。

## Allowed / Forbidden
- Allowed：scripts/package-plugin.ps1；本 pilot 目录工件。
- Forbidden：宿主进程启停；Plugins/McpCenter/* 业务代码；手动改宿主版本目录；向交付 zip 手工塞文件。

## AC
- AC1：修复后打包产物（`MCP中心-2.9.1.2611281558.zip`）内含 `Microsoft.Extensions.AI.Abstractions.dll`，与已装版本目录哈希一致。
- AC2：更新后宿主日志出现 `[McpCenter] MCP 网关已启动: http://127.0.0.1:18890`，且 `netstat -ano` 中 18890 处于 LISTENING。
- AC3：网关功能探针不回归：`database`→4、`数据库`→3、守卫语 `zzz_no_hit_xxx`→0。
