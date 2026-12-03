# AI-Native Pilot Result（最终汇报）

> 任务结束强制格式｜载体：markdown 正文直发群消息（规范 §5；仅超单消息上限或用户明确要求时用附件，且附正文摘要）
> 状态只报事实，禁止模糊表述（对齐 AGENTS.md §10.4/§10.5）。

## 1. Repository Understanding

已确认 AgentHub 是带独立 Vue 前端与 .NET 后端的插件；产品“已安装”要求 `available + executable`，bundled 只显示“随插件内置”。探测、模型、委派、任务、事件和会话必须共用同一 RuntimeId。当前开发栈仍加载旧后端；隔离构建不会改变已加载实例。CodeGraph 未初始化，未擅自建索引。

## 2. Selected Task

修复 AgentHub 本机 Agent 单一路径、可读回复、模型入会话、事件安全与终态结算，同步真源文档并完成真实浏览器复验。

**当前状态：BLOCKED。** 源码与前端门禁已有结果，但新增后端测试未执行、唯一真实冒烟未通过、新后端未在当前实例激活，不能宣称任务完成。

## 3. Changed Files

- 插件后端：`Plugins/AgentHub/Controllers/{AgentHubSessionsController.cs,AgentHubTasksController.cs}`、`Models/AgentEvent.cs`、`Services/{AgentJsonPayloadTruncation.cs,AgentHubRuntimeProvider.cs,AgentRegistry.cs,AgentRuntimeEventStore.cs,AgentSessionManager.cs,DelegationRuntime.cs,OarTransport.cs,OarWorkerClient.cs}`。
- 插件前端：`Plugins/AgentHub/web/src/{AgentHubAgentCard.vue,AgentHubAgentForm.vue,AgentHubEventStream.vue,AgentHubView.vue,RuntimeBrandIcon.vue,http.ts,runtimeBrand.ts,runtimeBrand.spec.ts,runtimePresent.ts,runtimePresent.spec.ts}`。
- Worker：`Plugins/AgentHub/RuntimeWorker/{package.json,tsconfig.json,src/handlers.ts,src/stdio.ts,src/stdio.test.ts}`。
- 后端测试：`ForgeSelf.Api.Tests/Plugins/AgentHub/{AgentHubDelegationRuntimeTests.cs,AgentHubRegistryTests.cs,AgentHubRuntimeEventStoreTests.cs,AgentHubRuntimeProviderTests.cs,AgentHubTransportRoutingTests.cs,OarTransportTurnSettleTests.cs}`。
- 浏览器测试：`ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts`、`ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`。
- 真源与归档：`Plugins/AgentHub/docs/ui-design-brief.md`、`docs/02-features/032-agent-hub.md`、`docs/feature-map/agent-hub.md`、`docs/04-standards/packaging-upgrade-backup.md`、PC-053 与 case 文件及三处索引。
- 工件与队列：`docs/ai/pilot/2026-11-29-agent-hub-runtime-path/00-07`、`TODO.md`、当天工作日记。
- `ForgeSelf.Web/components.d.ts` 出现在工作树状态中，但 `git diff --` 无内容差异，只有换行提示；无业务语义改动（Verified）。

## 4. Validation

### Build

- AgentHub 隔离后端构建：PASS，762 warnings / 0 errors（Verified；`.temp/agenthub-backend-final-build.log`）。只证明编译，不证明测试或当前实例已加载。
- AgentHub 前端显式 Vite 构建：PASS，35 modules（Verified；`.temp/agenthub-review-web-build.log`）。
- Worker TypeScript 构建：PASS，16 个 TSFILE 产物（Verified；`.temp/agenthub-final-worker-build.log`）。

### Unit Test

- AgentHub Vitest：PASS，3 files / 32 tests（Verified）。
- 宿主 Vitest：PASS，133 files / 1330 tests（Verified）。
- Worker 原生 Node 测试：PASS，3/3（Verified）。
- 宿主 `pnpm run check`：PASS，0 error / 178 warnings；组件规范 PASS（Verified）。
- `design:check`：PASS，无新增设计违反（Verified）。
- 最终机械守卫：agent-trust PASS；53 个 PC PASS；缺陷 07 三节 PASS；Pilot 00-07/头部/AC/Interaction PASS；CRLF 兼容 diff 检查无空白错误（均 Verified）。
- 后端 xUnit：FAIL / 0 用例执行。`dotnet test`、`dotnet vstest`、手工 testhost 均在 `OpenProcess / Win32Exception(5)` 中止；新增后端行为结论为 Unknown，不以编译代替测试。

### E2E

- 唯一真实隔离冒烟：FAIL。真实 `session.open` 后 Grok 返回 `FS_PERMISSION_DENIED / os error 5`；SessionKey、Session.Model、成功退出码和唯一 marker 强断言未放宽。最新严格断言版本未再执行成功。
- 现有开发栈浏览器主路径：已实际点击模型、安装、登记弹窗、委派、任务台和会话，并包含用户未点名的 Claude Code。CodeBuddy 曾真实成功；Claude/Grok 真实执行失败，但旧后端显示并持久化为成功。该证据属于旧后端运行态，不是新后端验收。
- 截图：工具内联浅/暗截图已实际读取；仓库持久截图文件缺失，不能声称已存档。

## 5. Evidence

完整证据、AC01…AC17、P-01…P-24、真实浏览器观察、构建日志、测试阻断、当前实例生效边界和问题分级见 [05-evidence.md](05-evidence.md)。

关键 Verified 结论：

