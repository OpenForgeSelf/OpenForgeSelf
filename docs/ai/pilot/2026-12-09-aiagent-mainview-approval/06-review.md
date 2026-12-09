# Review — 智能体主视图切新版 + 审批内联 + 迁移

## 核对

- 变更面：12 文件（AIAgent 插件 9 + 宿主 3），与 mini-task Allowed 边界一致；check-features.mjs 按行部分暂存，未混入另一卡（arg-protocol-registry）的 ArgProtocol deny 行。
- 契约核对：plugin.json 冻结字段（Id/EntryAssembly/EntryType/Permissions/frontend.entry）未动，`frontend.views` 不在冻结清单，无需 ADR；宿主 SSOT（features.ts）双向同步，check:features 绿。
- 风险评估：L1 可接受——旧三栏经 `?view=classic` 保留，归档/Agent 管理等旧版独有能力有兜底；e2e 基础 3 条已对齐新视图，无陈旧断言遗留。
- 决策记录：审批内联根因是 openSession 不拉 pending（非后端缺失），纯前端补齐；审批走查须用默认挂载的高危工具（AgentDefaultToolScope 刻意不挂 run_terminal_command，曾致 mock 规则 21 审批永不触发，根因已记 mock-model 技能与问题日志）。
- 合规：中文注释 ✓；静态样式全走 `--el-*` token ✓；未绕过门禁 ✓。

## Final Decision

APPROVED——验证齐全（单测/e2e/SSOT/lint/实机截图五证），可提交。
