# Review

> 阶段：Stage 8｜Reviewer 视角重查 Intent → Spec → Plan → Task → Code → Test → Evidence 全链。
> 结论只报事实；CHANGES_REQUIRED 时须指明回退到哪个阶段。

## 审查八问（逐项回答）

1. **实现是否真正满足 Intent？** PARTIAL。13 处交互、可读回复、模型选择与真实页面主路径已有 Verified 证据；但新后端行为未加载到当前实例，隔离冒烟未通过，不能宣称完整满足。
2. **实现是否符合 Spec？** PARTIAL。前端交互与文档已按 Spec 收口；AC-14 新后端 `Session.Model` 现场读回为 Unknown，AC-15 无 CLI profile 的真实委派未成功，部分 Spec 仍停在代码贯通。
3. **是否超出了 Scope？** PASS。未改数据库实体列、未改宿主视图、未实现 `session.resume` 公共协议、未发布或激活插件；宿主侧仅同步 e2e 选择器与无业务差异的生成声明。
4. **是否修改了不应该修改的文件？** PASS。`docs/04-standards/packaging-upgrade-backup.md` 是当前实例生效规则的真源；`ForgeSelf.Web/components.d.ts` 无内容差异；其余改动属于 AgentHub、其测试、e2e、功能真源和问题类归档。
5. **测试是否覆盖 Acceptance Criteria？** PARTIAL。AgentHub Vitest 32/32、宿主 Vitest 1330/1330、Worker 3/3 已执行；后端新增断言 0 执行，严格真实冒烟失败，AC-14/15 等不能由前端单测替代。
6. **是否存在明显回归风险？** 有。当前运行实例仍是旧后端，外部失败会显示为成功；新后端敏感字段剥离、原子准入、messageId 分段仅有编译和读码证据；Worker stderr/URL 凭据脱敏未专项验证。
7. **是否存在架构不一致？** 有已知边界。OAR 每轮新建并销毁 Worker 会话，与“续接”名称不符；已作为 R2 独立待办，不在本批改公共协议。其余未引入宿主私有依赖或数据库结构变化。
8. **Evidence 是否足以证明任务完成？** 足以证明 BLOCKED，不足以证明完成。Verified/Inferred/Unknown 已分开；没有把编译、旧实例页面或直接 Worker 探针冒充新后端 e2e。

## Requirement Check

PARTIAL

## Scope Check

PASS

## Test Check

PARTIAL

## Architecture Check

PARTIAL

## Risk

L4

## Findings

### Critical

无已验证的源码 Critical。当前阻断集中在运行态与测试执行，不虚构更高级别缺陷。

### Major

1. 后端新增 xUnit 在 `dotnet test`、`dotnet vstest`、手工 testhost 三条入口均于 0 用例执行前抛 `OpenProcess / Win32Exception(5)`；行为结论 Unknown。归属 TODO「AgentHub 本机 Agent 单一路径修复与浏览器复验」。
2. 唯一隔离真实冒烟在 Grok `session.open` 报 `FS_PERMISSION_DENIED / os error 5`，强断言未放宽。归属同一 TODO。
3. 当前开发栈仍加载旧后端：Claude/Grok 真实失败任务被显示并持久化为成功，Grok `Session.Model` 读回 null。源码修复未在该实例生效或验证。归属同一 TODO。
4. OAR 当前 Transport 每轮 dispose/close，续接实际新建 Worker 会话；跨回合保持同一会话与模型需公共协议和生命周期调整。归属 TODO「AgentHub 恢复会话时保持原模型」，R2 另立任务。

### Minor

1. 仓库持久截图缺失，仅有浏览器工具内联截图实读证据。归属主 TODO。
2. 普通 `pnpm run build` 入口异常未解释；显式 Vite 构建通过。归属主 TODO。
3. 首次 Session 500 根因未定位。归属 TODO「AgentHub 刷新后首次会话读取 500」。
4. 401、键盘焦点、reduced-motion，以及 Worker stderr/URL 内嵌凭据脱敏未专项验证。分别归属主 TODO 与 TODO「AgentHub Worker stderr 与 URL 凭据脱敏专项验证」。

## Final Decision

BLOCKED

不得回退为 APPROVED：必须先让新增后端用例真实执行并通过、唯一真实冒烟通过，并在获批激活的新后端实例读回失败结算与 `Session.Model`。gate2/gate3 保持 pending；本批不提交、不发布、不停启杀宿主。
