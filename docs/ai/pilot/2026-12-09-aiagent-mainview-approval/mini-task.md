# Mini Task — 智能体主视图切新版助手 + 审批内联 + 旧功能迁移

> Task ID：2026-12-09-aiagent-mainview-approval｜轻量形态｜risk: L1（插件清单主视图变更，旧版经深链保留）

## Intent

用户三诉求同根：① 智能体插件 `/ai-agent` 主视图仍是旧三栏 AiAgentView（新版助手只挂智能终端侧栏），应与智能终端同款；② 审批要去别的页面批，应在助手页线程内直接展示；③ 旧版现成功能（工具调用块、审批、长回复折叠、思考折叠）应迁移到新版助手而非重做。

## Spec

- 主视图：plugin.json `frontend.views[0]` AiAgentView → AgentAssistantPage（v1.10.7）；index.ts 导出对齐；旧三栏经 `?view=classic` 深链保留（归档/管理能力兜底，退役另批）。
- 审批内联：`useAgentSession.openSession` 增加 pending 审批拉取（与 openToolApprovals 共用 `pullPendingApprovals` → `applyPendingApprovalCards` 纯函数），打开会话即在本会话线程内渲染审批卡；后端链路不变（Suspended Publish approval.required + decide 后自动续跑）。
- 线程升级：工具调用块带状态标记/参数结果展开/失败态；助手长回复超 24 行或 1200 字符默认折叠可展开；thinking.delta/completed 事件前端预留渲染（后端 TurnFrame 无思考帧，数据源待后端另卡补）。
- 宿主 SSOT 对齐：features.ts signals.views → AgentAssistantPage；settings 功能 controllers 补 GitHubAccount/Secrets（孤儿清零）；check-features.mjs deny 补 OpenAIResponsesStreamEvents/RouteMissingView（基础设施）。
- e2e 对齐：`e2e/ai-agent.spec.ts` 3 条基础用例切新视图选择器（.aa-main / 新 composer placeholder / `POST /api/agent/sessions/{id}/messages` 202 异步受理），新增第 4 条审批内联全链路用例。

## Interaction Design

- 助手页布局不变（会话列表 + 线程 + composer + 右侧面板）；新增形态：线程内审批卡（标题「需要确认后再执行」+ 风险等级 + 工具摘要 + 批准/拒绝按钮）、工具行状态图标（◐运行/✓完成/✕失败，可展开参数与结果）、长回复折叠（展开/收起按钮）、思考折叠条（预留）。
- 审批决定在卡内完成，不再跳转其它页面；决定后卡片收敛为「已批准/已拒绝」。

## Plan / Allowed

- Allowed：Plugins/AIAgent（plugin.json、web/src/assistant/*、web/src/index.ts）、ForgeSelf.Web（features.ts、check-features.mjs、e2e/ai-agent.spec.ts）。config/mock-llm.json 走查规则与 .agents/skills/mock-model 均已 gitignore 不入库。
- Forbidden：不动后端 C#；不动 agent-core 旧组件；不动 plugin.json 冻结字段（Id/EntryAssembly/EntryType/Permissions/frontend.entry）；不动其它插件。

## Task

1. plugin.json 主视图 + 版本 + Description 追加 v1.10.7。
2. assistant 前端：审批内联 + 工具块 + 折叠 + thinking 预留（session.logic 纯函数优先，便于单测）。
3. 宿主 SSOT 与 deny 集合对齐；e2e 用例对齐 + 新增审批全链路用例。
4. 验证：插件 vitest、宿主 check:features、lint、e2e 4/4、实机截图。

## 验收标准

- AC1：`/ai-agent` 打开即新版助手（AgentAssistantPage），旧三栏 `?view=classic` 仍可达。
- AC2：运行中会话出现工具审批时，打开该会话线程内直接可见审批卡并可就地批准，无需跳页。
- AC3：工具调用条目展示状态图标、可展开参数/结果、失败有失败态样式。
- AC4：助手长回复默认折叠、可展开；thinking 事件到达时渲染折叠条（契约预留）。
- AC5：`check:features` 0 孤儿；`pnpm -C ForgeSelf.Web lint` 0 error；插件 vitest 全绿；e2e ai-agent 4/4 绿。
