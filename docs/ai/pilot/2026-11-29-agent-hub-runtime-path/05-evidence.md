# Evidence

> 阶段：Stage 7｜只记录实际发生的事情。Verified = 本轮亲自执行并读取输出；Inferred = 仅由代码或文档推导；Unknown = 未执行或证据不足。

## Task

- task_id：`agent-hub-runtime-path`
- feature：`032`
- gate1：approved
- gate2：pending
- gate3：pending

## Changed Files

- 插件前端：`Plugins/AgentHub/web/src/{runtimePresent.ts,runtimePresent.spec.ts,runtimeBrand.ts,runtimeBrand.spec.ts,http.ts,AgentHubView.vue,AgentHubEventStream.vue,AgentHubAgentCard.vue,AgentHubAgentForm.vue,RuntimeBrandIcon.vue}`
- 插件后端：`Plugins/AgentHub/Models/AgentEvent.cs`、`Services/{AgentJsonPayloadTruncation.cs,DelegationRuntime.cs,OarTransport.cs,AgentHubRuntimeProvider.cs,AgentRegistry.cs,AgentRuntimeEventStore.cs,AgentSessionManager.cs,OarWorkerClient.cs}`、`Controllers/AgentHubSessionsController.cs`
- Worker：`Plugins/AgentHub/RuntimeWorker/{package.json,tsconfig.json,src/handlers.ts,src/stdio.ts,src/stdio.test.ts}`
- 后端测试：`ForgeSelf.Api.Tests/Plugins/AgentHub/` 下 6 个修改文件
- 浏览器测试：`ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts`、`ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts`
- 文档：`Plugins/AgentHub/docs/ui-design-brief.md`、`docs/02-features/032-agent-hub.md`、`docs/feature-map/agent-hub.md`、`docs/04-standards/packaging-upgrade-backup.md`
- 问题类：`docs/11-troubleshooting/problem-classes/PC-055-readable-reply-evidence-projection.md`、`docs/11-troubleshooting/cases/2026-11-30-agenthub-readable-reply-projection.md` 及三处索引
- 工作流：`TODO.md`、`docs/ai/pilot/2026-11-29-agent-hub-runtime-path/`
- `ForgeSelf.Web/components.d.ts` 在工作树状态中出现，但 `git diff --` 无内容差异，只有换行提示；没有业务语义改动（Verified）。

## Build

### 后端隔离构建

Command:

```bash
dotnet build ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj --artifacts-path .temp/agenthub-test-bin
```

Result: PASS（Verified）。日志 `.temp/agenthub-backend-review-build.log` 与 `.temp/agenthub-final-backend-tests.log` 的编译段均为 0 error；使用隔离 artifacts 路径，未覆盖运行中开发栈输出。

### Worker 构建与诊断测试

Command:

使用 Node 24.18.0 在 `Plugins/AgentHub/RuntimeWorker` 执行：

```bash
node node_modules/typescript/bin/tsc -p tsconfig.json --listEmittedFiles
node --import tsx --test src/stdio.test.ts
```

Result: PASS（Verified）。日志 `.temp/agenthub-final-worker-build.log` 有 16 个 TSFILE 产物；`.temp/agenthub-final-worker-tests.log`：

```text
✔ RPC 错误保留 data、cause、堆栈和聚合错误
✔ 循环引用和 BigInt 可安全序列化
✔ 诊断载荷遮盖认证字段与请求头
tests 3
pass 3
fail 0
```

### AgentHub 前端构建

Command:

```bash
pnpm exec vite build --config vite.config.ts
```

Result: PASS（Verified）。35 modules，`index.js` 127.93 kB、`style.css` 20.80 kB。普通 `pnpm run build` 曾被解析为带多余位置参数的 Vite 命令，原因未解释，保留在 TODO 阻断项。

## Unit Test

### AgentHub 前端

Command:

```bash
pnpm run test
```

