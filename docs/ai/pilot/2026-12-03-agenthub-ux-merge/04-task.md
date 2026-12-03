---
feature: 032
risk: { level: L2, triggers: ["Plugins/AgentHub/web/src/AgentHubView.vue", "Plugins/AgentHub/web/src/AgentHubConversation.vue", "Plugins/AgentHub/web/src/friendlyStream.ts"], raised_by_agent: false }
expected_files:
  - Plugins/AgentHub/web/src/AgentHubView.vue
  - Plugins/AgentHub/web/src/AgentHubConversation.vue
  - Plugins/AgentHub/web/src/friendlyStream.ts
  - Plugins/AgentHub/web/src/friendlyStream.spec.ts
  - Plugins/AgentHub/web/src/AgentHubAgentCard.vue
  - Plugins/AgentHub/web/src/AgentHubAgentForm.vue
  - Plugins/AgentHub/web/src/AgentHubEventStream.vue
  - Plugins/AgentHub/web/src/RuntimeBrandIcon.vue
  - Plugins/AgentHub/web/src/http.ts
  - Plugins/AgentHub/web/src/runtimeBrand.spec.ts
  - Plugins/AgentHub/web/src/runtimeBrand.ts
  - Plugins/AgentHub/web/src/runtimePresent.spec.ts
  - Plugins/AgentHub/web/src/runtimePresent.ts
  - Plugins/AgentHub/web/package.json
  - Plugins/AgentHub/web/pnpm-lock.yaml
  - Plugins/AgentHub/web/vite.config.ts
  - ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts
rollback: 还原 AgentHubView.vue、删除新增两文件与其 spec，重跑 pnpm run build
---

# 04 Task

## Allowed

- 修改 `Plugins/AgentHub/web/src/` 下的视图、组件与工具模块
- 修改 AgentHub 文档与 pilot 工件
- 运行 `pnpm run build` / `pnpm run test`（插件 web 目录）
- 通过已运行的 dev-stack 页面做只读/安全交互走查

## Forbidden

- 提交、打 tag、发布
- 停/启/杀任何宿主进程（含 :51888、dev-stack）
- 改后端接口、数据库实体与列
- 把编译通过当作测试通过

## 验证命令

```bash
cd Plugins/AgentHub/web
pnpm run build
pnpm run test
```

浏览器：`http://localhost:7399/agent-hub?id=11`（token 已注入），实点任务台、未关联会话、原始事件折叠、亮/暗、窄屏。
