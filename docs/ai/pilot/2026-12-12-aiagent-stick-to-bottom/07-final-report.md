# Final Report（07）

## 交付

- /ai-agent 智能体会话四条滚动口径落地：发送滚底 / 流式跟随 / 底外停跟 / 滚回即恢复；智能终端侧栏同组件同受益。
- 新增可单测滚动状态机 `stickToBottom.ts`（150 行）+ 24 例单测（286 行）；`AgentThread.vue` 接线；新增插件 `tsconfig.json`。
- 版本双 bump 1.10.8 / 1.4.5，插件包 `智能体-1.10.8.2612121121.zip` 打包并解包核验（双落位，SHA256 `146103C5...DDA`）。
- 改动文件：`Plugins/AIAgent/plugin.json`、`Plugins/AIAgent/web/package.json`、`Plugins/AIAgent/web/src/assistant/AgentThread.vue`、新增 `stickToBottom.ts` / `stickToBottom.test.ts` / `tsconfig.json`。
- 工件：`docs/ai/pilot/2026-12-12-aiagent-stick-to-bottom/`（mini-task + 05/06/07）。

## Validation

- 插件 vitest 334/334 绿（含 24 例新状态机用例与被动离底反模式）/ lint 0 error / 出树构建绿 / build-plugin-web dist 重建成功（详见 05）。
- 隔离 dev-stack + Playwright 真浏览器走查 4/4 PASS（AC1 发送贴底 / AC2 流式跟随 gap 恒 0 / AC3 上滚停跟且流式仍追加 / AC4 滚回恢复）；截图存 `ForgeSelf.Web/screenshots/e2e/ai-agent/`。

## Review

- Final Decision：APPROVED（见 06）。
- 剩余：全量 `dotnet test` 未跑（无 C# 行为变更）；插件 web 存量 strict 类型错误 54 处待专项；TODO 条目待用户实机验收；工作区提交（本卡产物随提交一并入库）不推送。
