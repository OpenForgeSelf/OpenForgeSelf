# 会话标题自动生成（首条输入前 20 字）— AIAgent

新会话标题默认「新会话」。首条用户消息落库时截取可见正文前 20 个码点作为标题。自定义标题不覆盖。空输入保持「新会话」。

## 接线

- 权威：`Services/SessionTitleHelper.cs` 的 `Resolve`，由 `AgentFacadeService.PostMessage` 在写入首条 user 消息后调用，并随会话快照持久化。嵌入消息尾部的 `\n\n[宿主上下文] ` 会先摘掉。
- 即时反馈：`web/src/assistant/useAgentSession.ts` 的 `send()` 用 `resolveSessionTitleFallback` 更新页头与侧栏。重进页面以服务端标题为准。

## 规则

trim → 连续空白折叠为单空格 → 按码点取前 20 字 → 尾 trim。两端常量都是「新会话」（`SESSION_TITLE_DEFAULT` / `DefaultTitle`）。

旧聊天聚合 `MessageService.TakeTitle` 仍是另一条链路（UTF-16 截断并加省略号），不走本助手。