Result: PASS（Verified）。3 files / 32 tests。`.temp/agenthub-final-web-tests.log`。覆盖模型/安装态投影、任务标题、历史 `payloadJson` 与实时 `payload`、旧 OAR 包装、截断恢复、reasoning 排除、流式分片连续拼接、品牌图标着色。

### 宿主前端

Command:

```bash
pnpm run check
pnpm run test
pnpm run design:check
```

Result: PASS（Verified）。check 0 error / 178 warnings，组件规范 PASS；test 133 files / 1330 tests passed；design:check 无新增违反。日志 `.temp/agenthub-final-design-check.log`：

```text
[style-tokens] PASS：无新增硬编码色值，较基线减少 2020 处
[design-compliance] PASS：无新增设计规范违反（DESIGN.md 门禁）
```

### 后端

Command:

```bash
pwsh -NoProfile -Command '$env:TEMP="$PWD\.temp\tmp"; $env:TMP=$env:TEMP; dotnet test ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj --artifacts-path .temp/agenthub-test-bin --filter "FullyQualifiedName~Plugins.AgentHub" --logger "console;verbosity=normal"'
```

Result: FAIL / 0 用例执行（Verified 阻断，测试结论 Unknown）。日志 `.temp/agenthub-final-backend-tests.log`：

```text
Unhandled exception. System.ComponentModel.Win32Exception (5): 拒绝访问
   at System.Diagnostics.ProcessManager.OpenProcess(...)
   at Microsoft.VisualStudio.TestPlatform.TestHost.DefaultEngineInvoker.SetParentProcessExitCallback(...)
Testhost 进程已退出
测试运行已中止
```

新增取消、重复启动、aborted、Provider 身份错配、未知会话等用例已编译，但没有执行，不能声称通过。

## Integration Test

### 插件唯一真实冒烟

Command：从当前源码经 Playwright globalSetup publish 到隔离目录，再运行 `e2e/plugins/agent-hub/agent-hub.spec.ts`，worker=1，最新一轮 latest22 设置 `E2E_SIGN_EXE=false`。

Result: FAIL（Verified）。三轮均在真实 `session.open` 后失败：

```text
RequestError: Permission denied.
native method=session/new
code=-32603
data.code=FS_PERMISSION_DENIED
data.detail=拒绝访问。 (os error 5)
```

任务正确落为 Failed、ExitCode=1、SessionKey=null；用例在 SessionKey 强断言处失败，未放宽。隔离宿主最终选中 Grok 是因为 CodeBuddy models 请求先失败，不是已证实的 Runtime 错配。latest21/latest22 的 `E2E_SIGN_EXE=false` 对照排除了“宿主签名是已证实根因”，但没有定位真正根因。

### 当前开发栈真实执行

Result: PASS（Verified）。浏览器点击 CodeBuddy Code 的模型入口，点选真实 Hy4 后提交委派；任务 6 为 Succeeded、ExitCode=0、70.5s。数据库 `DelegationTask` 与事件记录、页面终态一致。输出事件 seq 155/156 原文为：

```json
{"text":"agent-hub-browser-final"}
{"text":"-codebuddy"}
```

最终结果区精确显示 `agent-hub-browser-final-codebuddy`。这是旧后端真实执行链证据，不是新后端 Session.Model 持久化证据。

## E2E

Result: FAIL（Verified）。唯一隔离冒烟未通过；浏览器手工同路径复验已完成主要页面路径，详见下表。仓库内持久化截图缺失：Chrome MCP 拒绝写入其 workspace roots 之外的路径，故只在工具返回中实际读取了浅/暗截图，不能声称已有仓库截图文件。

## Static Analysis

| 检查 | 结果 | 来源 |
|---|---|---|
| 设计 token / 组件规范 | PASS | Verified |
| `node scripts/check-agent-trust.cjs` | PASS | Verified，`.temp/agenthub-final-agent-trust.log` |
| `pwsh scripts/check-problem-classes.ps1` | OK：53 个 PC 全部通过 | Verified，`.temp/agenthub-final-problem-classes.log` |
| 缺陷类 07 三节守卫 | PASS | Verified，`.temp/agenthub-final-problem-pilot-gate.log` |
| Pilot 00-07 + 头部 + AC + Interaction | PASS | Verified，`.temp/agenthub-final-pilot-check-3.log` |
| `git -c core.whitespace=cr-at-eol diff --check` | PASS；仅两条 LF→CRLF 转换提示 | Verified，`.temp/agenthub-final-diff-check.log` |
| 后端隔离编译 | 0 error | Verified |
| 后端单测执行 | 0 用例，testhost 阻断 | Verified 阻断；结论 Unknown |

