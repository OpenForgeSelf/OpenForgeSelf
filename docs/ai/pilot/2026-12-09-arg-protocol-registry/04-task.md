---
task_id: 2026-12-09-arg-protocol-registry
feature: 048
risk: { level: L2, triggers: ["ForgeSelf.Api/Program.cs", "ForgeSelf.Api/Plugins/PluginManager.cs", "ForgeSelf.Api/AppBuilder.cs"], raised_by_agent: true }
gate1: { mode: user-direct, at: 2026-12-09, ref: "用户确认方案1 常驻实例处理 + pre-flight 授权" }
gate2: { mode: reviewer, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - ForgeSelf.Abstractions/IArgProtocol.cs
  - ForgeSelf.Api/Services/Protocol/ArgProtocolRegistry.cs
  - ForgeSelf.Api/Services/Protocol/ProtocolUiOpener.cs
  - ForgeSelf.Api/Controllers/ArgProtocolController.cs
  - ForgeSelf.Api/Plugins/PluginManager.cs
  - ForgeSelf.Api/AppBuilder.cs
  - ForgeSelf.Api/Program.cs
  - ForgeSelf.Api/Services/Terminal/TerminalInstanceForwarder.cs
  - ForgeSelf.Api/Services/Terminal/TerminalLaunchBootstrap.cs
  - ForgeSelf.Api/Services/Terminal/TerminalOpenSecretsShim.cs
  - Plugins/SmartTerminal/Services/SshArgProtocolHandler.cs
  - Plugins/SmartTerminal/SmartTerminalPlugin.cs
  - ForgeSelf.Api.Tests/Plugins/SmartTerminalTests/SshArgProtocolHandlerTests.cs
  - ForgeSelf.Api.Tests/Services/Protocol/ArgProtocolRegistryTests.cs
  - ForgeSelf.Api.Tests/Services/Protocol/SshArgProtocolHandlerIntegrationTests.cs
  - docs/02-features/048-arg-protocol-registry.md
  - docs/adr/0003-arg-protocol-registry.md
  - docs/README.md
  - ForgeSelf.Web/scripts/check-features.mjs
  - ForgeSelf.Web/e2e/plugins/smart-terminal/arg-protocol.live.spec.ts
  - TODO.md
  - docs/ai/pilot/2026-12-09-arg-protocol-registry
rollback: "git checkout -- 上述已跟踪文件；新增文件移入 .trash 后由用户决定是否删除"
writeback: { feature_doc: docs/02-features/048-arg-protocol-registry.md, reason: "新增启动参数协议注册能力档案" }
---

# Agent Task

## Objective

宿主提供协议注册/遍历框架；二次进程只转交原始 args；常驻实例遍历插件协议、命中建会话、通用 opener 打开浏览器。

## Scope

### Allowed

04 头部 `expected_files` 列出的文件，含对应单测与文档。

### Forbidden

不改根启动器 `Bootstrapper`；不改 `plugin.json` 冻结字段；不替换既有 `forgeself:` / `--open-terminal` 路径；不碰工作区其它会话在途改动；不提交 git；不出现禁用字眼。
