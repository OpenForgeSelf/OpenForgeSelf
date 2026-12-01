# Final Report（07）

## 交付
- **#99**（继承）：`Plugins/McpCenter/Services/ListToolsToolFunction.cs` —— tools/list 每工具附 `inputSchema`（JSON Schema，required 参数名/类型随源透传），`includeSchema` 默认 true，显式 false 仅返回名称与说明（MCP 规范 tools/list 对齐）。
- **#98**（新增）：`Plugins/McpCenter/Services/PublicTools/SearchToolsToolFunction.cs` —— search_tools 候选合并已连接外部 MCP 工具（mcp.<服务器id>.<工具名> 全名、pluginId=服务器 id），输出加 `source`（registry/mcp-external），打分复用 `ToolSearchScorer` 单源；网关异常降级仅宿主工具。
- 测试：新增 4 例 + 继承 12 例；文档与 plugin.json Description 同步 v2.10.0 口径。

## Validation
- `dotnet build ForgeSelf.slnx --nologo` → exit 0（0 错误）
- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~ListToolsToolFunction"` → 12/12 通过，exit 0
- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~SearchToolsToolFunction|FullyQualifiedName~McpCenter"` → 238/238 通过（0 失败 / 59s），exit 0
- 基线对表：`scripts/test-baseline.txt` 无 McpCenter/SearchTools/ListTools/UniversalTool 条目 → 无新增红，无名单缩水
- **网关实测（AC3，dev-stack 隔离实例 18891，发布实例未触碰）**：
  - search_tools keyword=stardust → `{"name":"mcp.echo-mcp.stardust_node_detail","source":"mcp-external","score":9,"matchedIn":["id","name","description"]}`（外部工具可命中）
  - list_tools → universal_tool `parametersSchema.required=["tool"]`；外部条目 `required:["node_id"]` schema 完整（schema 可见）
- 提交门禁：`Pilot: 2026-12-01_t_aa85c7be` trailer + 轻量工件链（mini-task.md + 05/06/07），commit-msg hook 校验通过

## Review
- 自评 APPROVED；AC1/AC2/AC3（单测 + 网关实测）全部验证通过，证据见 05。
