# 00 · Repository Understanding

- 仓库：OpenForgeSelf。宿主 `ForgeSelf.Api`（.NET 10）+ Abstractions + Core + 插件 `Plugins/SmartTerminal`，前端 `ForgeSelf.Web`。
- 已有链路（pilot 2026-11-12-smart-terminal-open）：`ForgeselfProtocol.TryRegisterCurrentProcess` 写 HKCU；`Program.cs` 全局 Mutex 命中时 `TerminalLaunchBootstrap.TryForwardToRunningInstance` → `TerminalInstanceForwarder.TryForward` POST `/api/smart-terminal/inbound` → 退出 0；主实例 `PreparePrimary` 把 query 入 `TerminalOpenInbox`；`TerminalUiOpener` 带 token 打开 `/smart-terminal`。
- 缺口：解析硬编码（`forgeself:` / `--open-terminal`），转交端点写死单一插件；`IPlugin` 只有 `Apply(IContext)`，`plugin.json` 无协议字段，宿主不提供协议注册/遍历。
- 关键约束：`ForgeSelf.Core/Context.cs` 共享表为 `ConcurrentDictionary<Type, object>`，同类型只能一个实例 → 多协议必须走注册表服务；插件 `Apply` 在 `AppBuilder.CreateWebApplication` 的 `RegisterAllServices` 阶段执行，早于宿主 DI Build → 需 `ProvideHostService` 提前 seed。
- 既有会话创建：`Plugins/SmartTerminal/Services/TerminalSessionService.V2.cs` 的 `OpenSession(CreateSessionRequest, source, isAgent)` 同步建会话并 `StartSshShell`，口令用完即焚；`TerminalInboundSession.Build` 可复用为参数→请求转换范式。
- 工作区存在其它会话在途改动（AIAgent 前端等），本批不碰、不提交。
- 适用问题类：无新增；协议注册属宿主扩展点新增，沿用 ADR-0003 记录。
