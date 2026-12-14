# 问题类台账（Problem Classes）

> **本目录是「这类事为什么会再犯、怎么防」的唯一真源索引**；pilot 工件回答「任务做到哪了」，此处回答「问题被归类了吗、守卫在守吗」。
> 模板与 front-matter schema 单一来源 = `docs/18-templates/postmortem/problem-class.tpl.md`；流程（何时建档、如何扫查/上浮）= 技能 `.agents/skills/problem-class-closure/`。
> 机器校验：`ForgeSelf.Api.Tests/ProblemClassRegistryTests.cs`（守卫的守卫：台账完整性/悬空引用/路径存在性）+ `scripts/check-problem-classes.ps1`（签名扫描，pre-commit/CI 触发）。

## 按 tags 检索（设计/修复前先查这张表）

| 触碰区域 | 必查 PC |
|---|---|
| 插件间契约 / ctx.Register / ctx.Get / Abstractions 接口 | PC-001, PC-005, PC-034 |
| 插件 DI 服务构造注入（IContext vs IServiceProvider）/ 子容器 / 宿主契约恒 null / 424 宿主模块不可用 | PC-034 |
| `/api/**` 鉴权、前端请求代码 | PC-002 |
| 插件持久库 / XCode 连接名 / 升级迁移 | PC-003 |
| Agent 委派 / 状态回报 / 进程生命周期 | PC-004 |
| 写/改 *.ps1 脚本、发布链路 | PC-006 |
| 本地起前后端 / 端口 / dev 环境 / 根 `pnpm dev` 入口 | PC-007 |
| 对外协议客户端（MCP 传输/第三方 API 封装）/ 端点响应 data 与前端契约 | PC-008 |
| fetch 封装/DELETE 类 204 端点/前端 JSON 解包 | PC-002, PC-009 |
| stdio 拉起外部进程（npx/uvx 等 shim）/消息帧型/服务器沉默不回 | PC-010 |
| 起子进程消费 stdout/stderr（终端命令/CLI 集成/服务探活）/中文乱码 U+FFFD | PC-011 |
| 设置页 AI 提供方编辑表单受容器裁切 / 编辑未以视口级弹窗显示 | PC-012 |
| AIAgent 执行入口 / 模型解析 / Run 恢复 / IChatCompletion（IM 网关）/ 上游空响应 | PC-013 |
| XCode 测试夹具 / 测试 ctor 连接串 / 全量联跑缺表吞行 | PC-014 |
| 测试改进程级全局单例 / Config Provider.FileName / 顺序耦合假 flaky / save-restore | PC-054 |
| 流式工具调用分片消费 / UnifiedStreamChunk.DeltaToolCall / 会话历史空名调用 | PC-015 |
| 出站 `/v1/responses` 流式事件 / `response.output_text.delta` / item_id / `text part … not found` | PC-016 |
| 工具 ParametersJsonSchema / 工具注册契约 / 万能工具网关按名调用 | PC-017 |
| 工具/端点报 success 但副作用未落定（写盘/终态/写库） | PC-018 |
| flex/grid 子项尺寸约束双面：shrink 面压缩裁切/残行 + min-width 面长文本撑破挤压分栏 | PC-019 |
| 插件新增第三方 NuGet / 插件控制器构造函数 | PC-020 |
| 智能体顶栏旧名 / 主区域空注释 / 兜底路由把插件路径判成冲突 | PC-021 |
| XCode 实体直插时间戳 / CreatedAt / UpdatedAt / 0001-01-01 | PC-022 |
| 执行记录文件清单 / ToolCallsJson 提取 / 双编码 JSON / 留痕参数面 | PC-023 |
| UI 主题 / 暗色对比度 / primary light-N / 选中行·标签·横幅 | PC-025 |
| 主题跟随系统 / light-dark 实际主题枚举 / 第三主题选项 / 主题持久化迁移 | PC-051 |
| 插件前端类名 / 宿主 Tailwind 工具类 / table display / 表头内容错列 | PC-026 |
| JSON 序列化 / 中文转义 \uXXXX / Encoder / System.Text.Json 写出路径 | PC-027 |
| 对外别名 PublicAlias / 网关 model 解析 / Responses 把别名发给上游 | PC-028 |
| ChatTurn 请求头 JSON / 长度限制 1000 字符 | PC-029 |
| LLM 网关旁路落库 / SQLite 重建表挡住响应 | PC-030 |
| 流式 Responses usage 三字段为 0 / 未向 Chat 上游要 include_usage | PC-031 |
| 非流式 Responses 格式错误 / message 缺 id / output_text 缺 annotations | PC-032 |
| 出站请求 tool_choice 与 tools 从属关系 / 同协议直通透传 / BadRequestError tool_choice must be set | PC-033 |
| 设置页「测试连接（选定模型）」探针 / 成功判据 / 回复内容关键词校验 | PC-034 |
| 会话起始目录 ~ 占位符 / startDir 解析 / 工作目录报错泄露宿主路径 | PC-035 |
| 终端会话 cwd 跟踪 / cd 后目录不更新 / cmd 包裹命令与标记协议 / shell kind 新增 | PC-036 |
| OAR prompt 结算 / installation 诚实 / 假 bundled / 短 sleep Exit | PC-037 |
| Mock 配置 400 无感 / resume 被默认模型接管 | PC-039 |
| planned 模式恒回退且无解释（组合根可选参静默漏装配） | PC-040 |
| 计划任务第一次发送就把用户原文当成可确认计划 | PC-058 |
| submit_plan 已调用仍回退 / steps 是 JSON 字符串 / 规划回合先调了别的工具 | PC-059 |
| 主题浮层面/弹窗底与页面底不同族 / 亮暗两态表面 token 供给 | PC-044 |
| 插件前端 SFC 用 EP 组件 / el-* 未显式 import / 预编译产物缺件 | PC-045 |
| EP 组件自定义 class 覆盖样式 / `.x-dialog .el-dialog` 后代死规则 | PC-046 |
| 插件 web 构建报 `SAFE_DELETE_BULK_CONFIRM_REQUIRED` / 发布链首插件挂 / `emptyOutDir` | PC-047 |
| 发布链 `pnpm install` 报 `ERR_PNPM_ABORTED_REMOVE_MODULES_DIR_NO_TTY` / 清 modules 确认 / 无 TTY 智能终端挂 | PC-048 |
| 运行实况列表 / 来源详情信封 / 深链是否打到当前页面 | PC-052 |
| 任务结果截断 / 历史事件包装 / 流式分片 / 可读回复丢失 | PC-055 |
| 会话元数据（模型）显示「未记录」/ 运行时 `session.status` 折叠对象 / 存活期回写 | PC-056 |
| 智能终端 `st_list_sessions` 为空 / `会话不存在` / PTY id 与命令闸不同步 | PC-057 |
| `No service for type 'ISmartTerminalV2' has been registered` / `插件服务已卸载: ISmartTerminalV2` / 热重载后工具解析失败、页面仍在 | PC-060 |