## Screenshots

- 浅色：工具内截图已读取；页面图标、卡片、任务结果、弹窗可见。
- 暗色：显式设置 `html.dark` 后工具内截图已读取，随后恢复浅色。
- 结果正文对比度 16.53:1；选中任务标题 13.17:1。
- 其他实测：浅色已安装 5.61:1、未安装/不支持 5.71:1、已授信 5.78:1、成功徽标 5.61:1；暗色已安装 4.62:1、未安装/不支持 4.83:1、已授信 7.86:1、成功徽标 4.62:1。
- 1025×601 登记弹窗正文滚动，标题与操作区固定，取消按钮在当前屏可见。
- 持久文件：N/A（工具拒绝保存，已记 TODO 主阻断项）。

## Browser Walkthrough

访问现有开发栈 `/agent-hub`；没有停、启、杀任何宿主。URL 中一次性 token 已用 `history.replaceState` 去除，后续快照不复述 token。

| 用户步骤 | 实际点击与观察 | 结论 |
|---|---|---|
| 进入本机 Agent | 刷新时先局部 loading，无假 0/假“已登记、未对应”卡；完成后 13 张卡，已装 6 / 未装 7 / 已登记 3 | PASS（Verified） |
| 模型 | 点 CodeBuddy 模型立即 loading；真实名单出现；未点选时无“已选”；点 Hy4 后才显示已选 | PASS（Verified） |
| 跨 Runtime 模型 | CodeBuddy loading 后关闭，再点 Qwen；Qwen loading 时 CodeBuddy 已恢复，未串状态 | PASS（Verified） |
| 安装 | 点 Antigravity 安装，显示中文说明、独立 PowerShell 命令块、厂商原文入口；只点“知道了”，未安装 | PASS（Verified） |
| 登记弹窗 | 新增/编辑入口打开；窄屏正文滚动，取消/保存固定在当前屏 | PASS（Verified） |
| 委派 | 下拉仅含 6 个已安装 Runtime；实际展开并选中 Qwen Code；CodeBuddy 另完成一次真实委派成功 | PASS（Verified） |
| 任务台 | 标题为提示词摘要；CodeBuddy 成功任务显示完整 marker；160 条事件、13 个原文 details 默认关闭 | PASS（Verified） |
| 会话 | 主信息为 CodeBuddy Code、已关闭、默认工作目录；6 条均关闭；续接、发送、Abort、关闭禁用并显示中文原因 | PASS（Verified） |
| Records | 172 个原文 details 默认关闭；仍有 reasoning 分片，不能表述为“只有最终回复” | PASS（折叠）/ 已知内容局限 |
| 图标与主题 | Antigravity 为当前文字色 A glyph；亮/暗截图实读，关键文字对比度 ≥4.5:1 | PASS（Verified） |
| 主操作 | 页面只有“一键探测”实心主操作；未安装卡安装为次按钮 | PASS（Verified） |

## Acceptance Criteria

