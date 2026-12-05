---
feature: none
task_kind: fix
risk:
  level: L2
gate2: { mode: user, at: 2026-12-05, decision: "用户指令「提交，然后合并到main」即放行" }
gate3: { mode: agent, at: 2026-12-05 }
expected_files:
  - ForgeSelf.Api/Services/HostProjectRegistry.cs
  - Plugins/AIAgent/Services/AgentFacadeService.cs
  - Plugins/AIAgent/web/src/AiAgentView.vue
  - Plugins/AIAgent/web/src/assistant/AgentWorkspace.vue
  - Plugins/AIAgent/web/src/assistant/useAgentSession.ts
  - Plugins/AgentHub/AgentHubPlugin.cs
  - Plugins/AgentHub/Services/DelegationRuntime.cs
  - Plugins/AgentHub/web/src/AgentHubView.vue
  - Plugins/AgentHub/web/src/http.ts
  - ForgeSelf.Api.Tests/Plugins/AIAgentTests/AgentFacadeProjectBindingTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubDelegationRuntimeTests.cs
  - docs/ai/pilot/2026-12-05-plugin-project-registry-align/
rollback: "git revert <commit>（功能改动自成一批，可整体回退；不影响其他批次）"
writeback: { feature_doc: none, reason: "插件项目概念对齐宿主，事实真源已在 AGENTS.md §2 分层规则与 IProjectRegistry 接缝定义，无新增架构事实需回写" }
---

# Mini-Task：插件项目概念对齐宿主共享清单（AIAgent / AgentHub 接入 IProjectRegistry）

- **卡**：无看板卡；源自用户 2026-12-05 直接指令链「你分析下为什么智能体插件的项目下拉返回空……sems插件的项目，跟宿主定义的项目的概念要一致，不一致的整合一下，开新的分支处理这个问题」→「AgentHub插件看看需要改码，需要的话一起改」→「提交，然后合并到main」
- **授权**：用户 2026-12-05 指令链（原话如上）
- **分支**：fix/agent-project-registry-align（自 main 拉出，本批即该分支全部内容）
- **形态**：轻量工件链（mini-task.md + 05/06/07）

## Interaction Design

有界面交互（随码变更、已走查级验证）：
- AIAgent 智能体页右侧「项目」面板：项目下拉选项 = sems 共享清单（/api/projects）与插件自有清单合并；清单加载失败显示「项目清单加载失败，请重试」，与「暂无项目，请先在项目中登记目录」（真空态）区分。
- AgentHub 委派表单「工作目录」输入框：datalist 联想共享项目（option value=root，label=项目名），旁注「可从已登记项目（sems / 智能体同清单）中选择，也可手填其他目录」；保留手填任意目录能力，无强制选择。

## 背景

sems 项目清单（IProjectRegistry，宿主 HostProjectRegistry 实现）是项目概念唯一真源，但两个插件各自为政：
- AIAgent：会话可绑定项目（2026-12-04 卡），但①下拉只读插件自有 workspace 清单、sems 登记的项目看不到；②绑定未登记目录不回流 sems。
- AgentHub：委派任务的 Cwd 完全不接 IProjectRegistry——实际执行过的目录 sems 永远看不到；前端委派表单只能手填路径。

## 变更清单

| 文件 | 变更 |
|---|---|
| ForgeSelf.Api/Services/HostProjectRegistry.cs | Register 归一匹配（去尾分隔符+大小写不敏感，实测 MindHub 双档根因）；Root 形态不一致时校正 |
| Plugins/AIAgent/Services/AgentFacadeService.cs | SetSessionProject 绑定成功后回流登记 IProjectRegistry（来源 ai-agent） |
| Plugins/AIAgent/web/src/AiAgentView.vue | loadKnownRegistryProjects() 拉取 /api/projects 合并进项目下拉候选 |
| Plugins/AIAgent/web/src/assistant/AgentWorkspace.vue | no-data-text 区分加载失败与真空态 |
| Plugins/AIAgent/web/src/assistant/useAgentSession.ts | normalizePanel 置 projectsLoadFailed=false；project 面板 catch 置失败标记 |
| Plugins/AgentHub/Services/DelegationRuntime.cs | CreateAsync 入队后 RegisterProjectBackflow(cwd)（来源 agent-hub，软依赖可选、失败只告警不阻断委派） |
| Plugins/AgentHub/AgentHubPlugin.cs | DelegationRuntime DI 工厂注入 IProjectRegistry（可空） |
| Plugins/AgentHub/web/src/http.ts | listSharedProjects()（适配 sems 非标准信封 {success,total,projects}） |
| Plugins/AgentHub/web/src/AgentHubView.vue | sharedProjects 加载 + datalist 联想 |
| ForgeSelf.Api.Tests/Plugins/AIAgentTests/AgentFacadeProjectBindingTests.cs | +SetSessionProject_RegistersUntrackedProject_IntoSharedRegistry |
| ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubDelegationRuntimeTests.cs | +入队时_工作目录回流登记宿主项目清单、+无工作目录_不触发项目回流（FakeProjectRegistry） |

## 验收标准

1. AIAgent 项目下拉可见 sems 登记的项目；绑定未登记目录后 sems 面板可见该目录（来源 ai-agent）。
2. AgentHub 委派任务入队后，实际 Cwd 出现在 sems 项目清单（来源 agent-hub）；无 cwd 不触发。
3. 新增守卫测试 3 条全绿；既有绑定测试不回归。
4. dotnet build 0 错误；lint 0 error；两插件前端出树构建成功。
5. AgentHubDelegationRuntimeTests 4 条存量红经 stash 对表判责非本批引入（IDENTICAL-FAIL-SET），已记 TODO.md。

## Forbidden

- 不改 sems 项目清单结构（唯一真源语义不变）；不动 HostProjectRegistry 既有调用方行为（归一匹配是收敛双档，不是破坏性变更）；
- 登记失败不阻断插件主流程（回流是辅助视图）；
- 不提交 .gitignore 预存改动（memory/ 与 pnpm-lock.yaml 两行非本批所改，用户另有安排）。