## 台账总表

| id | 标题 | status | 守卫 | 复发计数 | 档案 |
|----|------|--------|------|----------|------|
| PC-001 | 跨插件契约只进 IServiceCollection、未进共享表 | guarded | G1+G2 active（G4 提案） | 1 | [PC-001](PC-001-cross-plugin-contract-shared-table.md) |
| PC-002 | 后端加鉴权、前端裸 fetch 未同步带 token | guarded | G3×2 active + e2e 实例 | 1 | [PC-002](PC-002-auth-frontend-bare-fetch.md) |
| PC-003 | 插件库连接名未登记 PluginDbs → 升级丢数据 | guarded | G2 active | 1 | [PC-003](PC-003-plugin-db-unregistered-data-loss.md) |
| PC-004 | Agent 成功回报 ≠ 进程真实退出（**候选，待定性**） | open | none（TODO+期限 2026-12-31） | 0 | [PC-004](PC-004-agent-report-vs-process-terminal-state.md) |
| PC-005 | 插件执行体构造期 eager 解析宿主 provider | guarded | G1+G2 active（PILOT-062 修复批） | 1（逃逸：10-08 同族未建 PC） | [PC-005](PC-005-plugin-eager-provider-resolve.md) |
| PC-006 | PowerShell 5.1 编码/BOM/码页（**范例 PC**） | guarded | G2 active（RepositoryScriptTests） | 0（守卫后未复发） | [PC-006](PC-006-powershell-51-encoding.md) |
| PC-007 | 手敲命令起前后端静默陷阱（**范例 PC**） | structural | G4 active（dev-stack.ps1）+ G2 active（RepositoryScriptTests） | 1（2026-11-16 根开发入口隔离缺口） | [PC-007](PC-007-manual-dev-launch-silent-trap.md) |
| PC-008 | 外部 MCP 协议客户端侧合规缺失（clientInfo/initialized/会话头/端点 data 契约） | guarded | G1+G2×3+G3 active（修复批 2026-10-17） | 0 | [PC-008](PC-008-mcp-external-client-protocol.md) |
| PC-009 | HTTP 封装成功路径无条件 res.json()，204/空体解析崩溃被 catch 吞成无操作 | guarded-partial | G1+G3 active，G2 planned（TODO，expires 2026-12-31） | 1 | [PC-009](PC-009-http-204-empty-body-json-parse.md) |
| PC-010 | stdio 外部进程启动与消息帧协商脱节（Windows shim/双帧协商/null params 沉默） | guarded | G1+G2×3+G3 active + e2e 零容忍用例（修复批 2026-10-18） | 0 | [PC-010](PC-010-mcp-stdio-launch-and-framing.md) |
| PC-011 | 子进程输出固定码页解码（GBK↔UTF-8 双向毁；裁决器单点 ProcessOutputText） | guarded | G1×2+G2+G3 active（修复批 2026-10-22，PILOT-073；11-15 补怀疑门+撞车形态测试） | 2（复发：11-13 插件合入重蹈拦红；**逃逸：11-15 合法 UTF-8 偶合 ANSI 入运行时**，启发式语义盲区，见案例） | [PC-011](PC-011-process-output-fixed-codepage-decode.md) |
| PC-012 | 设置容器内的提供方编辑未使用视口级弹窗 | guarded | G1 active | 0 | [PC-012](PC-012-settings-provider-edit-container-clipping.md) |
| PC-013 | 模型选择静默降级 + 上游空响应当成功 | guarded | G1+G2×2 active | 1（复发：10-30 IM 网关入口未接链；逃逸：041 门禁未覆盖空流） | [PC-013](PC-013-silent-model-fallback-empty-response.md) |
| PC-014 | 测试 ctor 手搓 DAL.AddConnStr 换库（Reset 换 Database + 会话残留 → 吞行/吞表） | guarded | G2 active（XCodeTestFixtureIronRuleTests） | 0 | [PC-014](PC-014-test-ctor-rebind-connstr.md) |
| PC-015 | 流式工具调用分片被逐片当完整调用（空名调用毒化会话） | guarded | G1+G3 active（修复批 2026-10-29） | 0 | [PC-015](PC-015-maf-stream-toolcall-fragment.md) |
| PC-016 | 出站 Open Responses 文本增量缺 item_id / 未先登记 text part | guarded | G2 active | 1 | [PC-016](PC-016-responses-outbound-delta-item-id.md) |
| PC-017 | 工具 ParametersJsonSchema 重复键少闭合括号，该工具经网关任何调用全挂 | guarded | G2 active（ToolSchemaJsonGuardTests） | 0 | [PC-017](PC-017-tool-schema-json-duplicate-key.md) |
| PC-018 | 执行体报 success 但真实副作用未落定（write_file 零落盘） | guarded | G2 active（FileToolsWritePersistTests） | 0 | [PC-018](PC-018-tool-success-without-side-effect.md) |
| PC-019 | flex/grid 子项尺寸约束双面：shrink 面（缺 flex-shrink:0 压扁/残行；max-height 无 overflow 叠画）+ min-width 面（超宽内容缺 min-width:0 撑破分栏，短种子走查不可见） | guarded | G2 active ×2（ai-agent AC-9 几何锁 + im-gateway 压力几何锁） | 1（10-31 IM 网关 min-width 面复发；先发例 10-26 Home 建档前） | [PC-019](PC-019-flex-shrink-column-compression.md) |
| PC-020 | 插件依赖在宿主加载期解析不到（NuGet 未进 bin，或控制器构造注入宿主契约） | guarded | G2 active（PluginLoadDependencyGuardTests） | 2 | [PC-020](PC-020-plugin-dependency-unresolved.md) |
| PC-021 | 智能体入口顶栏仍用旧名，或主区域因兜底路由被判冲突而空白 | guarded | G1×2 active | 1 | [PC-021](PC-021-agent-entry-blank-or-old-name.md) |
| PC-022 | XCode 实体直插漏赋时间戳字段，落库为 0001-01-01 缺省值 | guarded | G1 active（MemoryTimestampGuardTests） | 0 | [PC-022](PC-022-xcode-entity-timestamp-default.md) |
| PC-023 | 执行记录 filesChanged 断链：自动留痕无参数 + 双编码 JSON 裸正则永不命中 | guarded | G1 active（BuiltInFilesChangedPersistenceTests） | 0 | [PC-023](PC-023-todo-fileschanged-persistence-loss.md) |
| PC-024 | 前端轮询面错误处理缺失：静默吞 404（终态错误继续轮询）/ 无 catch 裸抛反复 toast / 终态分支只 return 不收敛 | guarded | G2 active ×2（e2e dead-session restored：banner 一次 + 3s 零新增 404；sems stop-feedback.spec：404+运行中核对收敛/瞬态维持轮询） | 1（2026-11-23 sems 停止无反馈：404+运行中只 return 永不收敛→停止链路无可区分反馈） | [PC-024](PC-024-frontend-poll-error-handling.md) |
| PC-025 | 暗色主题 primary light-N 明暗倒置，主色浅底上的文字不可见 | guarded | G2 active（token vitest）+ G1 active（db-admin e2e 亮暗对比度） | 0（前案 2026-10-15 IM 网关暗色对比度未立 PC，按逃逸分析处理） | [PC-025](PC-025-dark-theme-token-contrast.md) |
| PC-026 | 插件语义类名与宿主 Tailwind 工具类同名，table 被改成 display:grid 致表头/内容错列 | guarded | G2 active（class vitest）+ G1 active（db-admin e2e display/对齐）+ G3 签名 | 0 | [PC-026](PC-026-plugin-class-tailwind-collision.md) |
| PC-027 | JSON 写出路径未声明非 ASCII Encoder，System.Text.Json 默认把中文转义成 \uXXXX | guarded | G2 active（JsonNonAsciiEscapingGuardTests 源码扫描）+ G1 active（ForgeJson 行为锁） | 1（2026-11-09 外层第三方 SDK 传输层；**非逃逸**——新暴露面，G2 范围=仓内源码，第三方内部不可达，见 PC-027 §6） | [PC-027](PC-027-json-nonascii-default-escaping.md) |
| PC-028 | 网关入口各自解析模型名，对外别名只在部分入口换成上游 id | guarded | G1+G2 active（AIModelFeatureTests） | 0 | [PC-028](PC-028-gateway-alias-not-substituted.md) |
| PC-029 | ChatTurn 整包请求头/响应头 JSON 被 1000 字校验拒绝 | guarded | G1 active（ChatTurnServiceTests） | 0 | [PC-029](PC-029-chatturn-header-json-length.md) |
| PC-030 | LLM 网关旁路落库被 await，SQLite 重建或记录失败挡住客户端响应 | guarded | G1+G2 active | 0 | [PC-030](PC-030-llm-audit-blocks-response.md) |
| PC-031 | 流式 Responses 转 Chat 未请求 usage，三个 token 字段落成 0 | guarded | G1 active | 0 | [PC-031](PC-031-responses-stream-usage-not-requested.md) |
| PC-032 | 非流式 Responses 回包缺 message.id 与 output_text.annotations，AI SDK 判格式错误 | guarded | G1 active | 0 | [PC-032](PC-032-responses-nonstream-shape.md) |
| PC-033 | 出站 tool_choice 无 tools 未丢弃 → 上游 400（BadRequestError） | guarded | G1×2+G2×4 active（含 pipeline 咽喉点守卫） | 0 | [PC-033](PC-033-tool-choice-without-tools.md) |
| PC-034 | 测试连接探针判据绑定回复关键词 → 有效回复误判失败（假阴性） | guarded | G1 active（AIProviderTestConnectionReplyGuardTests） | 0 | [PC-034](PC-034-probe-keyword-false-negative.md) |
| PC-034 | 插件 DI 构造服务经子容器解析宿主/跨插件契约恒 null | guarded | G1+G2 active（allowlist 空账） | 0 | [PC-034](PC-034-plugin-di-service-host-contract-miss.md) |
| PC-035 | 会话起始目录占位符（~）未解析，报错拼接解析路径泄露宿主进程目录 | guarded | G1 active | 1（延期债到期：11-13 分诊 TODO、11-15 实测命中） | [PC-035](PC-035-tilde-startdir-unresolved-info-leak.md) |
| PC-036 | cmd 会话执行后 cwd 采集缺失（交互式 %VAR% 解析期展开 + 响应无 cwd + 前端不回写） | guarded | G1 active（真实 cmd 进程集成测试） | 0 | [PC-036](PC-036-cmd-session-cwd-capture-missing.md) |
| PC-037 | OAR 无证据即 available/Succeeded | guarded | G1×2+G2 active | 0 | [PC-037](PC-037-oar-honesty-without-evidence.md) |
| PC-039 | Mock 提供方静默改道 / 会话模型快照缺失 | open | G1 失守待重建 | 0 | [PC-039](PC-039-mock-provider-silent-divert.md) |
| PC-040 | 组合根构造可选参省参漏装配（静默 null 依赖） | open | G1 失守待重建 | 0 | [PC-040](PC-040-composition-root-arg-omission.md) |
| PC-041 | 版本目录名第 4 段为 10 位时间码，[version]/System.Version 分量解析抛 OverflowException（更新保留步误报失败） | guarded | G1 active（RepositoryScriptTests 三处同源守卫 + UpdateAgentCore 单测） | 0 | [PC-041](PC-041-update-agent-version-sort-overflow.md) |
| PC-042 | 行内布局 hover/focus 显形图标未预留槽位，display 切换致宽度跳变 + 相邻元素位移（页签 +22px 实测） | guarded | G1 active（TopNavbar 图标槽常驻预留守卫 4 条） | 0 | [PC-042](PC-042-hover-reveal-width-jump.md) |
| PC-043 | 跨平台脚本平台短路缺失：Windows 上 POSIX 探测抢跑（bash test -x 收 Windows 路径恒 false → postinstall 恒败 → 发布链 install 全挂） | guarded | G2 active（RepositoryScriptTests 平台短路先于 bash 分支顺序断言） | 0 | [PC-043](PC-043-crossplatform-shortcircuit-before-posix.md) |
| PC-044 | 主题浮层面 token 只在暗块接管、亮块漏配，亮暗两态供给不对称（弹窗白底与内容区不统一） | guarded | G2 active（表面 token 接管 vitest）+ G3 active（主题文件签名） | 0 | [PC-044](PC-044-theme-overlay-surface-asymmetry.md) |
| PC-045 | 插件前端 SFC 用 EP 组件未显式 import，独立预编译产物下组件缺失 | guarded | G2 active（plugin-ep-import vitest 静态扫查） | 0 | [PC-045](PC-045-plugin-ep-explicit-import.md) |
| PC-046 | EP 组件自定义 class 落组件根元素，`.x-dialog .el-dialog` 后代选择器死规则不生效 | guarded | G3 active（check-problem-classes 签名×2） | 0 | [PC-046](PC-046-ep-custom-class-composite-selector.md) |
| PC-047 | 插件 web 构建 `emptyOutDir:true` 触发沙箱 safe-delete 批量删除守卫，本地发布链首插件即中断 | guarded | G2 active（ProblemClassEnumerationTests 枚举全部插件 config）+ G3 签名 | 0 | [PC-047](PC-047-release-local-zip-emptyoutdir.md) |
| PC-048 | 发布链 pnpm install 依赖 TTY 确认，无 TTY 清 modules 提示直接 abort 中断发布 | guarded | G2 active（ProblemClassEnumerationTests 断言 install 带 confirmModulesPurge=false）+ G3 签名 | 0 | [PC-048](PC-048-pnpm-install-nontty-purge-confirm.md) |
| PC-049 | 被宿主引用的 exe 条件式声明 SelfContained 求值失效 → SDK 推断自包含 → NETSDK1151 阻断 publish | guarded | G2 active（ProblemClassEnumerationTests 断言无条件显式 false）+ G3 签名 | 0 | [PC-049](PC-049-release-updateagent-selfcontained-inference.md) |
| PC-050 | 更新代理 exe 轨先删 staged（=自身 DOTNET_ROOT）再重启，BCL 加载失败宿主未拉起 | guarded | G2 active（ProblemClassEnumerationTests 断言 restart 早于 cleanup）+ G3 签名 | 0 | [PC-050](PC-050-update-agent-cleanup-staged-before-restart.md) |
| PC-051 | 跟随系统被建模成独立主题值与第三主题选项 | guarded | G1 active（theme/store/settings/appearance 三处守卫） | 0 | [PC-051](PC-051-theme-follow-system-as-third-mode.md) |
| PC-052 | 运行实况或来源页读到的列表，不是接口注释和页面所声称的那一份 | guarded | G1 active（信封、阻塞计数、扫描留在当前列表）+ G2 active（会话数据存续、真库往返、路由写回） | 1 | [PC-052](PC-052-runtime-board-list-not-the-list-shown.md) |
| PC-053 | 测试含「不抛即过」隐式断言，机械守卫判为空断言 | guarded | G1 active（check-agents-md.sh ② 段全仓空断言扫描） | 0 | [PC-053](PC-053-implicit-assertion-test.md) |
| PC-054 | 测试改写进程级全局单例（Config Provider.FileName）不还原不隔离，跨用例泄漏成顺序耦合假 flaky | guarded-partial | G1 active（SharedGlobalStateCollectionGuardTests：UnifyAllConfigFiles 测试调用方必挂集合；基础设施 ModuleInitializer 豁免） | 0 | [PC-054](PC-054-test-global-singleton-state-leak.md) |
| PC-055 | 任务结果投影丢弃可恢复的真实回复 | guarded | G1 active（真实旧事件形状回归） | 0 | [PC-055](PC-055-readable-reply-evidence-projection.md) |
| PC-056 | 运行时报告的会话元数据未落库（折叠对象未解析） | guarded | G1×2 active（真实 Worker 回归 + 写库语义守卫） | 0 | [PC-056](PC-056-runtime-metadata-not-persisted-folded-shape.md) |
| PC-057 | 同一终端会话 id 在列表、执行、读输出三接口间不同步 | guarded | G1 active（PTY 真终端三工具一致性） | 0 | [PC-057](PC-057-terminal-session-registry-split.md) |
| PC-058 | 计划任务在模型规划完成前把用户原文当成可确认计划 | guarded-partial | G1 active（发送不得发布 plan.proposed）+ S1 签名 | 0 | [PC-058](PC-058-planned-raw-text-before-llm.md) |
| PC-059 | submit_plan 已调用但参数形状不合 schema 时被当成没收到计划 | guarded | G1 active（扁平 steps 字符串必须收下）+ G3 active（trust.facade-contract）+ S1 签名 | 0 | [PC-059](PC-059-submit-plan-shape-rejected.md) |
| PC-060 | 热重载后插件服务仍按宿主启动时的类型身份解析 | guarded | G1 active（四个 st_* 工具）+ G2 active（实时目录优先且宿主服务仍可解析） | 0 | [PC-060](PC-060-plugin-service-stale-type-after-reload.md) |

## 悬空检查（每次新增/更新 PC 后核对；Registry 测试自动兜底）

- [ ] 每个 PC 的 `guards` 至少一项 `status: active`，或 `path: none` 时带 `todo`（逐字可在 `TODO.md` 检索到）+ `expires`；
- [ ] 每条 case 的 `pc:` 指向存在的 PC；PC `cases:`/`recurrences:` 反向指向存在的 case 文件；
- [ ] PC `signature`/`guards` 引用的 `path` 文件真实存在；
- [ ] 各 pilot 07 报告「悬空教训清单」为空（新模板节），历史 07 的散文式「下一步建议」不强制迁移、新增必查。

## 状态语义

`open`（未守卫）→ `guarded-partial`（有实例守卫缺类级）→ `guarded`（类级守卫 active）→ `structural`（重构使错误不可表达，G4）。复发计数 = `recurrences` 长度：**≥2 强制 G2，≥3 强制评估 G4**（规则本体见技能 SKILL.md 决策逻辑，此处不复述）。
