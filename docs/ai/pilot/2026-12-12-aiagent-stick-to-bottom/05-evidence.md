# Evidence（05）

> 来源等级：Verified 项为本机实跑命令输出与隔离实例真浏览器实测；未跑项单独标明。

## 1. 改动落地（Verified：git diff / 源码核对）

- `stickToBottom.ts`（新，150 行）：`isNearBottom`（容差贴底判定）、`reduceStick`（方向感知归约）、`createStickController`（组合封装），零 DOM 依赖。
- `stickToBottom.test.ts`（新，286 行）：24 例。
- `AgentThread.vue`：流式 chunk 到达时**先**读贴底判定、DOM patch 后再 scrollToBottom；发送 user 消息 `force` 强制滚底；`@scroll` 喂状态机。
- `tsconfig.json`（新，21 行）：对齐 SmartTerminal 模板。
- `plugin.json` Version 1.10.7→1.10.8；`web/package.json` 1.4.4→1.4.5。

## 2. 门禁与静态检查（Verified：本机命令）

```
插件 vitest（Plugins/AIAgent/web）
→ 334/334 全绿（含新增 24 例滚动状态机用例）

lint
→ 0 error

出树构建（vite，绕 safe-delete shim 约束）
→ 构建绿；index.js 395136B / style.css 120136B

scripts/build-plugin-web.ps1 -Plugin AIAgent
→ dist 重建成功，含 stick-to-bottom 产物
```

## 3. AC 对照（Verified）

- **AC1**：隔离 dev-stack + Playwright 实测：发送消息后视口贴底，新消息立即可见。
- **AC2**：流式期间逐步读滚动位置，跟随 gap 恒 0。
- **AC3**：先手动上滚离开底部，流式继续追加，视口不被拽底；期间消息仍在增长（DOM 持续追加）。
- **AC4**：手动滚回底部后，后续流式 chunk 重新跟随。
- **AC5**：24 例单测覆盖：四验收口径 + 跳回竞态 + 程序滚动回声 + 亚像素死区 + 「内容增长被动离底不得触发停跟」反模式。关键决策：sticky 更新用**方向感知**而非事件时刻位置比对——实机走查中真实复现了「跳回底部 scroll 事件派发瞬间 chunk 又撑大 scrollHeight，位置比对误清 sticky → 永久停跟」的二次死锁，遂改方向感知（上滚 1px 死区停跟 / 贴底恢复 / 向下未贴底保持），使内容增长与程序回声从结构上不可能误清 sticky。
- **AC6**：见 §2，全绿。走查截图存 `ForgeSelf.Web/screenshots/e2e/ai-agent/`（gitignore，本地留证）。
- **AC7**：`pnpm run package:plugin AIAgent -Force` 打包成功：`智能体-1.10.8.2612121121.zip`，SHA256 `146103C5...DDA`，双落位（仓库内 `artifacts/plugin-packages/` + 仓库外统一交付目录 OpenForgeSelfPluginUpdates）；解包核验包内 Version、index.js 字节与本地 dist 一致。

## 4. 诚实边界

- 未跑全量 `dotnet test` / 全套 e2e（纯前端 + 清单版本变更，无 C# 行为变更）。
- 插件 web 存量 54 处 strict 类型错误为 agent-core 旧视图遗留，非本批引入，未在本卡处理。
- 智能终端侧栏复用同组件，实机走查确认两处同受益；未对侧栏单独截图。
