# Review — 工具调用目的 `_purpose` 审计

## 核对

- 变更面：14 文件（Abstractions 2 + 测试 2 + AIAgent 后端 4 + AIAgent 前端 4 + McpCenter 2），与 mini-task Allowed 边界一致。
- 架构：单源 helper 放 Abstractions（AIAgent 与 McpCenter 均可引用，与 ToolExecution 同层）；注入点选「暴露出口」（循环 + 网关 + list_tools）而非逐工具改定义——未来新工具自动带上，无遗漏面。
- 兼容性：`ToolExecution.Purpose` 为可选新增，无破坏；`_purpose` 下划线前缀与业务参数键空间隔离，工具自带同名键时注入方让位。
- 独立逻辑隔离：日志记原始入参（审计事实完整），执行参数剥离（目标工具不收该键、参数守卫不误报）——审计与执行解耦。
- 风险评估：L1。全部为兼容性新增 + 可选路径，剥离失败不影响工具执行。
- 合规：中文注释 ✓；未绕过门禁（走 Pilot 工件链提交）✓；未碰公共契约破坏性字段（plugin.json 冻结字段、SessionEvent record 结构未动）。

## Final Decision

APPROVED——单源注入/剥离设计干净，验证齐全（21 新用例 + 80 回归 + 311 前端全绿），可提交。