| AC | 结论 | 证据 |
|---|---|---|
| AC01 可读任务结果 | PASS | CodeBuddy 成功任务结果区精确 marker；PC-055 守卫 32/32（Verified） |
| AC02 加载时不摆假卡 | PASS | 刷新浏览器 loading 无假 0/假卡（Verified） |
| AC03 模型显式点选 | PASS | 打开名单不写已选，点 Hy4 后才写（Verified） |
| AC04 长原因不撑卡 | PASS | 卡片短状态 + 详情，截图实读（Verified） |
| AC05 一屏一个主操作 | PASS | 仅一键探测实心，安装次按钮（Verified） |
| AC06 登记操作可达 | PASS | 1025×601 弹窗正文滚动、操作固定（Verified） |
| AC07 安装态与委派一致 | PASS | 六张已安装卡与下拉六项一致，实际选 Qwen（Verified） |
| AC08 标题可读、乱码替代 | PASS | 任务标题为提示词摘要；投影单测（Verified） |
| AC09 Records 默认可读 | PASS | 172 个 details 默认关，原文展开（Verified） |
| AC10 浅色图标可见 | PASS | Antigravity 文字色 glyph，浅/暗实读（Verified） |
| AC11 安装人话与命令块 | PASS | Antigravity 中文弹窗实际点击（Verified） |
| AC12 安装态中文映射 | PASS | 未安装/当前版本不支持/随插件内置/待确认单测与页面（Verified） |
| AC13 关闭态禁用与原因 | PASS | 6 条关闭会话操作禁用且显示中文原因（Verified） |
| AC14 模型贯通并持久化 | Unknown | 代码贯通与旧后端请求已验证；新后端 Session.Model 未现场读回 |
| AC15 无 CLI profile 可直接委派 | PARTIAL | 无 profile 的 Qwen 已进入下拉且可选中；Grok/Qwen 新会话真实提交未在现有开发栈完成，隔离 Grok 被权限错误阻断 |
| AC16 文档与真实页面一致 | PASS | 两份真源已更新；刷新探测与候选来源浏览器核对（Verified） |
| AC17 同路径含未点名已安装 Agent | PASS | CodeBuddy 真实模型点选与委派成功，未安装/未删除（Verified） |

## Plugin Compliance

改动面：B、C、D、E、F、H。A（清单/版本）与 G（发布）未改；发布按用户禁令未执行。

| 项 | 结论 | 证据 |
|---|---|---|
| P-01 清单一致 | N/A | 本批未改 plugin.json/版本 |
| P-02 真能加载 | PASS | 真实 `/agent-hub` 页面、模型与任务操作均可用（Verified） |
| P-03 权限正确 | Unknown | 未做带/不带 token 的 200/401 对照 |
| P-04 契约对齐 | PARTIAL | 请求字段已核对；新后端 Session.Model 读回 Unknown |
| P-05 边界与错误 | PASS | 截断、未知结构、空结果、模型失败、关闭态有测试或浏览器证据 |
| P-06 落盘位置 | PASS | 未新增数据文件路径，仍使用 AgentHub 既有数据根（Inferred） |
| P-07 颜色来源 | PASS | design:check 无新增裸色值（Verified） |
| P-08 亮暗可读 | PASS |  computed style 对比度与双态截图实读（Verified） |
| P-09 五态 | PARTIAL | loading/empty/error/normal 已走；无权限态未专门触发 |
| P-10 异步反馈 | PASS | 模型 loading A/B、先 loading 后结果、旧响应序号保护；≤100ms 仅浏览器即时观察，无计时断言 |
| P-11 失败可重试 | PARTIAL | 模型失败有人话与重试入口；Grok session.open 根因仍阻断 |
| P-12 交互语义 | PASS | 七类交互实点，02-spec 与 brief 已同步 |
| P-13 数据形态 | PASS | 长原因、超长/截断 JSON、空结果、纯文本分片有回归 |
| P-14 可访问性 | Unknown | 未完成 Tab/focus/reduced-motion 专项实测 |
| P-15 组件状态基线 | N/A | 未改宿主 `src/components`；插件以纯函数 Vitest + 浏览器走查覆盖 |
| P-16 插件 e2e | FAIL | 唯一真实冒烟 latest22 失败于 Grok FS_PERMISSION_DENIED |
| P-17 后端构建测试 | PARTIAL | 构建通过；testhost 0 用例执行 |
| P-18 文档同步 | PASS | brief/feature/map 与当前页面一致（Verified） |
| P-19 发布一致性 | N/A | 用户禁止发布；未 bump、未出包、未更新运行实例 |
| P-20 不污染宿主 | PASS | 未新增宿主视图/私有 import；仅 e2e 选择器同步，generated d.ts 无 diff |
| P-21 安全 | PARTIAL | Worker 诊断载荷与认证请求头脱敏测试 3/3；stderr/URL 内嵌凭据未专项验证，控制器鉴权未改，未做 401 对照 |
| P-22 状态与清理 | PARTIAL | 刷新/关闭态已走；首次 Session 500 与卸载专项未验证 |
| P-23 兼容性 | PASS | 历史 payloadJson/实时 payload/旧 text 包装/截断 JSON 有真实形状回归 |
| P-24 可观测 | PASS | Worker 保留 cause/data/stack/errors/exitCode/stderr，认证字段脱敏（Verified） |

