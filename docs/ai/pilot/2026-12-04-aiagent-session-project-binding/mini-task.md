# Mini-Task：AIAgent 会话级项目绑定（右侧「项目」面板下拉）

- **卡**：无看板卡；源自用户 2026-12-04 直接指令「把当前工作区的修改验证后提交」（改动已在工作区，本卡补工件链 + 补验证后提交）
- **授权**：用户 2026-12-04 提交指令（原话如上）
- **Interaction Design**：有界面交互——智能体页右侧「项目」面板：未绑定会话显示下拉（el-select，filterable，选项=项目名+根路径两行，来自后端 project 面板 detail.projects）；选择即绑定（POST /api/agent/sessions/{id}/project）；已绑定 → 下拉 disabled + 常驻提示「已选择项目，本会话不可再改」；清单空 →「暂无项目，请先在项目中登记目录」；绑定成功刷新面板显示 name/cwd。

## 背景

AIAgent 会话此前无项目目录绑定入口（执行时 Cwd 靠全局工作区兜底），多项目用户无法为单个会话指定工作目录。
本卡把「选项目」做成会话级动作：新会话可选，已选锁定（不提供改绑入口）。

## 改动

- 后端：`AgentFacadeController` 新增 `POST /sessions/{id}/project`（root 必填校验）；`AgentFacadeModels` 新增 `SetSessionProjectRequest`；`IAgentFacadeService`/`AgentFacadeService` 新增 `SetSessionProject`（目录校验复用 IProjectWorkspaceService.TrySetProjectRoot → 写会话 Context.Cwd/Title → 同步全局工作区 → Persist + workspace.updated 事件）；project 面板 detail 附带 `projects`（经 IProjectRegistry 接缝取清单）。
- 前端：`AgentWorkspace.vue` project 面板下拉（ElSelect/ElOption，绑定后锁定）；`session.logic.ts` 新增纯函数 `parseProjectOptions`（camel/Pascal 兼容、过滤空 root）/`projectBoundRoot`；`useAgentSession.ts` 新增 `selectProject`（成功后刷新面板）；`AgentAssistant.vue` 透传 `select-project`；`assistant.css` 选项两行样式。
- 测试：`ForgeSelf.Api.Tests/Plugins/AIAgentTests/AgentFacadeProjectBindingTests.cs`（绑定写入/无效目录保旧/面板带清单）；`Plugins/AIAgent/web/src/assistant/project.panel.test.ts`（解析纯函数 5 用例）。
- 文档：`Plugins/AIAgent/docs/ui-design-brief.md` §4.8 项目面板交互与五态。
- 附带（非本功能，单独成行）：`.agents/skills/e2e-testing/SKILL.md` 去 UTF-8 BOM（1 字节，无内容变化）；`Plugins/AgentHub/plugin.json` 1.0.11→1.0.12（版本对齐：更新通道 2026-11-30 已发 1.0.12 包 `Agent中枢插件-1.0.12.2611302103.zip`，shared-deps 卡 06「避让核对」记为他人 in-flight 改动，此处补齐仓库内版本号）。

## 验收对照

- AC1 有效目录绑定成功：会话 Context.Cwd 写入 + 全局工作区同步 + 持久化 → 后端测试 3/3 绿（AgentFacadeProjectBindingTests）；见 05
- AC2 无效/不存在目录：返回可读 error，不覆盖既有绑定 → SetSessionProject_InvalidDir_ReturnsError_KeepsPreviousBinding；见 05
- AC3 项目面板 detail 带项目清单 + 已绑定 context → ProjectPanel_ReturnsProjectList_AndBoundContext；见 05
- AC4 前端解析/锁定纯函数正确（camel/Pascal 兼容、空 root 过滤、未绑定空串） → vitest project.panel.test.ts 5/5；见 05
- AC5 插件前端可构建（出树 build-plugin-web.ps1），无设计门禁新增违规 → build 产物 + style-token/design-compliance/theme-token 三关 PASS；见 05
- AC6 无编译/类型/lint 错误，全量测试对基线无新增红 → dotnet build 0 错误；lint 0 error / 28 warning（存量）；全量对表 scripts/test-baseline.txt；见 05
- AC7 AgentHub 1.0.12 版本对齐不携带代码变更 → diff 仅 Version 行；见 05

## Allowed / Forbidden

- Allowed：上述 12 文件 + 2 新测试 + 本工件链；AIAgent plugin.json 版本号 bump（本功能入库随附）。
- Forbidden：改宿主 ForgeSelf.Web/src；改其他插件；提供改绑入口（已选锁定是需求，不做解锁）；删除或跳过既有测试求绿。
