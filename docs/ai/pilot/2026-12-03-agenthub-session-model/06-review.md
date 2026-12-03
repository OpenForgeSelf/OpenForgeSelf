# 06 Review — 会话模型回写

## 九问

1. **需求覆盖**：用户要求「模型应拿得到而不是未记录」——未选模型时于会话存活期读取运行时模型并落库，AC1–AC5 全部有证据。✅ Verified
2. **非目标守住**：未改实体列、DTO、前端、发布链；未提交/停启宿主。✅ Verified（`git status` 仅既有工作区改动）
3. **契约一致**：`AgentHubSession.Model` 列既有；DTO 已透出 `e.Model`；未新增字段。✅ Verified
4. **边界**：空 key/空模型/会话不存在/非对象/无 model 值/异常均降级返回；显式模型优先；单次运行只写一次。✅ Verified（守卫）/ Inferred（真实超时形态）
5. **并发正确性**：静态部分更新只动 Model+UpdateTime，测试证明 Generation/LastTaskId/Status 不被回退；双缓存失效。✅ Verified
6. **性能**：仅在会话生命周期内加一次（最多两次）`session.status` 读取；失败立即降级。✅ Inferred（无基准测量，未新增进程）
7. **安全**：不新增外部输入面；模型值随会话列表返回（既有字段）；日志不打印凭据。✅ Verified（读码）
8. **可维护性**：解析集中 `ReadReportedModel`，写入集中 `FillModelIfEmpty`；两处调用点带注释说明必须在 dispose 前。✅ Verified
9. **证据完整**：红灯/绿灯日志、构建日志、命名空间基线、同类扫查表均已落盘；运行实例效果与历史回填标 Unknown/不可行。⚠️ 已如实标注

## 发现的问题

| 级别 | 问题 | 处置 |
| --- | --- | --- |
| Minor | 既有 10 项命名空间失败（上一轮遗留期望差异） | 记 TODO（P2，来源:本次修复），不擅自改期望 |
| Minor | 测试 SessionKey 前缀曾超 40 字符列限 | 已缩短前缀（2~3 字符），复跑无长度异常 |
| Info | 运行实例未验证新后端 | 宿主重启被禁止；待用户更新后只读复验 |

## 问题类归档

- 新建 case `docs/11-troubleshooting/cases/2026-12-04-agenthub-session-model-not-recorded.md`（11 节）。
- 新建 PC-056「运行时报告的会话元数据未落库 / 折叠对象形状未解析」：`docs/11-troubleshooting/problem-classes/PC-056-runtime-metadata-not-persisted-folded-shape.md`。
- 三处索引已更新：`problem-classes/README.md`（tags 检索表 + 台账总表）、`cases/README.md`、`index.md` 速查行。
- 与既有 PC 的关系：PC-039（Mock 静默改道/会话模型快照缺失）属宿主 AIAgent 模型解析；PC-013（静默降级）属上游空响应；本条是「运行时已报告、后端从未落库」的独立类，不并入。

## 重构提案

R0（不重构）。写入路径已收敛为 `AgentSessionManager.FillModelIfEmpty` 单点，读取集中在 `ReadReportedModel`；进一步抽象（如统一的 `SessionStatusDecoder`）目前只有一个消费者，按最小改动原则不做。若后续出现第二个「运行时元数据回写」需求（如 usage/cwd），再评估 R1 抽取折叠对象解码器。

## 悬空教训（必须为空）

- 无。

## Final Decision

APPROVED（源码级）。运行实例效果与历史会话回填为已知 Unknown/不可行，已在 05 显式说明；不阻断源码修复成立，但不得在汇报中声称「页面上已看到模型」。
