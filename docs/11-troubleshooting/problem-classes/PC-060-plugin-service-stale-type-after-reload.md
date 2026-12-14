---
id: PC-060
title: 热重载后插件服务仍按宿主启动时的类型身份解析
tags: [plugin-di, hot-reload, smart-terminal, type-identity]
invariant: 热重载之后，经 CreateHostScope 或 ResolveLive 解析的插件自有服务必须命中当前挂载的类型身份；宿主启动时写入的转发描述符对不上新 Type 时不得当成未注册。
status: guarded
first_seen: 2026-12-14
recurrences: []
cases: [2026-12-14-smart-terminal-v2-unregistered-after-reload]
signature:
  - {id: S1, kind: test, path: "ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/SmartTerminalToolResolveAfterReloadTests.cs"}
  - {id: S2, kind: test, path: "ForgeSelf.Api.Tests/PluginContextDiExtensionsTests.cs"}
allowlist: []
guards:
  - {level: G1, path: "ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/SmartTerminalToolResolveAfterReloadTests.cs", status: active}
  - {level: G2, path: "ForgeSelf.Api.Tests/PluginContextDiExtensionsTests.cs", status: active}
lens:
  - 这个调用是在解析插件自有服务，还是宿主契约？插件服务走 IPluginServiceDirectory / CreateHostScope，宿主契约仍走宿主作用域。
  - 热重载（禁用再启用、同版本重载）之后，解析用的 Type 是不是当前程序集里的那个？启动时 CollectForwardDescriptors 抓住的旧 Type 不算。
  - 页面控制器已经从 PluginAwareControllerActivator 走实时注册表。工具、启动参数、ctx.Get<IServiceProvider>().GetService 有没有绕开它？
---
# PC-060 热重载后插件服务仍按宿主启动时的类型身份解析

> 本文件是「这一类问题」的唯一真源：规则、扫描方法、修法。事件经过在 case，不在这里。

## 1 不变量与诱因

插件 `Apply` 把服务注册进**插件子容器**。宿主在 `Build()` 之前用 `CollectForwardDescriptors` 把当时的 `ServiceType` 抄进自己的容器，工厂再调 `IPluginServiceRegistry.Resolve`。热重载会卸掉旧 `AssemblyLoadContext` 再加载新 DLL：同名接口是另一个 `Type`。子容器和实时索引跟着新 Type 走，宿主容器里的转发键仍是旧 Type。

工具经 `CreateHostScope()` 问的是宿主容器。新 Type 不在里面，就是 `No service for type '…' has been registered.`。旧 Type 的工厂还能被调到，但索引已经摘掉，抛 `插件服务已卸载`。页面控制器走 `PluginAwareControllerActivator`，直接 `Resolve` 当前类型，所以 PTY 会话还在，只有工具断。

**为什么会犯**：注册表注释和控制器激活器已经写明「转发描述符绑定当时的类型身份」。工具侧沿用「执行期 CreateHostScope + GetRequiredService」这套宿主服务姿势，把插件自有服务也放进去。单测把 `ISmartTerminalV2` 直接放进假宿主容器，测不到「宿主没有这条新 Type」。

## 2 特征签名与扫描方法

- 现象：插件页面正常，同一次热重载之后工具报未注册或已卸载；报错类型的全名还在，程序集身份已经换过。
- G1：`SmartTerminalToolResolveAfterReloadTests` 把宿主容器配成「只有 `IPluginServiceDirectory`、没有 `ISmartTerminalV2`」，四个工具必须拿到目录里的实例；没有目录时列表工具仍抛未注册原文。
- G2：`CreateHostScope_PrefersLiveDirectory_And_StillResolvesHostServices` 用真实 `PluginServiceRegistry` 挂一个插件服务，宿主容器不转发该类型，作用域仍能解析它，同时宿主自有服务不受影响。
- 盲区：既不走 `CreateHostScope` 也不走 `ResolveLive`、直接 `GetService` 插件类型的新代码，本守卫看不到。

## 3 Canonical fix

`PluginServiceRegistry` 同时实现 `IPluginServiceDirectory`，宿主 DI 注册同一实例。`CreateHostScope` 发现目录后，插件类型先 `Resolve`（当前挂载），没有再回落宿主作用域。不走该扩展的调用点用 `ResolveLive<T>()`。

被否：在 `SmartTerminalPlugin.Apply` 再 `AddSingleton` 一行。那一行从 2026-11-12 就在，热重载之后工具根本不问子容器。也被否：把宿主 `IServiceProvider` 换成可追加描述符的自定义容器——控制器激活器已经是这条路的局部版，工具侧复用实时目录即可。

## 4 守卫台账

| 等级 | 载体 | 何时触发 | 覆盖盲区 |
|------|------|----------|----------|
| G1 | `SmartTerminalToolResolveAfterReloadTests` | 智能终端测试 | 只锁四个 st_* 工具 |
| G2 | `PluginContextDiExtensionsTests.CreateHostScope_PrefersLiveDirectory_And_StillResolvesHostServices` | DI 扩展测试 | 不扫描「手写 GetService 插件类型」的新调用点 |

## 5 案例列表

| case | 日期 | 现象一句话 | 是否逃逸（守卫已在但没拦住） |
|------|------|------------|------------------------------|
| 2026-12-14-smart-terminal-v2-unregistered-after-reload | 2026-12-14 | 热重载后 st_* 报 ISmartTerminalV2 未注册，PTY 仍在 | 否（首见；控制器路径已修，工具路径没有同类守卫） |
