# Evidence（05）

## 命令证据（worktree t_aa85c7be，分支 forge-self/t_aa85c7be-mcpcenter-schema-search_tools-list_tools）

1. 继承 #99 过滤测试（搬运后立即验证）：
   ```
   dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~ListToolsToolFunction"
   → 已通过! - 失败: 0，通过: 12，已跳过: 0，总计: 12（ForgeSelf.Api.Tests.dll）TEST_EXIT=0
   ```
2. #98 实现后全量 McpCenter 相关过滤：
   ```
   dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~SearchToolsToolFunction|FullyQualifiedName~McpCenter"
   → 已通过! - 失败: 0，通过: 238，已跳过: 0，总计: 238，持续时间: 59 s TEST_EXIT=0
   ```
   含新增 4 例（Search_ExternalTool_KeywordHit_ReturnedAsMcpExternal / Search_ExternalTool_NoHit_Excluded_SameZeroScoreRule / Search_HostAndExternal_MergedSortedBySameScorer / Search_GatewayThrows_FallsBackToRegistryOnly）+ 继承 12 例 ListTools + 全部 McpCenterTests 与共享打分器（UniversalToolForwarder unknown hints）测试。
3. 基线对表（对表算法按红名单集合 diff，不按总数）：
   ```
   grep -n "McpCenter\|SearchTools\|ListTools\|UniversalTool" scripts/test-baseline.txt → 空
   ```
   基线无相关红项 → 本卡过滤套件必须全绿 → 实测 238/238 全绿，无新增红、无缩水。

## 结论等级
- **Verified**：以上命令均在本 worktree 实际执行，exit code 与日志正文双重留痕（bash/脚本类以 exit code 为判据，ADR-0001 证据双轨）。

## 18890 网关实测（AC3，dev-stack 隔离实例补齐）
环境：`pwsh scripts/dev-stack.ps1 -SkipBuild`（实例 dev-stack，后端 7301/PID 81200；发布实例 51888 未触碰；网关因发布实例占用 18890 顺延配置至 18891——dev 数据根 config.json）。外部服务器经管理面 API 注册 stdio 夹具（零依赖 python 脚本 `.temp/mcp-echo-server.py`，gitignore 内）：`POST :7301/api/mcp-center/servers` → `{"connected":true,"toolCount":1,"protocolVersion":"2025-11-25","serverInfoName":"echo-mcp"}`。

1. **#98 实测**：`POST :18891/mcp` tools/call `search_tools {keyword:"stardust"}`（响应脱敏原样）：
   ```json
   {"success":true,"keyword":"stardust","total":1,"tools":[{"name":"mcp.echo-mcp.stardust_node_detail","description":"查询 Stardust 节点详情（MCP 工具发现实测夹具工具）","pluginId":"echo-mcp","source":"mcp-external","score":9,"matchedIn":["id","name","description"]}]}
   ```
   外部工具以 mcp.<服务器id>.<工具名> 全名命中、source=mcp-external、score 9（三面命中，与单测同值）——与单测断言逐字一致。
2. **#99 实测**：tools/call `list_tools`（total=167）：
   - universal_tool 条目：`parametersSchema = {"type":"object","properties":{"tool":{"type":"string",...},"parameters":{"type":"object",...}},"required":["tool"]}`
   - 外部条目：`{"name":"mcp.echo-mcp.stardust_node_detail","pluginId":"echo-mcp","source":"mcp-external","parametersSchema":{"type":"object","properties":{"node_id":{"type":"integer","description":"节点 ID"}},"required":["node_id"]}}`（#98+#99 交叉：外部工具同样带 schema）
   - 宿主条目（aiagent_plan_workflow）：required/类型/描述透传完整
3. 网关握手：initialize → `serverInfo {"name":"ForgeSelf McpCenter"}`；tools/list → universal_tool 单工具口径正常。
