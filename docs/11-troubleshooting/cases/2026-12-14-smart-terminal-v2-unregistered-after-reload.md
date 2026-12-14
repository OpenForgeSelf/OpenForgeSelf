---
id: 2026-12-14-smart-terminal-v2-unregistered-after-reload
title: 智能终端热重载后工具报 ISmartTerminalV2 未注册
pc: PC-060
severity: P1
evidence: Verified
---
# Case：2026-12-14 智能终端热重载后工具报 ISmartTerminalV2 未注册

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC，不复述。

## 1 现象

运行中的宿主（`versions/2.4.22.2612101102`）里，智能终端页面有 PTY 会话 `p1617dc1332`。`st_run_command` 参数正确时返回 `No service for type 'ForgeSelf.Api.Plugins.SmartTerminal.Services.ISmartTerminalV2' has been registered.`。参数写成 `_command` 时，校验先返回 `缺少必填参数: command`。`st_list_sessions` 同为这条 DI 错误；更早一次是 `插件服务已卸载: ISmartTerminalV2`。

出处：运行实例日志 `{数据根或版本目录}/Log/2026_12_14.log`（本例宿主 `2.4.22.2612101102`）15:50:41 禁用并重新启用 `smart-terminal` v2.2.1.2612140822，15:51:06 起工具失败。

## 2 复现红灯

`dotnet test ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj --nologo --filter FullyQualifiedName~SmartTerminalToolResolveAfterReloadTests`

修复前（目录已挂上、`CreateHostScope` 尚未询问它）：

```
失败 宿主没有新类型身份时_四个工具仍解析到当前插件实例
System.InvalidOperationException : No service for type 'ForgeSelf.Api.Plugins.SmartTerminal.Services.ISmartTerminalV2' has been registered.
at StListSessionsToolFunction.ExecuteAsync ... SmartTerminalToolFunctions.cs:line 237
失败: 1，通过: 1，总计: 2
```

通过的那条是「没有实时目录时仍抛同一原文」。修复后同一过滤器 18 条相关测试通过（含本类、`PluginContextDiExtensionsTests`、`SshArgProtocolHandlerIntegrationTests`、`PluginServiceRegistryTests`）。

## 3 根因（5 Whys + 第 6 问）

1. 工具 `GetRequiredService<ISmartTerminalV2>` 抛未注册 → 宿主作用域里没有这个 Type。
2. 工具经 `CreateHostScope` 进的是宿主容器，不是插件子容器。
3. 宿主转发描述符是启动时抄下来的 Type；15:50 禁用再启用换成了新程序集。
4. 子容器里的 `AddSingleton<ISmartTerminalV2>` 有执行（日志「初始化完成」），页面控制器走实时注册表，所以 PTY 还在。
5. 新工具实例持有的是新 Type，宿主容器对不上。
- **第 6 问：** 控制器热更新 500 已有激活器，工具单测把服务直接塞进假宿主，没有一条测试表达「宿主容器缺少当前 Type、实时目录里有」。

## 4 同类扫查命中表

| 位置（文件:行） | 同根因？ | 处置（已修 / 已守卫 / TODO#） |
|-----------------|----------|-------------------------------|
| `Plugins/SmartTerminal/Services/SmartTerminalToolFunctions.cs` 八处 `CreateHostScope` + `GetRequiredService` | 同根因 | 已修：`CreateHostScope` 先问实时目录，调用点不改 |
| `Plugins/SmartTerminal/Services/SshArgProtocolHandler.cs` `request.Services.GetService<ISmartTerminalV2>` | 同根因 | 已修：`ResolveLive` |
| `Plugins/FileTools/FileToolsPlugin.cs` 卸载时 `GetService<IFolderScanJobStore>` | 同根因 | 已修：`ResolveLive` |
| `Plugins/SamplePlugin/SamplePlugin.cs` `GetService(ISampleGreetingService)` | 同根因 | 已修：`ResolveLive` |
| `ForgeSelf.Api/Plugins/Services/PluginAwareControllerActivator.cs` | 同根因，已走实时注册表 | 未改 |
| `Plugins/ScriptRunner/Hubs/ScriptExecutionHub.cs` 取 `IHubContext` | 否，要的是宿主 SignalR | 不改 |
| `Plugins/MemorySystem/MemorySystemPlugin.cs` Apply 期 `ctx.Get<IServiceProvider>()` | 否，Apply 时宿主 provider 尚未 seed，回落插件自己的 provider | 不改 |

## 5 修复与被否方案

修法见 [PC-060](../problem-classes/PC-060-plugin-service-stale-type-after-reload.md) §3。被否：在 `SmartTerminalPlugin.Apply` 再补一行注册——该行 2026-11-12 已在。

## 6 重构提案与结论

R0。不把宿主容器换成可热追加描述符的实现。实时目录就是现有 `PluginServiceRegistry`，`CreateHostScope` 多一次查找。替换宿主 `IServiceProvider` 会碰到作用域工厂和 `RequireHostProvider` 的引用相等断言，本次不值得。

## 7 守卫落地

G1 `SmartTerminalToolResolveAfterReloadTests`，G2 `CreateHostScope_PrefersLiveDirectory_And_StillResolvesHostServices`。首次，无逃逸。

## 8 逃逸分析（二次复发必做，首见可写「N/A 首次」）

N/A 首次。控制器路径的激活器没有覆盖工具。

## 9 基建改进

公共解析口增加 `IPluginServiceDirectory` / `ResolveLive`。之后插件自有服务不要再假设宿主转发描述符在热重载后仍然有效。

## 10 复用赋能

新插件工具解析自己的服务时走 `CreateHostScope`（目录在则自动实时）或 `ResolveLive`。直接 `GetService` 插件类型的新代码要先过 PC-060 的 lens。

## 11 证据

| 结论 | 等级 | 出处 |
|------|------|------|
| 15:50 热重载后出现未注册原文，此前是「插件服务已卸载」 | Verified | 运行日志 `2026_12_14.log` 15:21 与 15:50–15:51 |
| `Apply` 里已有 `AddSingleton<ISmartTerminalV2>` | Verified | `Plugins/SmartTerminal/SmartTerminalPlugin.cs` |
| 修复前四个工具红灯，修复后相关 18 测试通过 | Verified | 本节 §2 命令 |

## 问题类归档

[PC-060](../problem-classes/PC-060-plugin-service-stale-type-after-reload.md)

## 重构提案

R0，见 §6。

## 悬空教训

无。
