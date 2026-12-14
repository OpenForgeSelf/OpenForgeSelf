# Mini-Task：智能体工作区目录页直接点选项目

- **诉求来源**：用户（2026-12-14）：智能体插件面板的项目选择应在「打开面板」目录页直接可选，不必再点进「项目」子面板。
- **Interaction Design**：在目录列表「项目」行下嵌入登记项目清单；点一行即绑定会话工作目录；已绑定仍锁定不可改；计划/记忆等其它入口仍进入子面板。

## 范围

- `ProjectPickList.vue`（新）+ `project.pick.test.ts`（新）
- `AgentWorkspace.vue`：目录页内嵌项目行；子面板复用同一组件
- `useAgentSession.ts`：`projectPickerDetail` 与 `workspaceDetail` 解耦；`loadProjectPicker` / `refreshCatalog`；选项目后留在当前面板
- `AgentAssistant.vue`：挂载时预拉清单
- `assistant.css`：`.aa-project-pick` 等样式
- `Plugins/AIAgent/plugin.json` 1.10.9→1.10.10

## 验收

- AC1 打开「全部面板」目录即可看到项目列表并点选绑定 → 05
- AC2 点选不跳进 project 子页；目录「项目」状态文案刷新 → 05
- AC3 已绑定锁定、单测 3 例 + project.panel 14 例仍绿 → 05
- AC4 `build-plugin-web.ps1 -Plugin AIAgent` 绿 → 05