总结论：BLOCKED。P-16 FAIL，P-17 仅构建，多个改动面 Unknown；不能写 PASS 或任务完成。

## Known Limitations

- 当前开发栈数据库仍是旧 schema：没有 `AgentEvent.Text/AppendToPrevious`、`DelegationTask.RuntimeId/SessionKey`；页面“模型未记录”不能证明新后端持久化失败或成功。
- 当前 OAR 多轮仍由 UI 新建 Worker 会话执行，没有调用 `session.resume`；独立 TODO 保留。
- Records 仍可能显示 reasoning 分片，只是默认不铺原始 JSON。
- CodeBuddy 模型列表 SDK 把具体原因吞成 `Failed to list CodeBuddy models`。
- 8000 字符截断后若完整输出事件也不存在，不能凭空恢复回复；旧任务 id=5 即无 assistant Text。

## Unresolved Issues

1. 隔离宿主 Grok `session.open` 权限错误根因未定位；已证伪 dist/publish cwd、Node 版本、TEMP、pnpm PATH、宿主签名假设。归属 TODO「AgentHub 本机 Agent 单一路径修复与浏览器复验」。
2. CodeBuddy models 具体失败原因缺失。归属同一 TODO。
3. 后端新增测试未执行。归属同一 TODO。
4. 新后端 `Session.Model` 未现场读回。归属同一 TODO。
5. 当前实例免重启加载新后端入口已读码确认，但新产物未落位且未经用户批准，未执行 reload/update。归属同一 TODO；不重启、不侧载。
6. 仓库持久截图缺失。归属同一 TODO。
7. 普通 `pnpm run build` 入口异常。归属同一 TODO。
8. 刷新后首次 Session 500。归属 TODO「AgentHub 刷新后首次会话读取 500」。
9. 401、键盘焦点与 reduced-motion 未专项验证。归属主 TODO 的闸门2收口阻断。
10. Worker stderr 与 URL 内嵌凭据脱敏未专项验证。归属 TODO「AgentHub Worker stderr 与 URL 凭据脱敏专项验证」。

## Review 修复批（2026-11-30）

### 前端只读审查与修复

| 级别 | 问题 | 处理与证据 |
|---|---|---|
| Major | 增量游标注释写成含起点，与真实 `Seq > fromSeq` / `AgentHubSequence > after` 相反 | 只修正注释；实体查询与前端 `lastSeq + 1` 保持不变（Verified 读码） |
| Major | 截断提示谎称完整原文可看 | 先红：`.temp/agenthub-review-red-truncation.log` 为 1 failed / 24 passed；改为“仅保留开头，完整原文未保存”，随后 3 files / 32 tests passed（Verified） |
| Major | 授信/安装通用弹窗无视口高度约束 | 增加正文滚动、标题与操作区固定；901×401 视口实测正文 clientHeight=301 / scrollHeight=571 / overflow=auto，操作区 top=458.53、bottom=490.53，在屏内可点（Verified） |
| Major | 冒烟允许 Failed/非零退出码通过 | 删除降级通过分支，要求 Succeeded、ExitCode=0、SessionKey 和页面唯一 marker；模型 POST 与 Session.RuntimeId/Model 读回断言保留（Verified 读码） |

