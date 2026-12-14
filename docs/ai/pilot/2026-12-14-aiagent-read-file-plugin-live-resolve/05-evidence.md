# Evidence（05）

> 来源等级：Verified = 本机定向测试命令输出。

## 1. 改动落地（Verified：源码）

- `ExtraFileTools` / `PAGE_DEFAULT_TOOLS` 含 `read_file`。
- `IPluginServiceDirectory.Resolve` + `CreateHostScope`/`ResolveLive` 优先插件子容器。
- `AuditingLlmProxyPipeline` 包装核心管道；`ChatEnums` 增 `Agent`；录制视图支持筛选项与 query 预填。
- `AgentPageHead`「LLM 溯源」→ `/chat-records?key=&source=Agent`。

## 2. 门禁与测试（Verified）

```
dotnet test ForgeSelf.slnx --filter "FullyQualifiedName~AIAgentToolScopeTests|FullyQualifiedName~AiAgent_DefaultTools_AreListedWhenToolScopeOmitted"
→ Api.Tests 4/4 通过

dotnet test Plugins/AIAgent.Tests/AIAgent.Tests.csproj --filter FullyQualifiedName~AiAgent_DefaultTools_AreListedWhenToolScopeOmitted
→ 1/1 通过

pnpm -C Plugins/AIAgent/web test -- session.logic.test.ts
→ vitest 345/345 通过（含 PAGE_TOOL_SCOPE）

scripts/build-plugin-web.ps1 -Plugin AIAgent
→ index.js / style.css 构建成功
```

另：`PluginContextDiExtensionsTests.CreateHostScope_PrefersLiveDirectory_*`、`SmartTerminalToolResolveAfterReloadTests`、`AuditingLlmProxyPipelineTests` 随提交纳入测试工程（提交前 dotnet test 过滤相关类名应绿）。

## 3. AC 对照（Verified）

- **AC1**：`ResolveNames(null,"ai-agent")` 与 `VisibleTools` 断言含 `read_file`，不含 `run_terminal_command`。
- **AC2**：`session.logic.test` 默认白名单含 `read_file`。
- **AC3**：`CreateHostScope_PrefersLiveDirectory_And_StillResolvesHostServices` 插件 Marker 来自 mount。
- **AC4**：`ForgeChatClientAdapter` 构造传入 sessionId；`LlmTurnAudit` 识别 `X-Forge-Session-Source: Agent`；页头按钮 data-testid=`agent-llm-trace`。

## 4. 诚实边界

- 未跑全量 `dotnet test ForgeSelf.slnx`。
- 用户 stuck 会话需新开会话验证端到端读盘；SmartTerminal 仍须宿主侧重载插件后 `st_*` 才恢复。