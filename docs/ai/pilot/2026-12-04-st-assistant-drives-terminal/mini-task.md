---
feature: 043
task_kind: feature
risk:
  level: L2
---

# Mini-Task：智能终端左侧助手改为复用 ai-agent 智能体，真驱动终端执行命令

- **卡**：无看板卡；源自用户 2026-12-04 直接指令「修复智能终端左侧助手，使其能够驱动智能终端执行命令」
- **授权**：用户 2026-12-04 需求指令 + 同日「拉取最新代码后提交并推送」指令
- **形态**：轻量工件链（mini-task.md + 05/06/07）

## Interaction Design

有界面交互——智能终端页右侧 rail「AI 助手」标签页：

1. 真模式（非 CT 画廊 fixture）下 rail 主体不再是插件自造聊天区，而是挂进 ai-agent 的 `AgentAssistant`
   （`layout="panel"`），上方保留一行绑定说明：`已绑定会话「标题」· 权限模式 · cwd`；无会话时提示
   「还没有打开的会话 —— 先新建或选中一个会话，助手才能驱动终端」。
2. composer 参数化收口：`hide-agent-picker` 隐藏智能体下拉（固定默认角色「通用助手」）；
   **模型下拉保留**（仍为 `select.aa-select`，可切已配置模型）。故 rail 内下拉数量恒为 1。
3. 用户在侧栏用自然语言下指令 → 助手经宿主 `/api/agent` 发起开放任务回合 → 模型调 `st_run_command`
   （带 sessionId）→ 本插件权限闸裁决（只读直放；写/高风险仍走人审气泡，Agent 无 `st_resolve_approval`）
   → 命令真执行 → 侧栏开启期间按拍（1.2 s）增量拉块，回显进左侧终端面板。
4. 助手气泡只展示用户原文；宿主上下文（会话 id / cwd / 权限模式 / 不得自批）作为附注随消息下发，
   历史回显时摘掉。`insertText` 事件仍接「插入命令行」，不自动执行。
5. CT 画廊 / fixture 故事线保留旧版静态聊天标记（`isFixture` 分支），不改历史形态。

## 背景

改造前 rail 的助手是插件自造的单发对话（`IChatCompletion.CompleteAsync` + 从回复里正则抽命令），
架构上不具备「调用工具→执行→读回显」能力，用户看到的助手永远不会真的动终端。
AIAgent 已有完整智能体会话前端（`AgentAssistant`：SSE 事件、工具行、审批卡、模型/角色下拉），
且 `Plugins/AIAgent/docs/chat-page-redesign/03-frontend-component-scheme.md` 明确嵌入契约：
能力属 ai-agent，其它插件按 `layout="page"|"panel"` 复用并只传参，不得各自再实现一套。

## 改动

- **宿主桥**：`ForgeSelf.Web/src/main.ts` provide `forgeAgentAssistant` + `window.__FORGE_AGENT_ASSISTANT__`
  （与既有导航桥 `forgeOpenPage` 同规格：provide 主路 + window 硬兜底）；
  `ForgeSelf.Web/src/shared/exposeSharedDeps.ts` 补 `declare global` 契约声明与「只消费/禁止各自实现」注释。
- **AIAgent 前端**：`AgentAssistant.vue` 新增 `hideAgentPicker` / `defaultAgentName` / `contextNote` 三个 props；
  `AgentComposer.vue` 新增 `showAgent`（仅隐藏智能体下拉，模型下拉不动）；`session.logic.ts` 新增纯函数
  `pickDefaultAgentId` / `withContextNote` / `stripContextNote`；`useAgentSession.ts` 接 `defaultAgentName`
  （catalog 装载时选角色）与 `contextNote`（发送时附注、历史装载时摘除）。
- **SmartTerminal 前端**：`SmartTerminalView.vue` 取桥挂 `AgentAssistant`（embed context
  `pluginId=smart-terminal` / `objectType=terminal-session` / `objectId=surfaceKey=会话 id`、
  工具白名单 `st_run_command|st_get_output|st_list_sessions|st_set_permission_mode`、宿主上下文说明、
  `insertText`→插入命令行）；新增侧栏开启期间的 1.2 s 增量拉块（`pullAssistantBlocks`/`syncAssistantWatch`，
  仅真模式 + 已连接 + 非 PTY，卸载即停）；`styles.css` rail 宽 320→400px + `.agent-rail/.agent-mount` 布局。
- **随批缺陷修复**：`Plugins/AIAgent/web/src/index.ts` 删除 `element-plus/es/components/button/style/css`
  引用（该样式自带 `:root` EP 默认令牌，插件 `style.css` 后置注入会把宿主主题整体盖掉）；
  `assistant.css` 放开 `.aa-tool` 高度（el-button 固定 32px 导致工具行长文本溢出压到下一条气泡，HEAD 既有缺陷）。
- **测试**：`session.logic.test.ts` 新增 6 用例（默认角色命中/回退/空名单、附注写入与摘除往返、无附注只 trim）。
- **e2e**：`ForgeSelf.Web/e2e/plugins/smart-terminal/smart-terminal.spec.ts`（冒烟）与
  `smart-terminal.live.spec.ts` 的助手步改为断言 `st-agent-assistant` 已挂载、`st-agent-unavailable` 零出现、
  rail 内 `select.aa-select` 恰为 1（智能体下拉已隐藏）、一轮消息能收束且不含 424 文案。
- **文档**：`Plugins/SmartTerminal/docs/00-目录.md`、`01-产品需求说明.md`、`03-架构与接口.md` 记录助手改走
  宿主 Agent 入口与 `st_run_command`；功能文档 `docs/02-features/043-smart-terminal.md` 同步一条。
- **版本号**：`Plugins/SmartTerminal/plugin.json` 2.1.0→2.2.0；`Plugins/AIAgent/plugin.json` 1.10.3→1.10.4
  （Description 追加 v1.10.4 一句）。frozen 字段（Id/EntryAssembly/EntryType/Permissions/frontend.entry）未动。

## 验收对照

- AC1 助手真驱动终端：侧栏一句自然语言 → `st_run_command` 真执行 → 终端面板出现命令块与真实回显（截图 + 后端块 `source:"agent"` + 审计流）
- AC2 复用而非重造：rail 内为 ai-agent 的 `AgentAssistant`，桥缺失时显式降级文案，不再保留插件自造真模式聊天实现
- AC3 嵌入参数生效：智能体下拉隐藏且默认取「通用助手」，模型仍为可切换下拉（e2e 断言下拉数 = 1）
- AC4 权限边界不放宽：未新增任何「助手直接执行」端点；工具白名单不含 `st_resolve_approval`；scope 只做收窄（后端窄化语义测试）
- AC5 无类型/测试/lint 回归，插件出树构建通过，设计三门禁 PASS
- AC6 仓库冒烟 e2e 通过（口径同步改造后仍 1 passed）
- AC7 主题回归修复可证：侧栏开启后宿主主题令牌不被插件改写
- AC8 历史回显不泄漏宿主上下文附注（`stripContextNote` + 单测）

## Allowed / Forbidden

- Allowed：上述 16 个改动文件 + 2 个 plugin.json 版本号 + 功能文档一条 + 本工件链。
- Forbidden：给助手开「绕过权限闸」的执行通道或新端点；让 Agent 自批（`st_resolve_approval` 不得进白名单）；
  改 AIAgent 模型下拉的可见性（需求明确要求保留）；改 CT 画廊/fixture 既有形态；
  删除或跳过既有测试求绿；动主工作区未提交的 TodoTracker 改动；改 `scripts/test-baseline.txt`（基线只增不减需 review）。