- 可读回复恢复、流式分片拼接、截断提示与品牌图标有 32 条前端回归。
- 模型弹窗先 loading 再出真实名单，点选后才显示“已选”；Grok 委派 POST 实际携带 `grok-4.7`。
- 四张已安装卡与委派下拉四项一致；Claude Code 实际从页面发起委派。
- 任务 8 页面显示中文 HTTP 402 失败原因，三处原文详情默认关闭，无横向溢出；浅色主题已恢复。
- 旧后端矛盾如实保留：失败事件与“成功 / ExitCode 0”徽标同时存在，Grok Session.Model 读回 null。
- 显式 `html.dark` 下结果正文对比度 16.53:1、选中任务标题 13.17:1；关键状态徽标最低实测 4.62:1。

## 6. Review

[06-review.md](06-review.md) 的 Final Decision = **BLOCKED**。Requirement/Test/Architecture 为 PARTIAL，Scope 为 PASS，风险 L4。

## 7. Risk

L4。核心真实执行链未通过；新增后端关键行为没有执行证据；当前实例继续运行旧后端，可能把外部失败显示为成功。不得交付为完成品或代为激活。

## 8. Problems Found

| 问题 | 归属 |
|---|---|
| 后端 testhost 0 执行、隔离 Grok 权限错误、CodeBuddy 模型原因缺失、新后端 Session.Model/失败结算未现场验证、持久截图缺失、普通 build 入口异常 | TODO「AgentHub 本机 Agent 单一路径修复与浏览器复验」 |
| 首次 Session 读取 500 | TODO「AgentHub 刷新后首次会话读取 500」 |
| 当前 OAR 续接实际新建 Worker 会话 | TODO「AgentHub 恢复会话时保持原模型」 |
| Worker stderr/URL 内嵌凭据脱敏未专项验证 | TODO「AgentHub Worker stderr 与 URL 凭据脱敏专项验证」 |
| 任务结果空、JSON 截断、text_delta 错误换行 | PC-053 与 case `2026-11-30-agenthub-readable-reply-projection` |

## 9. Process Evaluation

| 环节 | 评价 |
| --- | --- |
| Repository Understanding | PASS |
| Intent → Spec | PASS |
| Spec → Plan | PASS |
| Plan → Code | PASS |
| Code → Test | PARTIAL |
| Test → Evidence | PASS |
| Evidence → Review | PASS |

### 9.5 本批自复盘（必填 · 2026-10-31 用户复盘要求立）

- **经验提取（保留打法）**：① 用真实旧事件形状驱动可读回复红灯，保留历史 `payloadJson`、实时 `payload` 和旧 text 包装兼容；② 运行中宿主输出被锁时使用隔离 artifacts，不覆盖用户进程；③ 浏览器同时记录可见结果与底层事件，抓住旧后端“失败事件 + 成功徽标”矛盾；④ 截图实际读图，并显式切换 `html.dark` 量测对比度。
- **待改进**：① 后端 testhost 阻断出现后，应先按同一异常的既有环境规则停止换 runner，本轮 `vstest` 与手工启动只用于确认没有绕过，不应重复消耗；后续继续遵守“0 执行 = Unknown”和 AGENTS §10.2。② 运行态结论必须先核对实例 schema 与加载产物，本批已把该边界回写 `packaging-upgrade-backup.md` §1.8，后续不再由源码存在推断现场生效。

## 10. 问题类归档

- **PC-053**：任务结果投影丢弃可恢复的真实回复。真源 `docs/11-troubleshooting/problem-classes/PC-053-readable-reply-evidence-projection.md`。
- **case**：`docs/11-troubleshooting/cases/2026-11-30-agenthub-readable-reply-projection.md`。
- **守卫**：`runtimePresent.spec.ts` 覆盖真实旧事件形状、完整事件恢复、流式分片与 reasoning 排除；`check-problem-classes.ps1` 已通过 53 个 PC 检查。
- 其余阻断是测试环境、运行态激活或既有公共协议边界，已逐项映射到 TODO，不强行新建问题类。

## 11. 重构提案

**R2：让 OAR 续接真正复用同一 Worker 会话并保持模型。** 本批不做，需独立 pilot 与闸门1。

- **目标**：向已有会话发送第二轮时复用原 `SessionKey`，恢复已保存模型；成功判据为两轮 `sessionKey` 相同、第二轮请求模型与保存值一致，且旧会话未提前 dispose。
- **改动**：① Worker `session.resume` 显式接收并传递 model；② `OarTransport` 区分新回合与续接，不在每轮 finally 关闭可续接会话；③ `AgentSessionManager` 保存/读取模型与 Worker 会话身份；④ 增加跨两轮真实 stdio 与宿主回归；⑤ 同步 feature/map/brief。
- **不改**：本批不改数据库实体列，不把 bundled 当已安装，不新增宿主私有依赖，不改变任务终态判据。
- **验证**：Worker 两轮同会话测试、AgentHub 后端测试真实执行、唯一真实冒烟、浏览器连续两轮发送与 Model 读回。
- **代价与风险**：涉及 Worker 公共协议和会话生命周期，需处理崩溃恢复、过期会话与资源释放；可回滚点为独立分支/pilot，不混入当前未验收改动。
- **待拍板**：默认推荐另立 R2 pilot；未批准前保持 TODO，不实施。

## 12. 悬空教训清单（必须为空）

无。本报告每条问题、遗留和建议均已映射到 PC-053、case 或 `TODO.md` 逐字可检索条目。
