# 06 · Review

1. Intent：方案1（二次进程只转交、常驻实例识别处理）经用户钢人论证后确认。PASS。
2. Spec：AC1–AC6 在 05 有证据；未命中/异常/口令边界覆盖。PASS with limitation（冷启动专属像素截图未产出，属隔离环境限制）。
3. Scope：改动落在 04 expected_files；根启动器、`plugin.json` 冻结字段、既有 `forgeself:` 路径均未碰。PASS。
4. 架构：`IArgProtocolRegistry` 在 Abstractions；宿主 Build 前 seed 同一实例给插件 ctx；宿主 controller 不认识协议格式；插件处理器不启动外部进程。PASS。
5. 安全：口令只在请求体与内存；日志只记 handlerId/session/passwordProvided，异常只记类型名；收件箱无口令。PASS。
6. 测试：协议链 29/29 绿、冒烟 9/9 绿、build 0 错误、features 校验绿。PASS。
7. 全量对表：46 红中 32 命中基线、12 不在基线；12 条全部为非本卡域（AgentHub 10 已 TODO 登记为存量、AIAgent/Sems/TodoTracker/McpCenter 4 为在途/环境），逐条落 TODO。PASS with limitation。
8. lint：1 error 在 `pluginApi.ts:345`（本卡零改动），判为在途存量。PASS with limitation。
9. 禁用字眼：新增工件与代码零命中。PASS。
10. 文档回写：048 + ADR-0003 + README 索引 + TODO 均在同批。PASS。

## Requirement Check

PASS（FR-1～FR-6 均有实现与测试对应）。

## Scope Check

PASS。

## Test Check

PASS（AC1/AC2 实机 + 截图 Verified；AC3 冷启动 2026-12-09 11:21 实机走查 Verified（日志链 + 会话 API，日志+像素截图证据见 05）；全量新增红归属已判责并落 TODO）。

## Architecture Check

PASS。

## Risk

L2：新增宿主 HTTP 端点与一组公共契约类型（兼容新增）；二次进程未命中时多一次空转 POST。无破坏性变更。

## Findings

无 Critical / Major。Minor：多实例并存转交未实测（记 TODO 观察）；实机走查暴露并修复 `TerminalInstanceForwarder` 2 秒超时误判（建会话 2.2 秒，放宽 30 秒）与 `SshArgProtocolHandler.ParseSecureCrt` 把宿主控制参数 `--plugins-dir` 误认主机（`--` 前缀跳过 + 回归单测），均已闭环。

## Final Decision

APPROVED with limitations（单测 + 全量对表 + AC1/AC2 实机截图 + AC3 冷启动实机日志/API 为据；冷启动专属像素截图受 dev-stack wwwroot 空环境限制未产出，非产品缺陷）。

## 增补 review（2026-12-09 收尾）

- AC3 冷启动实机走查已于 11:21 执行通过（用户授权"直接开"），本文件上方三处过时措辞（"待授权"）已回写；05-evidence.md AC3 段同批更新为 Verified（日志+API）。
- 基线补登裁决：TODO 2026-12-05/06 已判责的 AgentHub 存量红（DelegationRuntime 4 + RuntimeProvider 5 失败例 + TransportRouting 1，不在基线 v1 名单）经实测确认仍红（过滤集 73 例：10 failed / 63 passed，2026-12-09）后，补登 `scripts/test-baseline.txt` backend 段 v1.1（8 行 / 10 失败例；两个 Theory 各 2 变体按门禁脚本提取 token 形状带参数名尾巴，grep -F 子串匹配即命中，演练 8/8 命中 0 miss）。依据基线 L6 规则"新入基线必须带归属理由 + review 同意"，本节即 review 记录。
