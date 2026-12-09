# 03 · Plan

## Files

新增：
- `ForgeSelf.Abstractions/IArgProtocol.cs`：契约 + DTO。
- `ForgeSelf.Api/Services/Protocol/ArgProtocolRegistry.cs`：遍历/短路/异常隔离。
- `ForgeSelf.Api/Services/Protocol/ProtocolUiOpener.cs`：通用 opener（带 token 打开 route+query）。
- `ForgeSelf.Api/Controllers/ArgProtocolController.cs`：`POST /api/protocol/inbound`。
- `Plugins/SmartTerminal/Services/SshArgProtocolHandler.cs`：两套格式识别 + 建会话。
- `ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/SshArgProtocolHandlerTests.cs`：单测。
- `ForgeSelf.Api.Tests/Services/Protocol/ArgProtocolRegistryTests.cs`：单测。

修改：
- `ForgeSelf.Api/Plugins/PluginManager.cs`：`HostProvidedServiceContracts` 增 registry，Build 前 seed。
- `ForgeSelf.Api/AppBuilder.cs`：注册 registry 单例 + 通用 opener 所需配置。
- `ForgeSelf.Api/Program.cs`：Mutex 命中分支改通用转发；冷启动 Build 后派发。
- `ForgeSelf.Api/Services/Terminal/TerminalInstanceForwarder.cs`：payload 改原始 args + 通用端点。
- `ForgeSelf.Api/Services/Terminal/TerminalLaunchBootstrap.cs`：移除硬编码解析转发，保留登记与 opener。
- `Plugins/SmartTerminal/SmartTerminalPlugin.cs`：`Apply` 注册 handler。
- `docs/02-features/048-arg-protocol-registry.md`、`docs/adr/0003-arg-protocol-registry.md`、`docs/README.md`、`TODO.md`。

## Test Plan

- 单测：两套格式 CanHandle 与解析细节；端口缺省 22；`%22`/引号还原；孤立 token 兜底；registry 短路/异常隔离；转发 payload 为原始 args。
- 集成：受环境限制（无常驻发布实例与端口占用约束）以单测 + 源码守卫覆盖；真实二次进程走查记 limitation。

## Verification

- `dotnet build ForgeSelf.slnx --nologo`
- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~ArgProtocol|FullyQualifiedName~SshArgProtocol"`
- `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"`
- `pnpm -C ForgeSelf.Web lint`
- `pwsh scripts/verify-pilot-artifacts.ps1 -TaskId 2026-12-09-arg-protocol-registry -EnforceHeader -EnforceAcCoverage -EnforceInteraction`
