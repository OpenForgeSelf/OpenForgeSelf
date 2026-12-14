# Mini-Task：新版助手默认 read_file + 插件热重载后工具服务实时解析

- **诉求来源**：用户会话 `da85b819…` 在计划执行读 sems 源码时 stuck：`universal_tool` 转发 `read_file` 被 `PAGE_TOOL_SCOPE` 白名单拒绝；`st_*` 报 `ISmartTerminalV2` 插件服务已卸载。新版 `/ai-agent` 无工具勾选 UI，只能靠默认 scope 与运行态修复。
- **Interaction Design**：无界面交互变更；助手页新增「LLM 溯源」按钮打开 `/chat-records?key=<sessionId>&source=Agent`（新标签），不改变对话主流程。

## 背景与目标

1. 默认 toolScope 曾只含 `list_files`/`write_file` 与万能三件套，缺 `read_file`，与 write 先读后写、读码定位矛盾。
2. 插件热重载后宿主 DI 仍持有旧程序集 Type 的转发描述符，`GetService<ISmartTerminalV2>()` 失败，工具注册仍在但执行报「已卸载」。
3. 智能体经 LLM 代理管道的调用应写入聊天录制（`SessionSource.Agent`），便于排障。

## 范围与改动

- `AgentDefaultToolScope.ExtraFileTools` + `PAGE_TOOL_SCOPE` 补 `read_file`；单测对齐。
- `IPluginServiceDirectory` + `PluginServiceRegistry.Resolve`；`CreateHostScope`/`ResolveLive` 优先实时目录。
- SmartTerminal/FileTools/Sample 等调用点改 `ResolveLive`；回归测试 `SmartTerminalToolResolveAfterReloadTests`。
- `AuditingLlmProxyPipeline` + `LlmProxyAudit` 异步本地；`ForgeChatClientAdapter` 注入 session/run；聊天录制 UI 筛 `Agent`。
- 助手页头「LLM 溯源」深链。

expected_files:
- ForgeSelf.Abstractions/IPluginServiceDirectory.cs
- ForgeSelf.Abstractions/LlmProxyAudit.cs
- ForgeSelf.Abstractions/PluginContextDiExtensions.cs
- ForgeSelf.Api.Tests/**
- ForgeSelf.Api/AppBuilder.cs
- ForgeSelf.Api/Entities/ChatEnums.cs
- ForgeSelf.Api/Services/AI/Proxy/**
- ForgeSelf.Api/Services/PluginServiceRegistry.cs
- ForgeSelf.Web/src/views/ChatRecordsView.vue
- Plugins/AIAgent/**
- Plugins/AIAgent.Tests/**
- Plugins/FileTools/FileToolsPlugin.cs
- Plugins/SamplePlugin/SamplePlugin.cs
- Plugins/SmartTerminal/Services/SshArgProtocolHandler.cs

## 验收对照

- AC1 未传 toolScope 时默认可见/允许工具含 `read_file`，且仍不含 `run_terminal_command` → 05
- AC2 `PAGE_TOOL_SCOPE` 与后端 `ExtraFileTools` 一致含 `read_file` → 05
- AC3 模拟挂载后 `CreateHostScope`/`ResolveLive` 命中 `PluginServiceRegistry` 当前子容器服务 → 05
- AC4 智能体管道调用带 `LlmProxyAudit` 上下文时录制为 `SessionSource.Agent`；页头可打开聊天录制深链 → 05

## 边界

- Allowed：上述文件与 pilot 工件；本地 `build-plugin-web AIAgent`（dist gitignore）。
- Forbidden：扩大默认 scope 到 `run_terminal_command`；`--no-verify`；停用户 `:51888` 生产实例。

## 风险

- L1：已有会话 `RunState.ToolScope` 仍为创建时快照，需新会话或新 PostMessage 才带上 `read_file`。全量 e2e 未本卡跑。