# Final Report（07）

## 交付
- 后端：`Plugins/AIAgent/Controllers/AgentFacadeController.cs` 新增 `POST /api/agent/sessions/{id}/project`；
  `Models/AgentFacadeModels.cs` 新增 SetSessionProjectRequest；`Services/IAgentFacadeService.cs`+`AgentFacadeService.cs`
  新增 SetSessionProject（TrySetProjectRoot 校验 → 会话 Context.Cwd/Title → 全局工作区同步 → Persist + workspace.updated）；
  project 面板 detail 增附 projects 清单（IProjectRegistry 接缝）。
- 前端：`Plugins/AIAgent/web/src/assistant/`——AgentWorkspace.vue 项目面板下拉（未绑定可选、已绑定锁定+提示、
  空清单引导文案）；session.logic.ts 新增 parseProjectOptions/projectBoundRoot 纯函数；useAgentSession.ts 新增 selectProject；
  AgentAssistant.vue 透传事件；assistant.css 选项两行样式。
- 测试：ForgeSelf.Api.Tests/Plugins/AIAgentTests/AgentFacadeProjectBindingTests.cs（3 用例）；
  Plugins/AIAgent/web/src/assistant/project.panel.test.ts（5 用例）。
- 文档：Plugins/AIAgent/docs/ui-design-brief.md §4.8。
- 附带：Plugins/AgentHub/plugin.json Version 1.0.11→1.0.12（对齐更新通道 2026-11-30 已发布包，零代码变更）；
  .agents/skills/e2e-testing/SKILL.md 去 BOM（内容零变化）。

## Validation
- 定向：AgentFacadeProjectBinding 过滤集 3/3（见 05 AC1–AC3）。
- 前端：Plugins/AIAgent/web vitest 26 文件 283 用例全绿（含新增 5 用例）。
- 构建：dotnet build 0 错误 / 614 存量警告；出树 build-plugin-web.ps1 AIAgent exit 0（index.js 114859 B / style.css 54626 B）。
- 门禁：style-tokens PASS（466/2501）、design-compliance PASS（a=170/209）、theme-tokens PASS（仓库根执行）、lint 0 error。
- 全量：`dotnet test ForgeSelf.slnx --nologo` 对表 scripts/test-baseline.txt —— 收口段（下方）为准。
- 冒烟：未跑（AIAgent 面板不在冒烟 9 用例内；以全量对表替代，06 风险 7 如实登记）。

## Review
- 06 自评 APPROVED；浏览器点击级走查未闭环（结构级+测试级证据），dev-stack 可用后补。
- AIAgent 版本号未随本卡 bump（1.10.3 不变），发布卡须补，否则本地目录更新源判同版不更新。

## 全量对表收口（2026-12-04）
- 干净 TEMP 轮全量：4214 用例（Api.Tests 4040 通过/174 失败）+ DbAdmin 1 红 + Sems.Tests 6 红。
- 基线对表（红名单集合 diff，scripts/test-baseline.txt v1）：baseline-hit 37 / non-baseline 138。
- 本卡新增测试全绿：AgentFacadeProjectBinding 3/3（不在任何失败清单）；AIAgent web vitest 283/283。
- **138 非基线红定性：环境性全量并行竞态红，与本卡无因果**（闭环证据：纯 HEAD stash→build→定向复验
  91/91 绿；恢复改动→重建→同组 94/94 绿，见 05 全量对表段）。按契约给出真实报错与归属，**不判本卡**、
  不入基线（基线只增不减需 review 同意）。
- TODO（承接）：① 全量并行下 XCode 绑定竞态类假红（no such table 形态）登记排障卡，归 XCodeTestFixture
  基建；② GitBranchServiceIntegrationTests 6 红=本机 git config Permission denied（环境）；③ e2e 基线段
  v0=Unknown 待 t_05fa6cdf。

## 遗留 / NOT-to-do
- 下拉改绑入口：需求明确不做，须新卡。
- AgentHub 1.0.12 的原始功能内容不在本仓 HEAD（他人 in-flight），本卡只对齐版本号，不虚构其变更说明。
