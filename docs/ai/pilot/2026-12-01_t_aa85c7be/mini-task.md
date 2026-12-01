# Mini-Task：McpCenter 工具发现与 schema（面板 #98 + #99）

- **卡**：t_aa85c7be（ForgeSelf 任务面板 #98/#99，2026-11-30 登记）
- **授权**：用户 2026-12-01「两个都做」（含批准 11-30 面板工单 #98-#104 搬上看板拆卡）
- **Interaction Design**：无界面交互（纯后端：McpCenter 插件工具契约与网关枚举行为，不涉 UI）

## 背景与缺口
- **#99【缺陷】** `list_tools`（MCP 规范 tools/list）不返回参数 schema，调用方拿不到入参定义（MCP 规范 tools/list 应含 `inputSchema`）。
- **#98【缺陷】** `search_tools` 只搜宿主 `IToolRegistry.GetAllTools()`，不索引外部接入的 MCP 工具——`universal_tool` 的 description 早已写死承诺「连接后外部工具会以 mcp. 全名出现在 search_tools 结果（source=mcp-external）」，实现未兑现。

## 现状衔接（开工前必读执行记录）
主仓 main 工作区已有 6 个未提交文件，其中 4 个是 #99 在途改动（ListToolsToolFunction.cs、ListToolsToolFunctionTests.cs、McpCenter/plugin.json、docs/02-features/034-mcp-center.md）——已逐行核对可用（includeSchema 默认 true 语义完整、测试齐），按卡体指示**继承搬运**进本 worktree 而非重做（main HEAD == worktree HEAD，无冲突风险）。`ForgeSelf.Web/components.d.ts` 为纯 EOL 噪音（numstat 为空）排除；`Plugins/AgentHub/plugin.json` 版本 bump 属另一在途遗留，不随本卡搬运。

## 本卡新增改动（#98）
- `Plugins/McpCenter/Services/PublicTools/SearchToolsToolFunction.cs`：
  - 候选合并：`IMcpExternalGateway.ListConnectedTools()` 的已连接外部工具经 `ExternalToolCandidate` 包装（Id/Name=mcp.<服务器id>.<工具名> 全名、PluginId=服务器 id、Description/InputSchemaJson 透传）并入打分池，复用 `ToolSearchScorer` 单源打分（卡 t_20bc15cf D7 单源纪律，分词/三面/排序/截断零改动）。
  - 输出加 `source` 字段（`registry`/`mcp-external`），兑现 universal_tool description 契约。
  - 外部工具不注册进宿主注册表（决策 D10 隔离保持）；网关合并异常仅降级为仅宿主工具（与 list_tools 同款 Spec BC-4 宽松语义），运行期每次 `ctx.Get` 禁缓存字段（提供方卸载防悬空）。
- 测试：`ForgeSelf.Api.Tests/Plugins/AIAgentTests/SearchToolsToolFunctionTests.cs` 新增 4 例（外部命中=mcp-external 全名可直调 / 0 分剔除同规则 / 宿主+外部同池按分排序 / 网关异常降级）。
- 文档同步：docs/02-features/034-mcp-center.md search_tools 行、plugin.json Description（v2.10.0 口径补 #98）。

## 验收对照
- AC1 tools/list 每工具返回 inputSchema → #99 继承改动兑现（includeSchema 默认 true，required/类型透传）
- AC2 search_tools 覆盖外部 MCP 工具（关键词命中、复用已有分词逻辑）→ #98 兑现
- AC3 单测绿（McpCenter 过滤全绿）+ 18890 网关实测 → 见 05/07（实测属集成验证，随网关运行时环境执行，未在本 worktree 内启动宿主进程）
