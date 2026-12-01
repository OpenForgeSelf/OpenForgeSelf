# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决
1. **外部工具入索引的实现面**：选「检索出口临时包装」而非「注册进宿主注册表」——保持决策 D10（外部工具隔离在网关层，不进宿主注册表）不变；search_tools 是纯只读出口，包装对象 `ExternalToolCandidate` 的 `ExecuteAsync` 显式 `NotSupportedException`，杜绝被误执行。
2. **复用单源打分**：不新写检索逻辑，外部条目经 `IToolFunctionExtension` 形状参评 `ToolSearchScorer.Search`（卡 t_20bc15cf 已单源三处打分副本），分词/三面打分/排序/截断与宿主工具完全同规则——AC2「复用已有分词逻辑」直接兑现。
3. **输出契约**：`source` 字段 + mcp. 全名，与 `UniversalToolForwarder.cs` universal_tool description 已写死的承诺逐字对齐（「外部工具会以 mcp. 全名出现在 search_tools 结果（source=mcp-external）」）；pluginId=服务器 id 与 list_tools 枚举口径一致。
4. **降级语义**：网关合并异常 → 仅宿主工具（Warn 日志），与 list_tools 的 Spec BC-4 同款宽松语义；`ctx.Get` 运行期每次取（禁缓存字段）。
5. **#99 在途改动处置**：逐行核对后继承搬运（4 文件），不重做；EOL 噪音与 AgentHub 遗留不随卡。

### 影响面
- 公共契约面：search_tools 输出**新增** `source` 字段（新增可选，向后兼容）；外部条目进入结果集属缺陷修复兑现既有 description 承诺，非破坏性变更，无需 ADR。
- 消费方：UniversalToolForwarder（unknown hints 共享打分器，238 绿覆盖）；AIAgent 侧旧 SearchToolsToolFunction 测试（同文件扩展，原 20 例全绿未动断言）。

### 遗留（不属本卡）
- AC3 网关实测（18890）需运行时环境，建议 review 放行后由带宿主环境的角色/卡执行。
- 主仓 `Plugins/AgentHub/plugin.json` 版本 bump 在途遗留：随原卡或单独卡处理，勿在本卡夹带。
