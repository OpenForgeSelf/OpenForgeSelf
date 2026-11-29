---
id: 2026-11-27-aiagent-session-not-persisted
title: AI Agent 会话与消息只存内存，刷新或宿主重启后全部丢失
pc: PC-052
severity: P1
evidence: Verified
---

# case：AI Agent 会话不持久化（2026-11-27）

## 现象

`/ai-agent` 助手页的会话列表、消息现场、事件流全部只存在于 AgentFacadeService 的内存集合：刷新页面列表还在（同一进程内存），但宿主重启后全部消失；带 `id` 的深链在重启后打不开会话。列表页声称「会话记录」，下一步查询（重启后）却不再返回那一份——违反 PC-052 不变量。

## 时间线

- 2026-11-26 PC-052 首例修复覆盖「同一请求周期内的列表/详情/深链一致性」：信封解开、状态映射、深链打到当前导出页、待批计数。
- 首例的守卫（G1 三份测试 + 深链参数）没有覆盖「跨进程/跨刷新的数据存续」维度——所有验证都在单进程内存态完成。
- 2026-11-27 会话持久化卡立项时确认：AgentFacadeService 实现 0 行持久化（`git log` + 代码勘察证实），会话真源从未落库。
- 2026-11-29 实现会话持久化：新增 `AgentSession` / `AgentSessionEvent` 两表（XCode，SQLite），`IAgentFacadeSessionStore` 接缝 + `XCodeAgentFacadeSessionStore` 实现，Create/Post/Delete/Append 四路写盘，冷恢复重建会话现场 + 事件流 hydrate，busy→stuck 收敛。
- 实现期真 SQLite 集成测试揪出 3 个内存测试掩盖的缺陷：`FindAll` 三参重载参数错位查出空实体、实体缓存「miss 不回源」脏读、XCode 建表一次性缓存导致换库不建表。
- 验证：AIAgent.Tests 46/46（含 3 真 SQLite 集成）、session.logic.test.ts 26/26（含 agentRouteQuery G2 守卫 4 用例）、构建 0 错误。

## 逃逸分析

首例修复把「列表不是声称的那份」的可测面锁定在**单次响应内**（信封形状、过滤口径、计数口径），而本例违反的是**时间维度**的同一条不变量：数据在下一步查询（下一次刷新/下一次进程）仍应返回。当时的传感器（S1-S3）全部运行在单进程内存态，对「存续」零覆盖；e2e 冒烟也没有「重启宿主再查列表」这一步。守卫盲区不是实现遗漏，而是不变量被理解窄了。

## 修复

- 会话真源落 AIAgent 插件库 2 新表；store 失败 Warn 不上抛（不阻断会话运行），读路径按空结果 + 日志给出错误原文。
- G2 守卫升级（本例登记）：`session.logic.test.ts` agentRouteQuery 4 用例锁路由写回口径；`AgentFacadePersistenceTests` 6 用例锁跨实例（=模拟重启）数据存续与纯内存降级；`XCodeAgentFacadeSessionStoreTests` 3 用例锁真 SQLite 往返。
- e2e「重启宿主再查」步骤待宿主可用后补进冒烟（守卫盲区补全项）。
