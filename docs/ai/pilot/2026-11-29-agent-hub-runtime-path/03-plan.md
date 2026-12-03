# 03 Plan

## Files To Change
- `Plugins/AgentHub/web/src/runtimePresent.ts` / `.spec.ts`：安装结构、状态文案、可读载荷、提示词摘要、乱码检测。
- `Plugins/AgentHub/web/src/AgentHubView.vue`：加载守卫、模型显式选择、委派 model、卡片/任务/会话/弹窗。
- `Plugins/AgentHub/web/src/AgentHubEventStream.vue`：可读时间线与原文展开。
- `Plugins/AgentHub/web/src/AgentHubAgentForm.vue`：固定操作区。
- `Plugins/AgentHub/web/src/runtimeBrand.ts` / `.spec.ts` / `assets/brands/antigravity.svg`：浅色清晰品牌图标。
- `Plugins/AgentHub/web/src/http.ts`：委派 model 契约。
- `Plugins/AgentHub/Services/DelegationRuntime.cs`：请求 model、会话模型解析、JSON 安全截断。
- `Plugins/AgentHub/Models/AgentEvent.cs`：运行请求 model。
- `Plugins/AgentHub/Services/OarTransport.cs`：model 贯通、OAR kind 归一化、可读文本。
- `Plugins/AgentHub/Services/AgentHubRuntimeProvider.cs`：公共 model 映射、关闭态守卫、同 RuntimeId 记录。
- `Plugins/AgentHub/Controllers/AgentHubSessionsController.cs`：关闭态端点守卫。
- `ForgeSelf.Api.Tests/Plugins/AgentHub/*`：后端回归测试。
- `Plugins/AgentHub/docs/ui-design-brief.md`、`docs/02-features/032-agent-hub.md`、`docs/feature-map/agent-hub.md`：同一真源同步。

## Implementation Steps
1. 写并运行失败测试：模型贯通、事件类型、JSON 截断、安装文案、图标、关闭态。
2. 后端最小修复：模型请求链、OAR 事件归一化、会话关闭态、JSON 截断。
3. 前端最小修复：13 项交互、可读投影、model 提交、加载竞态。
4. 同类扫查 AgentHub 内相同签名，补类级守卫。
5. 运行插件构建、Vitest、后端相关测试、宿主前端 check/test/design:check、AgentHub 冒烟。
6. 现有开发栈浏览器走查，含未点名已安装 Agent；截图读图，亮暗双态。
7. 同步真源、问题类归档、05/06/07 和合规报告。

## Test Plan
- Vitest：安装 preview/outcome、状态文案、可读载荷、摘要/乱码、品牌颜色、模型选择纯函数。
- xUnit：model 传入 fake transport 并持久化；OAR 映射；长 JSON 截断可解析；Closed/Interrupted 控制拒绝。
- Playwright：仅既有 AgentHub 一条冒烟，不铺全流程；浏览器人工走查覆盖验收矩阵。

## Build / Unit / Integration / E2E / Other Checks
- `Plugins/AgentHub/web`：`pnpm run build`、`pnpm run test`。
- `ForgeSelf.Api.Tests`：相关 AgentHub/OAR 过滤集；宿主后端构建若被锁定则记录实际错误，不覆盖运行产物。
- `ForgeSelf.Web`：`pnpm run check`、`pnpm run test`、`pnpm run design:check`。
- `ForgeSelf.Web`：AgentHub 定向冒烟。
- `node scripts/check-agent-trust.cjs`、`pwsh scripts/check-problem-classes.ps1`。

## Plan 偏差记录
- 不新增 DelegationTask.Model 列；任务运行模型从请求或既有 SessionKey 对应会话解析，并持久化到会话。
- 不修改 Worker resume 协议；当前 UI 每次委派新建会话，续接输入使用会话已保存模型。
