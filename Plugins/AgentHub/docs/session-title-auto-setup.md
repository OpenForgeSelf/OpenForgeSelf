# 会话标题纯函数 — AgentHub（未接入会话列表）

`Services/SessionTitleHelper.cs` 与 `web/src/sessionTitle.ts` 的规则与 AIAgent 相同：占位标题「新会话」时，用首条输入前 20 个码点派生；自定义标题不覆盖。

不接入生产路径。`AgentHubSession` 没有标题列；任务台里会话行显示的是 Agent 显示名，任务标题已经由 `taskTitle(prompt)` 从委派内容截取。给会话加标题列要先改 `Data/Model.xml` 再生成实体，本次不做。
