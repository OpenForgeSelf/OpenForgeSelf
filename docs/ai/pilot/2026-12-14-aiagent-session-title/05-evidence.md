# Evidence（05）

> 来源等级：Verified 项为本机实跑命令与隔离 dev-stack 真浏览器核对。

## 1. 改动落地（Verified：git diff / 源码）

- `SessionTitleHelper.Resolve` + `AgentFacadeService.ApplyFirstInputTitle` 于 `PostMessage` 首条 user 后执行并 `Persist`。
- `useAgentSession.send`：`resolveSessionTitleFallback` 更新 `title` 与 `sessions` 列表；`catch` 回滚。
- AgentHub：`SessionTitleHelper` + `sessionTitle.ts` 规则对齐，文档声明无标题列未接线。

## 2. 门禁与测试（Verified）

```
dotnet test Plugins/AIAgent.Tests/AIAgent.Tests.csproj --filter SessionTitleHelper|PostMessage_首条输入
→ 3/3 通过

dotnet test ForgeSelf.Api.Tests --filter AgentHub.SessionTitleHelperTests
→ 1/1 通过

pnpm -C ForgeSelf.Web exec vitest run ../Plugins/AIAgent/web/src/sessionTitle.test.ts ../Plugins/AgentHub/web/src/sessionTitle.test.ts
→ 18/18 通过

scripts/build-plugin-web.ps1 -Plugin AIAgent
→ index.js 395773B / style.css 120136B 绿
```

## 3. AC 对照（Verified）

- **AC1**：单测长文本 25 字 → 标题 20 码点；emoji 25 → 20 整体。
- **AC2**：`TryDerive('  你好，\n\n  世界\t！ ')` → `你好， 世界 ！`；空白 → null。
- **AC3**：`Resolve('我的重构讨论', …)` → null；第二条 `PostMessage` 后标题不变。
- **AC4**：附注 `\n\n[宿主上下文] …` 摘掉后标题为「你好」。
- **AC5**：`MemoryStore` 第二 `AgentFacadeService` 实例 `GetSession` 标题一致。
- **AC6**：dev-stack `7399` 发送「核对会话标题会截取用户输入的前二十个字哈哈」→ 页头/侧栏「核对会话标题会截取用户输入的前二十个字哈」；点击该会话重开页头一致。

## 4. 诚实边界

- 未跑全量 `dotnet test ForgeSelf.slnx` / 插件 e2e 冒烟。
- 旧 `MessageService.TakeTitle`（UTF-16+省略号）未统一，属另一入口。