# 11-troubleshooting — 故障知识库

> 状态：在役（2026-10-17 升级为「问题类闭环」知识库）
> 最后更新：2026-12-04

本目录三层分工（同一事实只放一处）：
- **[problem-classes/](problem-classes/README.md)** — 问题类台账：不变量 + 特征签名 + canonical fix + 守卫（「这类事为什么再犯、怎么防」的唯一真源，设计/修复前先查tags检索表）
- **[cases/](cases/README.md)** — 事件档案：一事一档，只讲发生了什么
- 本页 **现象速查表** — 报错关键字入口，每行必须指向 case/PC 或标注散例，不再独立承载根因

## 现象速查（报错 → 去哪查）

| 现象 / 报错关键字 | 去处 |
|------|------|
| 插件页面/远程视图空态、`/api/**` 全 401 | case [2026-09-24 裸 fetch](cases/2026-09-24-plugin-auth-frontend-bare-fetch.md) → [PC-002](problem-classes/PC-002-auth-frontend-bare-fetch.md) |
| 宿主升级后插件数据「全丢」、新版本目录出现小空库 | case [2026-10-09 PluginDbs](cases/2026-10-09-agenthub-db-unregistered-data-loss.md) → [PC-003](problem-classes/PC-003-plugin-db-unregistered-data-loss.md) |
| 「工作流服务没激活」、兄弟插件 `ctx.Get<T>()` 返回 null | case [2026-10-10 契约共享表](cases/2026-10-10-workflow-engine-contract-not-registered.md) → [PC-001](problem-classes/PC-001-cross-plugin-contract-shared-table.md) |
| `No service for type 'IServiceScopeFactory' has been registered`、工具恒空 | case [2026-10-17 list_todos](cases/2026-10-17-gateway-list-todos-scope.md) → [PC-005](problem-classes/PC-005-plugin-eager-provider-resolve.md) |
| `No service for type '…ISmartTerminalV2' has been registered` / `插件服务已卸载: ISmartTerminalV2` | case [2026-12-14 热重载后类型身份](cases/2026-12-14-smart-terminal-v2-unregistered-after-reload.md) → [PC-060](problem-classes/PC-060-plugin-service-stale-type-after-reload.md) |
| RELEASE-NOTES/日志中文乱码、脚本解析期崩溃、签名必失败 | [PC-006](problem-classes/PC-006-powershell-51-encoding.md)（真源 AGENTS §2.3 + §B6） |
| 手敲命令起宿主 exit 0 无端口 / vite 崩 | [PC-007](problem-classes/PC-007-manual-dev-launch-silent-trap.md)（用 `scripts/dev-stack.ps1`） |
| 根 `pnpm dev` 需启动宿主前后端 | case [2026-11-16 根开发入口](cases/2026-11-16-dev-api-multi-instance.md) → [PC-007](problem-classes/PC-007-manual-dev-launch-silent-trap.md) |
| Agent 委派「成功」但进程未退出/状态不一致 | [PC-004](problem-classes/PC-004-agent-report-vs-process-terminal-state.md)（候选，待定性） |
| OAR 过早 Succeeded / 假 bundled available | case [2026-11-20](cases/2026-11-20-oar-early-exit-and-bundled-fake.md) → [PC-037](problem-classes/PC-037-oar-honesty-without-evidence.md) |
| Agent 任务成功但结果为空、JSON 截断、text_delta 被错误换行 | case [2026-11-30 可读回复投影](cases/2026-11-30-agenthub-readable-reply-projection.md) → [PC-055](problem-classes/PC-055-readable-reply-evidence-projection.md) |
| 会话/任务详情长期「模型未记录」、运行时 `session.status` 的模型没落库 | case [2026-12-04 会话模型未记录](cases/2026-12-04-agenthub-session-model-not-recorded.md) → [PC-056](problem-classes/PC-056-runtime-metadata-not-persisted-folded-shape.md) |
| 外部 MCP 握手 `-32602 Invalid request parameters`、新增连接/测试失败、握手成功仍报「测试失败」、编辑不回显 | case [2026-10-17 外部 MCP 客户端合规](cases/2026-10-17-mcp-external-client-protocol.md) → [PC-008](problem-classes/PC-008-mcp-external-client-protocol.md) |
| 外部 MCP stdio 配 `npx` 报 400「无法启动外部 MCP 进程…系统找不到指定的文件」，或进程起了但 tools/list 永远超时（服务器沉默） | case [2026-10-18 npx 三层全灭](cases/2026-10-18-mcp-stdio-npx-windows-shim.md) → [PC-010](problem-classes/PC-010-mcp-stdio-launch-and-framing.md) |
| 子进程命令输出中文乱码（全 `?`/U+FFFD）、`run_terminal_command` 返回坏文本而 `read_file` 正常 | case [2026-10-22 固定码页解码](cases/2026-10-22-process-output-fixed-codepage-decode.md) → [PC-011](problem-classes/PC-011-process-output-fixed-codepage-decode.md) |
| 设置页 AI 提供方编辑内容在容器内显示、表单看不全 | case [2026-10-24 提供方编辑容器裁切](cases/2026-10-24-settings-provider-edit-container-clipping.md) → [PC-012](problem-classes/PC-012-settings-provider-edit-container-clipping.md) |
| agent 跑完工具调用后报 `Value cannot be an empty string. (Parameter 'functionName')`、之后同会话每条消息秒败响应长度 0 | case [2026-10-29 MAF 空名调用毒化会话](cases/2026-10-29-aiagent-maf-empty-function-name.md) → [PC-015](problem-classes/PC-015-maf-stream-toolcall-fragment.md) |
| IM 网关收消息后 AI 补全 404 / `Service request failed. Status: 404 (Not Found)`（通道未绑定模型 + 实例 appsettings 残留陈旧默认模型名，直接发给上游） | case [2026-10-30 IM 网关未绑定模型 404](cases/2026-10-30-im-gateway-unbound-model-404.md) → [PC-013](problem-classes/PC-013-silent-model-fallback-empty-response.md) |
| Responses / Chat 打 GPUStack `POST /v1/chat/completions` 404，日志模型名是对外别名（如 `default`）而 Chat 正常 | case [2026-11-12 别名原样出站](cases/2026-11-12-responses-alias-forwarded-404.md) → [PC-028](problem-classes/PC-028-gateway-alias-not-substituted.md) |
| `写入聊天轮次失败` / `[RequestHeaders/请求头JSON@ChatTurn]长度限制1000字符` | case [2026-11-12 请求头超长](cases/2026-11-12-chatturn-requestheaders-length.md) → [PC-029](problem-classes/PC-029-chatturn-header-json-length.md) |
| `SQLite需要重建表` / `Alter Table ChatTurn Alter Column RequestHeaders` / 记录失败后网关没响应 | case [2026-11-12 旁路记录挡住响应](cases/2026-11-12-llm-audit-blocks-response.md) → [PC-030](problem-classes/PC-030-llm-audit-blocks-response.md) |
| `response.output_text.delta` / `item_id` expected string, received undefined / 「AI 返回的内容格式无效」 | case [2026-10-30 Responses 出站空 delta](cases/2026-10-30-responses-outbound-delta-item-id.md) → [PC-016](problem-classes/PC-016-responses-outbound-delta-item-id.md) |
| 流式 Responses `usage.input_tokens/output_tokens/total_tokens` 全是 0，正文正常 | case [2026-11-12 usage 未请求](cases/2026-11-12-responses-stream-usage-zero.md) → [PC-031](problem-classes/PC-031-responses-stream-usage-not-requested.md) |
| 非流式 `/v1/responses` 客户端格式错误，聊天记录里却有正文 | case [2026-11-13 非流式缺 id](cases/2026-11-13-responses-nonstream-format.md) → [PC-032](problem-classes/PC-032-responses-nonstream-shape.md) |
| `When using tool_choice, tools must be set` / `BadRequestError` param=tool_choice（OpenAI 响应式接口报错） | case [2026-11-13 tool_choice 无 tools](cases/2026-11-13-toolchoice-without-tools.md) → [PC-033](problem-classes/PC-033-tool-choice-without-tools.md) |
| 测试连接报「模型未回复 ok（实际回复：…）」但模型能正常出话（探针判据绑定回复关键词） | case [2026-11-14 探针关键词假阴性](cases/2026-11-14-provider-probe-ok-keyword-false-negative.md) → [PC-034](problem-classes/PC-034-probe-keyword-false-negative.md) |
| `text part msg_… not found` / Open Responses 流已有 item_id 仍失败 | case [2026-10-30 text part 未登记](cases/2026-10-30-responses-text-part-not-registered.md) → [PC-016](problem-classes/PC-016-responses-outbound-delta-item-id.md) |
| 工具调用报 `Expected depth to be zero at the end of the JSON payload` / `INVALID_PARAMETERS 参数JSON解析失败`（单个工具全挂、同批其他工具正常、构建却全绿） | case [2026-10-30 工具 schema 重复键](cases/2026-10-30-tool-schema-json-duplicate-key.md) → [PC-017](problem-classes/PC-017-tool-schema-json-duplicate-key.md) |
| 插件恒 424「宿主对话模块不可用 / 宿主凭据加密模块不可用」（ai-agent/smart-terminal 均 enabled 仍 424；插件 DI 服务拿 IServiceProvider = 子容器） | case [2026-11-14 智能终端 424](cases/2026-11-14-plugin-di-service-host-contract-miss.md) → [PC-034](problem-classes/PC-034-plugin-di-service-host-contract-miss.md) |
| check-agents-md.sh ② 段列出「空断言测试文件」/ 测试含「不抛即过」隐式断言 | case [2026-11-28 ConfigUnifier 隐式断言](cases/2026-11-28-configunifier-implicit-assertion.md) → [PC-053](problem-classes/PC-053-implicit-assertion-test.md) |
| 全量偶红偶绿、失败断言路径来自别的测试的临时根（如 `Temp\qa-b9\...`）；单跑恒绿被判 flaky | case [2026-11-28 全局 FileName 泄漏](cases/2026-11-28-forgeconfig-global-filename-leak.md) → [PC-054](problem-classes/PC-054-test-global-singleton-state-leak.md) |
| Mock 配置 400 无感 / resume 被默认模型接管 | case [2026-11-20](cases/2026-11-20-mock-provider-silent-divert.md) → [PC-039](problem-classes/PC-039-mock-provider-silent-divert.md) |
| planned 模式恒回退且无解释 | case [2026-11-21](cases/2026-11-21-composition-root-arg-omission.md) → [PC-040](problem-classes/PC-040-composition-root-arg-omission.md) |
| 计划任务第一次发送看到的计划就是用户原文（准备/执行），没有经过模型规划 | case [2026-12-14](cases/2026-12-14-planned-raw-text-plan.md) → [PC-058](problem-classes/PC-058-planned-raw-text-before-llm.md) |
| 计划任务显示规划失败回退，但日志里已经有 submit_plan | case [2026-12-14](cases/2026-12-14-submit-plan-string-steps.md) → [PC-059](problem-classes/PC-059-submit-plan-shape-rejected.md) |
| 计划卡片步骤是空的，或 schema 加了字段解析器没读 | [PC-059](problem-classes/PC-059-submit-plan-shape-rejected.md) 的 `trust.facade-contract` |

