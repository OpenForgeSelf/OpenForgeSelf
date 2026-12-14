# Mini-Task：智能体会话首条输入自动写成标题（前 20 码点）

- **诉求来源**：工作区在途 sessionTitle 批（SessionTitleHelper / sessionTitle.ts）已写好规则但未接线；新版助手页侧栏与页头在首条消息后仍显示「新会话」。
- **Interaction Design**：纯行为增强。新会话默认「新会话」；用户发送首条可见正文后，页头与侧栏即时显示截断标题（最多 20 码点，空白折叠）；重进页面以服务端持久化标题为准。已自定义标题不被覆盖；嵌入宿主上下文附注不进标题。

## 背景与目标

`/api/agent` 会话实体有 `Title` 字段且创建时默认为「新会话」，但 `PostMessage` 从未根据首条 user 消息改写标题；前端 `useAgentSession.send` 也未更新 `title` / 侧栏列表。目标：前后端规则一致（与 `sessionTitle.ts` / `SessionTitleHelper` 对齐），首条落库 + 即时 UI 反馈。

## 范围与改动

- `Plugins/AIAgent/Services/SessionTitleHelper.cs`（新）：`TryDerive` / `Resolve`
- `Plugins/AIAgent/Services/AgentFacadeService.cs`：`PostMessage` 写入首条 user 后 `ApplyFirstInputTitle`（摘掉 `\n\n[宿主上下文] `）
- `Plugins/AIAgent/web/src/sessionTitle.ts` + `sessionTitle.test.ts`（新）
- `Plugins/AIAgent/web/src/assistant/useAgentSession.ts`：`send` 乐观更新标题，发送失败回滚
- 测试：`SessionTitleHelperTests`、`AgentFacadeTests` 持久化读回；vitest 18 例
- AgentHub：同名纯函数 + 说明（`AgentHubSession` 无标题列，不接线）
- 版本：plugin.json 1.10.8→1.10.9，web package.json 1.4.5→1.4.6

## 验收对照

- AC1 占位标题「新会话」时首条输入 → 标题为前 20 码点（中文/emoji 各 1，无截半）→ 05
- AC2 空白/换行折叠为单空格；纯空白输入保持「新会话」→ 05
- AC3 已自定义标题不被首条输入覆盖；第二条消息不改写 → 05
- AC4 嵌入消息尾部宿主上下文附注不进标题 → 05
- AC5 跨实例（store）读回标题一致 → 05
- AC6 隔离 dev-stack 真浏览器：发送后页头/侧栏更新，重开会话标题仍在 → 05

## 边界

- Allowed：上述 AIAgent 后端/助手前端 + AgentHub 纯函数与文档；版本 bump；插件 dist 本地构建（gitignore，不入库）。
- Forbidden：改旧聊天 `MessageService.TakeTitle` 链路；AgentHub 实体加列；`--no-verify`；停用户运行中宿主。

## 风险

- L1：乐观更新与后端不一致时发送失败已回滚标题。旧经典视图 / 旧三栏列表未接线（本卡仅新版 `AgentAssistant` 路径）。