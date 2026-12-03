---
feature: 032
risk: { level: L2, triggers: ["Plugins/AgentHub/Services/OarTransport.cs", "Plugins/AgentHub/Services/AgentSessionManager.cs"], raised_by_agent: false }
gate1: { mode: user, at: 2026-12-03T23:00, ref: "用户直接指令：模型未记录应可拿到" }
gate2: { mode: user, at: null, decision: null }
gate3: { mode: agent, at: null }
expected_files:
  - Plugins/AgentHub/Services/OarTransport.cs
  - Plugins/AgentHub/Services/AgentSessionManager.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/OarTransportTurnSettleTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubSessionManagerTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubRuntimeProviderTests.cs
  - ForgeSelf.Api.Tests/Plugins/AgentHub/AgentHubTransportRoutingTests.cs
rollback: 还原 OarTransport 两处回写与 FillModelIfEmpty，删除新增测试
writeback: { feature_doc: pending, reason: "待闸门2 后同步 032-agent-hub 与 ui-design-brief" }
---

# 04 Task

## Allowed

- 修改 `Plugins/AgentHub/Services/OarTransport.cs`、`Plugins/AgentHub/Services/AgentSessionManager.cs`。
- 修改 `ForgeSelf.Api.Tests/Plugins/AgentHub/` 下相关测试文件（新增用例、缩短 SessionKey 前缀）。
- 运行 `.temp/xunitrunner` 定向/命名空间测试与 `dotnet build`。
- 写入 pilot 工件、问题类 case/PC 与三处索引、日记/TODO、插件 UI 说明。

## Forbidden

- 提交、打 tag、发布。
- 停/启/杀任何宿主进程（含 :51888、dev-stack）。
- 修改数据库实体、Model.xml 或任何列定义。
- 修改前端渲染逻辑或 DTO 契约。
- 把编译通过当作测试通过；不得删除既有测试求绿。

## Acceptance Criteria

- [ ] AC1 真实 scripted Worker：未指定模型时回写 `scripted-1`（红灯 `found <null>` → 绿灯）。
- [ ] AC2 用户显式模型优先。
- [ ] AC3 只写一次且不覆盖并发列。
- [ ] AC4 读取失败/无模型保持空值，不影响回合。
- [ ] AC5 AgentHub 命名空间不新增失败（基线 10 项）。

## 验证命令

```bash
pwsh -NoProfile -ExecutionPolicy Bypass -File .temp/run-model-green.ps1 -Filter "ForgeSelf.Api.Tests.Plugins.AgentHub.OarTransportTurnSettleTests"
pwsh -NoProfile -ExecutionPolicy Bypass -File .temp/run-model-green.ps1
```

> 本机 VSTest testhost 因 `Win32Exception(5)` 无法启动，使用仓库内既有 `.temp/xunitrunner` 执行已构建 DLL；结果以日志正文为准。
