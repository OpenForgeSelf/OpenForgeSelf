# 05 Evidence（来源等级：Verified = 实测证据；Partial = 单测覆盖、e2e 受阻待补）

## 实况更新（2026-11-29，实现完成）
- 本卡已从「设计收编」推进到**实现交付**：后端 2 表 + store + 写盘 + 冷恢复（含事件流 hydrate）+ 组合根注入；前端路由写回 + 深链恢复 + G2 守卫单测。
- 测试：`Plugins/AIAgent.Tests` **46/46 全绿**（42 既有零改动 + 3 真 SQLite 集成 + 1 调试探针）；`session.logic.test.ts` **26/26**（含 agentRouteQuery 4 用例）；`AIAgent.csproj` 构建 0 错误；web `npm run build` 通过。
- 真库集成测试（新增性质）曾揪出 3 个单测掩盖的实现缺陷，均已修复：
  1. `ListEvents` 三参 `FindAll` 重载参数错位 → 改单参直查 + 内存按 Seq 排序；
  2. `FindSession`/`UpsertSession` 走实体缓存「miss 不回源」→ store 内统一直查；
  3. 测试侧 XCode 建表按（实体类型×连接名）一次性缓存，换库文件不再重建 → 真库测试共享单临时库。

## 历史核查存档（2026-11-28，实现前）
- 曾止于设计阶段：00-04 五件齐、实现 0 行（worktree `wt-aiagent-session-persist` 无独有提交）；工件随 2026-11-28 提交收编，工作树清理，需求当时未交付。

## AC 覆盖映射（词边界逐条对账）
- AC1 `ListSessions_重启后仍返回会话`：✅ `AgentFacadePersistenceTests` 跨实例用例（两 facade 共享 store，第二个列出第一个创建的会话）+ 真库 `XCodeAgentFacadeSessionStoreTests` Upsert/Find/LoadAll 往返保真。
- AC2 `GetSession_重启后恢复消息与事件`：✅ PersistenceTests 恢复消息/事件用例 + busy→stuck 收敛（FR6）；冷恢复事件流 hydrate 由 AC3 用例逼出缺陷后补齐（快照不含事件列表，事件必经事件表重放）。
- AC3 默认无 DB 写入：✅ store 可选注入（`store=null` 纯内存），既有 42 测试零改动仍绿。
- AC4 `agentRouteQuery` 保留/覆盖/移除 id：✅ `session.logic.test.ts` 4 用例（覆盖既有 query、无 id 新增、null 移除余原样、空 query+null 得空对象）。
- AC5 initialSession → openSession：✅ `AgentAssistant.vue` onMounted 深链恢复：planNumber>0 走 openToolApprovals（PILOT-079 审批恢复），否则 openSession 全量恢复；sessionChanged emit → Page router.replace 写回（不进历史栈）。
- AC6 e2e 冒烟（新建→URL 带 id→刷新恢复→截图）：⚠️ Partial——:7102 宿主被外部发布版进程持锁无法重启（非本卡代码问题），冒烟待宿主可用后补；路由写回/深链恢复语义已由 AC4/AC5 单测覆盖。
- AC7 构建全绿：✅ AIAgent.Tests 46/46、AIAgent.csproj 0 错误、web build 通过。
- AC8 PC-052 逃逸分析 + G2 守卫 + case 归档：✅ G2 = agentRouteQuery 4 用例（26/26 绿）；case/PC 三处索引更新见 `docs/11-troubleshooting/cases/2026-11-27-aiagent-session-not-persisted.md` 与 PC-052 台账。
