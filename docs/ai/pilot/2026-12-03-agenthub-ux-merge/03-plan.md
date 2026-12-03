# 03 Plan

## 步骤

1. `friendlyStream.ts`：新增 `buildConversationBlocks(items)`，输入 TaskEventDto 或 SessionRecordDto，输出合并后的对话块（text/thought/tool/perm/error/exit/note），含去重与 Text delta 判定。
2. `AgentHubConversation.vue`：渲染对话块；滚动跟随（stick-to-bottom）、未读计数、回到底部按钮；运行光标。
3. `AgentHubView.vue`
   - 页签移除「会话」；任务台点击时加载 sessions。
   - 左侧任务列表后追加「未关联会话」分组（无 lastTaskId）。
   - 任务详情：状态头 + 会话条 + 审批台 + 对话 + Steer/Abort/关闭 + 「查看原始事件」折叠。
   - 无任务会话详情：同结构，对话改为 records。
   - `selectTask` 关联 sessionKey、停止旧会话流；`selectOrphanSession` 清任务态。
   - 删除会话页签模板、记录截断相关状态。
4. CSS：会话条、对话气泡、工具行、未读按钮（token-only）。
5. 验证：插件 build + vitest；dev-stack 浏览器实点（亮/暗、跟底、原始事件折叠、无任务会话分组）。

## 影响文件

- `Plugins/AgentHub/web/src/friendlyStream.ts`（新增）
- `Plugins/AgentHub/web/src/AgentHubConversation.vue`（新增）
- `Plugins/AgentHub/web/src/AgentHubView.vue`
- `docs/ai/pilot/...`、`Plugins/AgentHub/docs/ui-design-brief.md`

## 回滚点

三文件均为前端产物；回滚 = 还原 `AgentHubView.vue` 并删除两个新文件，重新 `pnpm run build`。
