# Evidence（05）

来源等级：**Verified** = 本卡 `dotnet test` 日志正文摘录。

## AC1 智能终端测试全绿 + PTY 三工具一致

```text
dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~SmartTerminalTests"
已通过! - 失败: 0，通过: 68，已跳过: 0
```

`PtyAgentSessionConsistencyTests`（Windows 真 ConPTY）Verified：

- `st_list_sessions` 的 data 含 PTY 会话 id（`p` + 10 hex）。
- 同一 id 上 `st_run_command` 执行 `Get-Location` 后 `st_get_output` 有回显。
- `Set-Content` 类写命令返回 `awaiting_approval`，未写管道。
- 关闭 PTY 后三接口同步 `not_found`。

## AC2 分句与只读分类

`PermissionClassifierTests.分号连接的只读语句仍放行_引号内分号不拆开_写语句保持询问` 通过（Verified，同上过滤集）。

## AC3 问题类台账

pre-commit `check-problem-classes`：PC-057 status=guarded 完成（Verified，提交钩日志）。