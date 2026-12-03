# 00 Repository Understanding — AgentHub 会话模型记录

> 阶段：Stage 0｜以下事实全部来自当前工作区真实文件（行号为本次读取值），不做常识推测。

## 技术栈与边界

- 插件后端：ASP.NET Core（.NET 10），`Plugins/AgentHub/`；测试工程 `ForgeSelf.Api.Tests/`（xUnit + FluentAssertions）。
- 插件前端：Vue 3 预编译产物（`Plugins/AgentHub/web/`），经宿主远程加载。
- 运行时：OAR RuntimeWorker（Node，JSON-RPC over stdio），入口 `Plugins/AgentHub/RuntimeWorker/dist/index.js`。
- ORM：NewLife.XCode；实体为生成件，列结构禁止手改。

## 模型数据流（现状）

1. 委派请求字段 `DelegationRequest.Model` → 运行时请求 `AgentRunRequest.Model`。
2. `OarTransport` 调 `session.open` 时传 `model: req.Model`（`Plugins/AgentHub/Services/OarTransport.cs:66`）。
3. 会话记录创建时 `model: req.Model`（`OarTransport.cs:93-104`）；用户未选模型时该列为空。
4. Worker `session.status` 返回折叠对象：`{status:{value,seq}, model:{value,seq}, usage:{value,seq}}`（`RuntimeWorker/src/handlers.ts:345-350`）。
   scripted 运行时模型为 `scripted-1`（`RuntimeWorker/src/registry.ts`）。
5. 会话 DTO 透出持久化值：`Model = e.Model`（`Plugins/AgentHub/Controllers/AgentHubSessionsController.cs:276`）。
6. 前端两个渲染点：会话列表 `AgentHubView.vue:1270`、任务详情标题 `AgentHubView.vue:1328`——`s.model || '模型未记录'`。

## 缺口

- 用户未显式选模型时，运行时的实际模型从未落库；Worker 会话在回合结束即 dispose，之后再无来源 ⇒ 详情永久显示「模型未记录」。
- OAR ACP 运行时（如 CodeBuddy，`modelViaConfigOption: true`）确实通过 configOptions / models.currentModelId / `_meta.model` 报告模型（`@botiverse/oar/dist/shared/acp/model.js`），因此该值本可取得。

## 测试基建事实

- 本机 VSTest testhost 在 `ProcessManager.OpenProcess` 抛 `Win32Exception(5)`（`.temp/model-red.log` 实测），`dotnet test` 0 用例执行。
- 现有替代：`.temp/xunitrunner/` 以 `Xunit.Runners.AssemblyRunner.WithoutAppDomain` 直接执行已构建 DLL，按命名空间/类过滤。
- `AgentHubSession.SessionKey` 列有 40 字符长度限制：测试前缀 + 32 位 GUID 不得超过 40。

## 约束

- 禁止提交/发布；禁止停启杀任何宿主；禁止改数据库实体列；禁止把编译当测试通过。
- dev-stack 运行中的后端是旧代码，重启被禁止 ⇒ 修复只能先以源码级测试取证。
