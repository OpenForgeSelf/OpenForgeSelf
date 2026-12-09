# Evidence — 智能体主视图切新版 + 审批内联 + 迁移

## Verified（实测来源：本机命令直跑，exit code + 输出正文）

- AC1 验证（2026-12-08/09）：
  - plugin.json `frontend.views[0]` = AgentAssistantPage；出树构建 dist 含 AgentAssistantPage/thinking.delta。
  - dev-stack 隔离实例（7301/7399）实机打开 `/ai-agent`，Playwright 截图确认新版助手完整渲染（会话列表/线程/composer/右侧面板），无报错、无旧三栏（ForgeSelf.Web/.temp/walkthrough-aiagent2.png）。
- AC2 验证（2026-12-09）：
  - e2e 第 4 条用例「审批内联：mock 工具调用触发审批卡，批准后执行收尾」绿：mock write_file（默认挂载 + HighRiskToolPolicy 硬名单）→ SSE approval.required → 线程内联审批卡（risk=high + 工具摘要）→ 批准 → 卡翻「已批准」→ 运行收尾正文。
- AC3 验证：单测覆盖工具状态标记与 thinking/长回复纯函数；e2e 快照实证工具块渲染。
- AC4 验证：session.logic.test.ts thinking.delta/completed 聚合 + isLongReply/replyPreview 折叠用例绿。
- AC5 验证（2026-12-09 全部复跑）：
  - 插件 vitest：311/311 绿（含新增 8 条）
  - `pnpm run check:features`：25 项绿，0 孤儿
  - `pnpm -C ForgeSelf.Web lint`：0 error / 32 warning（32 条为存量 any/格式类 warning，归属另卡）
  - `pnpm exec playwright test e2e/ai-agent.spec.ts`：4/4 绿

## Derived（推断，未经独立实测）

- thinking 折叠条实机视觉效果未验——后端 TurnFrame 无思考帧，mock 亦不产生 thinking.delta，仅单测验证事件契约（后端补帧后零前端改动生效）。
- 带 thinking 帧的真实模型任务未跑（dev-stack 默认 mock）。
