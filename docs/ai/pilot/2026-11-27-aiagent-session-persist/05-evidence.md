# 05 Evidence（来源等级：Partial = 设计件产出实测；实现面无证据）

## 实况声明（Verified，2026-11-28 工作树核查）
- 本卡止于**设计阶段**：00-04 五件齐（00 仓库理解 6527B / 01 intent 2493B / 02 spec 14207B / 03 plan 12603B / 04 task 5625B，最后修改 2026-11-27 15:20）。
- **实现 0 行**：worktree `wt-aiagent-session-persist` 分支 `feat/aiagent-session-persist` 无任何独有提交（`git log main..feat/aiagent-session-persist` 为空，HEAD = e6b1950b 旧 main 头）；工作区唯一改动 = 本 pilot 文档目录（未跟踪）。
- 04-task expected_files 所列 12 个落点（AgentSession/AgentSessionEvent 实体、XCodeAgentFacadeSessionStore 等）均未创建。
- 处置：工件随本提交收编进主线 docs/ai/pilot/，工作树随后清理；需求（会话持久化 + 深链恢复）未被本卡交付。

## AC 覆盖映射（声明式，无实现证据）
- AC1、AC2、AC3、AC4、AC5、AC6、AC7、AC8 全部**无对应实现证据**——02 规格与 03 计划仅完成设计评审，未进入编码，本节如实登记空覆盖。
- 后续若重启该需求，应以 02/03 为输入新建卡，不复活本工作树。