| 前端轮询 404 反复重试/错误 toast 反复弹（会话已不存在仍轮询） | case [2026-11-05 死会话轮询](cases/2026-11-05-smart-terminal-dead-session-poll-404.md) → [PC-024](problem-classes/PC-024-frontend-poll-error-handling.md) |
| 暗色下文字/选中行看不见（亮金底浅字），切浅色正常 | case [2026-11-06 DbAdmin 连接名](cases/2026-11-06-dbadmin-dark-connection-contrast.md) → [PC-025](problem-classes/PC-025-dark-theme-token-contrast.md) |
| 设置页把跟随系统放成第三主题按钮或根属性持久化 system | case [2026-11-25 主题跟随策略](cases/2026-11-25-theme-system-third-mode.md) → [PC-051](problem-classes/PC-051-theme-follow-system-as-third-mode.md) |
| 插件表格表头与内容列错位 / 表头单元格比数据宽（table 被 display:grid） | case [2026-11-06 DbAdmin 表头错列](cases/2026-11-06-dbadmin-table-header-misalign.md) → [PC-026](problem-classes/PC-026-plugin-class-tailwind-collision.md) |
| 页签悬浮时宽度突增、后面整排页签跟着移位（hover 显形图标 display 切换挤占布局） | case [2026-11-23 页签悬浮位移](cases/2026-11-23-hover-reveal-width-jump.md) → [PC-042](problem-classes/PC-042-hover-reveal-width-jump.md) |
| MCP 网关响应中文变 \uFF08、引号变 \u0022（第三方 SDK 传输层序列化，ForgeJson 守卫不可达） | case [2026-11-09 MCP SDK 外层转义](cases/2026-11-09-mcp-sdk-outer-escaping.md) → [PC-027](problem-classes/PC-027-json-nonascii-default-escaping.md)（外层=无缝，记录不修） |
| 工具报 `success:true` 但实际没生效（文件没写出来/进程没退/库没提交），回读验证才现形 | case [2026-10-30 write_file 零落盘](cases/2026-10-30-tool-success-without-side-effect.md) → [PC-018](problem-classes/PC-018-tool-success-without-side-effect.md) |
| 宿主映射控制器 `FileNotFoundException` / `Could not load` 某个 NuGet 程序集；或插件接口 500 `Unable to resolve service for type` | case [2026-11-02 浏览器与审批 DI](cases/2026-11-02-browseruse-and-approval-di.md) → [PC-020](problem-classes/PC-020-plugin-dependency-unresolved.md) |
| 本机 `pnpm install` 恒败（postinstall 报钩子不可执行）：git-bash 的 `test -x` 对 `盘符:\` Windows 路径恒 false | case [2026-11-23 发布链 install 全挂](cases/2026-11-23-release-pnpm-install-hook-fail.md) → [PC-043](problem-classes/PC-043-crossplatform-shortcircuit-before-posix.md) |
| 运行实况重新扫描后进程消失、脚本或工作流详情是空的、深链打开的不是当前页 | case [2026-11-26 列表与页面不一致](cases/2026-11-26-runtime-board-list-not-shown.md) → [PC-052](problem-classes/PC-052-runtime-board-list-not-the-list-shown.md) |
| AI Agent 会话刷新或宿主重启后丢失、带 id 深链打不开会话 | case [2026-11-27 会话不持久化](cases/2026-11-27-aiagent-session-not-persisted.md) → [PC-052](problem-classes/PC-052-runtime-board-list-not-the-list-shown.md) |
| `/ai-agent` 主区域空白或顶栏仍写 AI Agent | case [2026-11-02 智能体页空白与旧名](cases/2026-11-02-agent-page-blank-old-name.md) → [PC-021](problem-classes/PC-021-agent-entry-blank-or-old-name.md) |
| 执行记录里 agent 改了文件但 filesChanged 全空（「改了什么」从台账消失） | case [2026-11-02 filesChanged 断链](cases/2026-11-02-fileschanged-persistence-loss.md) → [PC-023](problem-classes/PC-023-todo-fileschanged-persistence-loss.md) |
| 实体落库时间戳 0001-01-01 / 记忆卡片「创建时间 1/01/01」 | case [2026-11-02 记忆时间戳](cases/2026-11-02-memory-timestamp-minvalue.md) → [PC-022](problem-classes/PC-022-xcode-entity-timestamp-default.md) |
| `SocketException (10013)`（`HttpRequestException …以一种访问权限不允许的方式…(host:80)`，直连偶发失败重试即好） | 散例：本机**动态端口段与保留端口段重叠**——`netsh int ipv4 show dynamicport tcp` 实测 10000–64999，而 `show excludedportrange protocol=tcp` 有 38755–39773、50000–50059（Hyper-V/WinNAT）；OS 随机选中保留端口发起 connect 即本地拒绝，**不是服务器/代理/防火墙返回**。处置：管理员 `net stop winnat && net start winnat` 或重启；反复发则 `netsh int ipv4 set dynamicport tcp start=40000 num=9900` 挪开重叠段（2026-10-18 实测 gpustack:80 场景定位）。**2026-11-05 复测**：源端口分配实测=全机递增序列（回环 200 连 18730→18934 逐 +1、0 失败），非逐连接随机；保留段当日漂移至 26471–27421（含 600 连续段）+50000–50059+57814–57913；计数器扫进保留段期间**所有**新出站连接连续失败、扫过自愈。**2026-12-07 归因修正（用户实测：自动更新重启后数小时仍持续报错，推翻「重启时刻=最密集窗口」旧解释）**：重启后的连接突发会瞬间推进端口计数器、且高密度扫段几乎无感；真正的卡段窗口是突发结束后的**低流量涓流期**——计数器每分钟只前进数格，爬穿 600–1100 宽的保留段要几十分钟到数小时，期间所有新出站连接（模型代理请求→502/报错）连续被拒。「手动重启就好」= 重启引发的重连风暴数秒内把计数器冲过保留段（加速逃离，非修复）+ 幸存者偏差（报错时计数器多半已自行爬出）。根治=程序侧爬穿式重试（失败连接也推进计数器，持续重试必然扫出任意保留段；停止条件=尝试数超动态段全宽，物理上界）——`OutboundSocketResilienceHandler` 同日改为 MaxSweepAttempts=60000、20ms 间隔爬穿式重试，替代旧 6 次有界重试。`netsh` 挪动态段/`net stop winnat` 均为环境侧降概率（保留段开机随机漂移，无法断根）；`net stop winnat` 仅清 WinNAT 管理段（50000–50059\*），对 HNS/Hyper-V 登记段（如 25796–26911 簇）无效。**2026-11-21 归档 PC 化修复**：出站侧新增 `OutboundSocketResilienceHandler`（WSAEACCES 有界重试 6 次、150ms×attempt，耗尽抛含 `net stop winnat`/`netsh` 处置指引的中文诊断）接进 `AppBuilder.ConfigureModelProxyHttpClient`；同批实锤自更新代理版本保留步排序溢出（[PC-041](problem-classes/PC-041-update-agent-version-sort-overflow.md)）。**2026-12-07 重试策略重设计**：6 次有界重试只能推进 6 格、跨不过 600–1100 宽的保留段（对应「更新重启后数小时持续报错」实测），改为爬穿式（见上）。
| `dotnet build` CS2012（文件被占用） | 散例：运行实例占用 DLL → 构建到独立输出目录（无守卫需求） |
| 前端 build 预存类型错误（T032） | 散例：非本轮回归，独立修复 |
| `navigator.clipboard` 只读致 vitest 偶发 | 散例：环境缺陷，`Object.defineProperty`/`vi.stubGlobal` |
| `ChatRecordRealLLMTests` 偶发红 | 散例：测试隔离性，TODO 已知 |
| 发布链报 `SAFE_DELETE_BULK_CONFIRM_REQUIRED` / 插件 build 挂 / `emptyOutDir` | case [2026-11-24 发布 zip 被拦截](cases/2026-11-24-release-local-zip-emptyoutdir.md) → [PC-047](problem-classes/PC-047-release-local-zip-emptyoutdir.md) |
| `pnpm install` 报 `ERR_PNPM_ABORTED_REMOVE_MODULES_DIR_NO_TTY` / 清 modules 确认 / 无 TTY 智能终端挂 | case [2026-11-24 无 TTY 确认中断](cases/2026-11-24-release-local-pnpm-nontty-purge-confirm.md) → [PC-048](problem-classes/PC-048-pnpm-install-nontty-purge-confirm.md) |
| `NETSDK1151` / 非自包含 exe 引用自包含 exe / `SelfContained` 条件声明 / build 绿 publish 红 | case [2026-11-24 NETSDK1151](cases/2026-11-24-release-netsdk1151-selfcontained-inference.md) → [PC-049](problem-classes/PC-049-release-updateagent-selfcontained-inference.md) |
| 更新后宿主没起来 / `~/.forgeself/log` 无更新日志 / agent 报 `System.Collections.Specialized` / `ExeName=` exe 轨 | case [2026-11-24 exe 轨未拉起](cases/2026-11-24-update-agent-exe-cleanup-before-restart.md) → [PC-050](problem-classes/PC-050-update-agent-cleanup-staged-before-restart.md)（更新代理日志在 `%LOCALAPPDATA%\ForgeSelf\Logs\`） |

新报错排查后：能归入既有 PC 的补 case；成类的走技能 `problem-class-closure`（P2 归类）；确属一次性环境杂音才允许留在本表当散例。

> 2026-11-13 输入6：PC-011 二次复发归档闭环（案例 [2026-11-13-smart-terminal-output-pipeline-decode](cases/2026-11-13-smart-terminal-output-pipeline-decode.md)，智能终端插件合入重蹈固定码页解码；守卫未逃逸，逃的是红→修复回流 8 天无 owner，见案例 §8）。`pwsh scripts/check-problem-classes.ps1` 重跑（gate-logs/pc-check3.log）：33/33 类扫描完成、PC-011 status=guarded；唯一 FAIL=PC-033 在途批归属（记录不修，该批收口自清）。