终态：AgentHub Vitest 32/32；显式 Vite 构建 35 modules，`index.js` 128.19 kB / `style.css` 21.10 kB；宿主 check 0 error / 178 warnings；设计守卫硬编码色值 481（基线 2501）、token 族 170（基线 209），胶囊/玻璃过头/蓝紫渐变均 0。日志：`.temp/agenthub-review-web-green.log`、`.temp/agenthub-review-web-build.log`、`.temp/agenthub-review-host-check.log`、`.temp/agenthub-review-design.log`（均 Verified）。

### 后端只读审查与修复

| 级别 | 问题 | 处理与证据 |
|---|---|---|
| Major | 完整 Worker notification 经任务事件/SSE 与 Record 持久化，可能泄露 `oarSessionId` 等敏感字段 | 事件与 Record 共用递归 JSON 剥离，覆盖嵌套对象/数组与大小写；保留 sessionKey、messageId、usage 等正常字段（Inferred；对应 xUnit 未执行） |
| Major | 锁外旧 Queued 快照可能在终态后重入；`_running` 不能代替数据库准入 | 锁内重读，并用已核对的 XCode `Update` 条件更新执行 `Id + Status=Queued → Running/StartTime`，受影响行数必须为 1（Inferred；对应 xUnit 未执行） |
| Major | `text_delta` 忽略 messageId，不同 assistant message 无分隔拼接 | `AgentEvent.MessageId` 内存透传；仅同一非空 messageId 的增量无分隔拼接，不同 ID 分段，未知 ID 保留兼容行为（Inferred；对应 xUnit 未执行） |

相关实现：`Plugins/AgentHub/Models/AgentEvent.cs`、`Services/OarTransport.cs`、`Services/DelegationRuntime.cs`；新增/扩展测试位于 `ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubDelegationRuntimeTests.cs` 与 `OarTransportTurnSettleTests.cs`。首次测试方法名含空格的编译错误已修正；行为红灯与绿灯尝试均在 0 用例执行前被 testhost `OpenProcess / Win32Exception (5)` 中止，因此上述后端行为只能记 Inferred，不能记测试通过。

最新定向测试日志 `.temp/agenthub-backend-postagent-tests.log` 实测仍是相同 testhost 权限异常、0 用例执行；编译成功不等于测试通过。缩进整理后隔离构建结果见本节末尾“最终构建”。

### 最新浏览器与 API 观察

- 修正先前误诊：以 taskKey 请求整数路由 `/tasks/{id:int}` 得到 404 是调用方身份用错，不是产品路由缺陷。`/tasks/7`、`/tasks/by-key/<taskKey>`、事件与 Session 详情均实际返回 200；不为此新增产品缺陷待办（Verified）。
- 实际展开“发起委派”目标 Agent 下拉并选中 Qwen Code；下拉为 Grok Build、CodeBuddy Code、Claude Code、Codex、Kimi Code、Qwen Code，与本轮 4 张“已安装”卡一致（Verified）。
- Claude Code：点“模型”先 loading，4828ms 后显示“当前 Agent 版本不支持读取模型列表”；未选模型（Verified）。
- Codex：点“模型”先 loading，随后显示“模型列表读取失败，请展开详情后重试”；未选模型（Verified）。
- Grok Build：点“模型”先 loading，名单出现 `Grok 4.7（默认）` / `grok-4.7`；点击前无“已选”，点击后出现“已选”（Verified；截图实读， faulty DOM helper 的 false 不作为反证）。
- 实际通过 UI 向 Claude Code 发起委派（用户未点名的已安装 Agent）：任务 id=7、taskKey=`a0b09d9cc4ab48ee8be10422a79423a8`；标题为提示词摘要，页面自动进入任务台。真实事件含 `inputId was already used`、`ConnectionRefused`、`turn_ended.outcome.kind=failed`。旧开发后端却持久化 Succeeded / ExitCode=0，页面同时显示“成功”和失败文字。不能将这次外部失败称为执行成功（Verified）。
- 实际通过 UI 向已选 `grok-4.7` 的 Grok Build 发起委派：POST 请求体含 `"model":"grok-4.7"`；任务 id=8、taskKey=`89a73efb83654eb18a405b0a07a7dea5`。真实终态事件为 `turn_ended.outcome.kind=failed`、`failure=billing`、HTTP 402。旧后端仍回 Succeeded / ExitCode=0；Session 读回 `model:null`。新后端模型持久化仍未现场证明（Verified）。
- 任务 8 刷新后实际读图：标题为提示词摘要；“Agent 回复”显示中文“Agent 执行失败：计费或额度出现问题（HTTP 402）。”；“任务与会话标识”“查看事件原文”“查看结果原文”三处 details 全部 `open=false`，可见 `pre` 无正文，页面无横向溢出。旧后端“成功”徽标与失败正文的矛盾如实保留（Verified）。
- 最新读取时 `document.documentElement.classList.contains('dark') === false`，浅色主题已明确恢复（Verified）。此前显式 `html.dark` 的结果正文对比度为 16.53:1、选中任务标题 13.17:1（Verified）。
- 会话 Records 仍含 reasoning 分片，只能表述为“原文默认折叠、可读记录优先”，不能表述为“只显示最终回复”（Verified）。
- 本轮截图由浏览器工具内联返回并实际读取；仓库持久截图仍未生成，不能声称已存档（Verified）。

