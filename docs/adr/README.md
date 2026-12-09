# ADR 索引与规则（docs/adr/）

ADR（Architecture Decision Record）记录**影响多个任务或长期约束**的架构决策。
单一任务内可逆的实现选择不写 ADR，写在任务的 pilot 工件（`docs/ai/pilot/`）里。

## 何时写 ADR

- 修改 AGENTS.md 契约结构、命令契约映射表、分层规则、公共契约、安全红线
- 破坏性变更公共契约（见 AGENTS.md「公共契约」段）
- 引入跨工程的新模式/新依赖方向
- 推翻既有 ADR

## 文件规范

- 文件名：`NNNN-kebab-title.md`，四位编号递增、不复用、不跳号
- 必备章节：`Status`（Proposed/Accepted/Superseded）/ `Context`（为什么）/ `Decision`（定了什么）/ `Consequences`（代价与收益，含被放弃的备选）
- 被新决策取代时：旧 ADR 的 `Status` 改为 `Superseded by NNNN`，文件保留不删

## 谁有权写

- 任何 agent（impl/review/qa/tl）可以**起草** ADR（Status: Proposed）
- 放行：经 review 通过后置 `Accepted`；tl 在 merge 时确认编号与格式
- 归档：Superseded 由后继 ADR 作者负责标注

## 索引

| 编号 | 标题 | 状态 | 日期 |
|------|------|------|------|
| 0001 | AGENTS.md 收敛为五段契约 + check 门禁 + 基线对表 | Accepted | 2026-11-27 |
| 0002 | Web build 修复：插件源码 vue 模块统一解析到宿主 node_modules | Proposed | 2026-11-30 |
| 0003 | 启动参数协议在常驻实例处理 | Accepted | 2026-12-09 |
| 0004 | 安全红线精确化：区分用户实例与隔离实例 | Accepted | 2026-12-09 |
