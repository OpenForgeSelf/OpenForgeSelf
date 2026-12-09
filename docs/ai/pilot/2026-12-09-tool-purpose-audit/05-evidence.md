# Evidence — 工具调用目的 `_purpose` 审计

## Verified（实测来源：本机命令直跑，exit code + 输出正文）

- AC1 验证（2026-12-09）：
  - 命令：`dotnet build ForgeSelf.slnx --nologo`
  - 结果：0 错误（3 轮迭代收敛后）。
- AC2 验证（2026-12-09）：
  - 命令：`dotnet test ForgeSelf.Abstractions.Tests --nologo --filter "FullyQualifiedName~ToolPurpose"`
  - 结果：15 用例全绿（含「工具自带 `_purpose` 键时注入方让位」「超长截断 200」等边界）。
  - 命令：`dotnet test ForgeSelf.Api.Tests --nologo --filter "FullyQualifiedName~ToolPurposeAudit"`
  - 结果：6 用例全绿（循环剥离/转存、投影配对带 purpose、网关顶层+嵌套提取）。
- AC3 验证（2026-12-09）：
  - 命令：`dotnet test ForgeSelf.Api.Tests --nologo --filter "FullyQualifiedName~UniversalToolForwarder|FullyQualifiedName~AIAgentProjection|FullyQualifiedName~MafTaskLoopAgent|FullyQualifiedName~ListTools|FullyQualifiedName~MafApprovalLoop|FullyQualifiedName~SearchTools"`
  - 结果：80 用例全绿，无回归。
- AC4 验证（2026-12-09）：
  - 命令：`pnpm -C ForgeSelf.Web exec vitest run ../Plugins/AIAgent/web/src`
  - 结果：311 用例全绿。
  - 命令：`pnpm -C ForgeSelf.Web lint`
  - 结果：exit 0，0 error（32 warning 均存量、非本批文件）。
- AC5 验证：Api 测试断言执行参数（`captured.ArgsJson`）不含 `_purpose` 键、目标工具收到 `path` 原值；tool/call 日志保留原始入参（含目的文本），投影轨迹 `Purpose` 字段非空。

## Derived（推断，未经独立实测）

- 历史旧会话无 `_purpose`（生效只对新调用），属预期行为，未单独回归旧数据路径。
- 全量 `dotnet test` 基线对表未跑（约 23 分钟），已回写 TODO.md 建议下次全量批顺带判责。