### 最终构建

2026-11-30 隔离构建 `dotnet build ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj --artifacts-path .temp/agenthub-test-bin --no-restore` 已完成；日志 `.temp/agenthub-backend-final-build.log` 的实际汇总为 `762 个警告 / 0 个错误`，耗时 `00:03:47.59`（Verified）。该构建只验证编译，未覆盖正在运行的 `ForgeSelf.Api/bin/Debug/net10.0`，也不代表测试或当前实例已加载新后端。

### 测试执行阻断复核

Command:

```bash
dotnet vstest ".temp/agenthub-test-bin/bin/ForgeSelf.Api.Tests/debug/ForgeSelf.Api.Tests.dll" --TestCaseFilter:"FullyQualifiedName~AgentHub" --logger:"console;verbosity=normal"
```

Result: FAIL / 0 用例执行（Verified 阻断；行为结论 Unknown）。日志 `.temp/agenthub-vstest.log` 与既有 `dotnet test` 日志均为同一异常：

```text
Unhandled exception. System.ComponentModel.Win32Exception (5): 拒绝访问
   at System.Diagnostics.ProcessManager.OpenProcess(...)
   at Microsoft.VisualStudio.TestPlatform.TestHost.DefaultEngineInvoker.SetParentProcessExitCallback(...)
Testhost 进程已退出
测试运行已中止
```

诊断日志 `.temp/agenthub-vstest-diag.log` 显示 testhost 实际收到 `--parentprocessid`；手工以 `--parentprocessid 0` 启动仍在同一 `OpenProcess(5)` 回调失败，没有绕过。相关 `.host` 诊断只用于证明调用链，不是测试结果。现有环境没有产生新增 xUnit 的行为红灯或绿灯，不得将编译通过改写为测试通过。

## 当前实例生效边界

读码确认：dev 总闸开启时，显式 `POST /api/dev/plugin/{pluginId}/reload` 可重载指定插件且不要求版本递增；版本化更新走 `POST /api/plugin/update/{pluginId}`。源码修改和隔离构建都不会自动改变已加载实例。必须先让当前实例实际使用的插件路径持有新产物，再由用户批准执行显式 reload/update；若未批准，只能保留源码变更，等用户控制的下一次冷启动。宿主级 `HostedService` 不随插件 reload 重启（Inferred，依据 `DevController.cs`、`PluginManager.cs`、`PluginController.cs`、`AppBuilder.cs`；本次未调用端点）。

用户动线成本：本次未发布或激活，无法给出“产物到生效”的完整步数；已确认 `/plugins/updates` 仍无普通导航入口，开发态 reload 也仅存在于 API。当前不能声称用户可从页面直接完成本批生效。

最终状态：BLOCKED；不提交、不发布、不停启杀宿主。
