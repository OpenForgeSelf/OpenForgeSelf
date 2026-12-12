# Mini-Task：智能体会话流式自动滚动跟随（stick-to-bottom）

- **诉求来源**：用户登记（TODO 条目「智能体会话流式自动滚动跟随」，WorkBuddy 会话批）：会话发消息后内容应自动滚底、流式输出自动跟随，除非用户主动上滚看历史（此时不打扰）。
- **拍板**：恢复时机经用户拍板——**滚回底部即恢复跟随**（ChatGPT/Claude 同款）。
- **Interaction Design**：纯行为增强，不改信息架构与交互流程。用户感知：发消息立即看到自己的消息；流式输出时视口贴底跟随；上滚看历史时不再被强行拽底；滚回底部即刻恢复跟随。智能终端侧栏复用同款助手组件，同受益。

## 背景与目标

新版助手页（`Plugins/AIAgent/web/src/assistant/`）消息线程此前的滚动行为不满足：发送后不滚底、流式期间不跟随，用户每轮手动下拉。直接实现又易踩「流式 chunk 撑大 scrollHeight 导致被动离底被误判为用户阅读 → 永久停跟」的经典死锁。目标：以可单测的滚动状态机实现四条验收口径，结构上杜绝死锁。

## 范围与改动

- 新增 `Plugins/AIAgent/web/src/assistant/stickToBottom.ts`：滚动状态机纯函数 `isNearBottom` / `reduceStick` / `createStickController`，零 DOM 依赖。
- 新增 `Plugins/AIAgent/web/src/assistant/stickToBottom.test.ts`：24 例单测。
- 修改 `Plugins/AIAgent/web/src/assistant/AgentThread.vue`：`.aa-thread` 滚动容器接线——流式 chunk 到达时先读贴底判定再更新 DOM（onChunk 前置时机）、发送 user 消息强制滚底、`@scroll` 以方向感知喂状态机。
- 新增 `Plugins/AIAgent/web/tsconfig.json`：对齐 SmartTerminal 模板，支撑插件独立 vue-tsc。
- 版本双 bump：`Plugins/AIAgent/plugin.json` 1.10.7→1.10.8（Description 追加功能说明）、`Plugins/AIAgent/web/package.json` 1.4.4→1.4.5（防 build-frontend 缓存吞改动）。

## 验收对照

- AC1 发送消息后会话内容自动滚动到底部（新消息立即可见）→ 05
- AC2 流式内容追加期间视口自动跟随滚底（gap 恒 0）→ 05
- AC3 流式到达时滚动条不在底部（用户看历史）则不自动滚，流式仍正常追加 → 05
- AC4 用户滚回底部即恢复自动跟随 → 05
- AC5 单测覆盖含反模式：内容增长被动离底不得触发停跟；跳回竞态、程序滚动回声、亚像素死区均有用例 → 05
- AC6 lint 0 error、类型检查/构建绿、既有测试全绿 → 05
- AC7 插件版本 bump 并按技能流程打包核验 → 05

## 边界

- Allowed：仅上述 AIAgent 插件 web 源码与双版本号文件；新增滚动状态机与测试。
- Forbidden：不动后端、不动宿主、不动其它插件；不引入第三方依赖；禁硬编码色值与自造 CSS token（0 自定义 token 铁律）；禁 `--no-verify` 绕过门禁。
- 附带夹带说明：工作树在途的 sessionTitle 批（SessionTitleHelper.cs / sessionTitle.ts 等 9 文件）经核实零接线（前端无 import 不进 bundle、后端零引用死代码），**不属于本卡**，不入本次提交。

## 风险

- L1：滚动判定时序错误可能引发死锁（已以「chunk 前时机 + 方向感知」结构性消除，并有专项反模式单测钉住）；智能终端侧栏复用组件行为同步变化（实机走查确认两处同受益，无副作用）。
