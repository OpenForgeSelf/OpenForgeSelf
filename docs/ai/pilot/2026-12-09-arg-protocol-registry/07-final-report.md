# 07 · Final Report

## Summary

启动参数协议注册框架落地：宿主提供注册表 + 通用入站端点 + 通用 opener；二次进程只转交原始 args，常驻实例遍历插件协议；智能终端插件注册 SSH 连接协议（SecureCRT / URL 两套格式）。全程不出现禁用字眼。

## Changed Files

新增：`ForgeSelf.Abstractions/IArgProtocol.cs`；`ForgeSelf.Api/Services/Protocol/{ArgProtocolRegistry,ProtocolUiOpener}.cs`；`ForgeSelf.Api/Controllers/ArgProtocolController.cs`；`Plugins/SmartTerminal/Services/SshArgProtocolHandler.cs`；两个测试文件；`docs/02-features/048-arg-protocol-registry.md`、`docs/adr/0003-arg-protocol-registry.md`；pilot 00–07。
修改：`ForgeSelf.Api/{Program,AppBuilder}.cs`、`Plugins/PluginManager.cs`、`Services/Terminal/{TerminalInstanceForwarder,TerminalLaunchBootstrap}.cs`、`Plugins/SmartTerminal/SmartTerminalPlugin.cs`、`docs/README.md`、`ForgeSelf.Web/scripts/check-features.mjs`（deny 加 ArgProtocol）、`TODO.md`、今日工作日志。
验证批新增：`ForgeSelf.Web/e2e/plugins/smart-terminal/arg-protocol.live.spec.ts`（实机走查脚本）；`TerminalInstanceForwarder` 超时 2 秒 → 30 秒（实机暴露的缺陷修复）；截图 `ForgeSelf.Web/screenshots/live-dev-stack/arg-protocol-ac{1,2}-*.png`（gitignored，本地留存）。

## Validation

- build 0 错误；协议链单测 29/29 绿；冒烟 9/9 绿；features 校验绿；pilot 工件门禁 + feature 回写双绿。
- **实机（dev-stack 隔离实例 7301/7399）**：Playwright 走查 2/2 绿——AC1 SecureCRT 参数、AC2 SSH URL（`%22` 口令）均二次进程退出 0 → 自动开智能终端会话标签 → 地址栏/收件箱无口令；截图像素确认会话已连接。
- 全量 46 红，对表 backend 38 基线：32 命中、12 不在基线；12 条逐条判责为非本卡域并落 TODO（AgentHub 10 为存量、AIAgent/Sems/TodoTracker/McpCenter 4 为在途/环境）。
- lint 1 error 在 `pluginApi.ts:345`（本卡零改动，工作区在途存量），已记 TODO/05。

## Review

见 06-review.md，Final Decision：APPROVED with limitations。

## Risk / 遗留

- AC3 冷启动实机通过（11:21 日志+会话 API：注册→识别→派发命中→opener 弹窗，host=127.0.0.1 正确）；实机暴露并修复 `--plugins-dir` 被误认主机的解析缺陷 + 回归单测。冷启动专属像素截图未产出（dev-stack 后端 wwwroot 空的环境限制），AC1/AC2 已覆盖页面渲染。
- 多实例并存转交读全局端口配置，可能转错误实例（沿用既有实现，TODO 观察）。
- 基线缺项已收口：AgentHub 10 失败例（8 行）经实测确认仍红后补登 `scripts/test-baseline.txt` backend v1.1（演练 8/8 命中 0 miss；review 记录见 06 增补节）。
