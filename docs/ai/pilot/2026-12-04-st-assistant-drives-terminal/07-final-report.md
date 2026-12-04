# Final Report（07）

## 交付

- **宿主桥**：`ForgeSelf.Web/src/main.ts`（provide `forgeAgentAssistant` + `window.__FORGE_AGENT_ASSISTANT__`）、
  `ForgeSelf.Web/src/shared/exposeSharedDeps.ts`（`declare global` 契约声明）。
- **AIAgent 前端**：`assistant/AgentAssistant.vue`（`hideAgentPicker` / `defaultAgentName` / `contextNote` props）、
  `assistant/AgentComposer.vue`（`showAgent`，只藏智能体下拉）、`assistant/session.logic.ts`
  （`pickDefaultAgentId` / `withContextNote` / `stripContextNote`）、`assistant/useAgentSession.ts`
  （catalog 装载选默认角色、发送带宿主附注、历史装载摘附注）、`assistant/assistant.css`（`.aa-tool` 高度）、
  `src/index.ts`（删 EP 组件样式引用）、`assistant/session.logic.test.ts`（+6 用例）。
- **SmartTerminal 前端**：`web/src/SmartTerminalView.vue`（嵌入 `AgentAssistant` + embed context +
  st_* 工具白名单 + 宿主上下文说明 + 侧栏期间 1.2 s 增量拉块 + 降级文案）、`web/src/styles.css`
  （rail 320→400px、`.agent-rail`/`.agent-mount`）。
- **e2e**：`ForgeSelf.Web/e2e/plugins/smart-terminal/smart-terminal.spec.ts`、`smart-terminal.live.spec.ts`
  助手步改为「桥已挂上 + 智能体下拉隐藏 + 一轮消息收束 + 无 424 文案」。
- **文档**：`Plugins/SmartTerminal/docs/00-目录.md`、`01-产品需求说明.md`、`03-架构与接口.md`；
  功能文档 `docs/02-features/043-smart-terminal.md` 同步一条；本工件链。
- **版本号**：`Plugins/SmartTerminal/plugin.json` 2.1.0→2.2.0、`Plugins/AIAgent/plugin.json` 1.10.3→1.10.4
  （Description 追加 v1.10.4 说明）。
- 规模：16 个改动文件（+287/−35）+ 2 个 plugin.json + 功能文档一条 + 4 件轻量工件。

## Validation

- 端到端真跑（dev-stack 真宿主 + Chrome）：侧栏自然语言 → `st_run_command` → 真 bash 执行 →
  终端面板出现块与回显；块 `source:"agent"`、`exitCode:0`，审计流与插件库可复核。见 05 AC1。
- 主证据 `.temp/evidence/04-viewport-final.png`（同屏助手对话 + 终端回显），
  特写 `05-rail-closeup.png` / `06-terminal-closeup.png`，结构化记录 `transcript.json`。
- 前端：AIAgent web vitest 26 文件 / 289 用例全绿（含本卡新增 6 条）；SmartTerminal web 8 文件 / 39 用例全绿；
  两侧 `vue-tsc` 与宿主 `vue-tsc -b` exit 0；`pnpm -C ForgeSelf.Web lint` 0 error / 28 warning（存量）。
- 构建：出树 `build-plugin-web.ps1` ai-agent 与 smart-terminal 均 exit 0（dist 不入库）。
- 门禁：style-tokens PASS（468/基线 2501）、design-compliance PASS（a=170/基线 209，b/c/d=0）、
  theme-tokens OK（568 个 Element token）；Pilot 豁免预检 FAIL(13 文件) → 按规走 trailer。
- 后端：`dotnet test Plugins/SmartTerminal.Tests` 58/58 绿；`Plugins/AIAgent.Tests --filter ~ToolScope` 4/4 绿
  （窄化语义，该项目不在 `ForgeSelf.slnx`）；`dotnet build ForgeSelf.slnx -p:EnableWindowsTargeting=true` 0 错误。
- 冒烟 e2e：merge origin/main 后重跑 `smart-terminal.spec.ts` → 1 passed (1.2m)。

## Review

- 06 自评 APPROVED（9 条设计裁决 + 5 条风险/遗留）。
- 权限边界结论：未新增「助手直接执行」端点、白名单不含自批工具、scope 只能收窄 —— 原「不得提供助手
  直接执行接口」的约束仍然成立，改动只是把「抽正则命令」换成走宿主统一 Agent 入口。
- 主题与布局两条随批缺陷（EP `:root` 覆盖、`.aa-tool` 溢出）均给出修复前后画面对照。

## 遗留 / TODO

1. 真实 LLM 环境复验：确认模型稳定带对 `sessionId` 并选对 `st_run_command`（本卡用 mock provider 规则驱动）。
2. Windows + PTY 实机复验：PTY 会话下助手执行命令的回显路径（本卡刻意不轮询，依赖 WS 帧泵）。
3. 全量 `dotnet test` 红名单集合 diff 未闭环（本卡零 `.cs`）；如要收口按 AGENTS 以 `scripts/test-baseline.txt` v1
   做红集 diff，不用总数、不用 exit code 当证据。
4. 宿主上下文注入位：`[宿主上下文]` 附注是目前唯一能让模型看到会话 id 的通道，长期应在 ai-agent 后端
   把 embed context 正规注入 prompt（另卡），届时摘除前端附注拼装与 `stripContextNote`。
5. `smart-terminal.live.spec.ts` 的版本断言（v2.0.x）与 plugin.json 已脱钩，待 live 走查卡统一。
6. 侧栏助手暂无会话列表/新建会话入口（需求未要求），跨标签续聊靠 ai-agent 智能体页。

## NOT-to-do（本卡刻意不做）

- 不给助手开绕过权限闸的执行通道或新端点；不让 Agent 自批（`st_resolve_approval` 不进白名单）。
- 不隐藏模型下拉（需求明确保留）；不在嵌入方 CSS 里硬藏智能体下拉。
- 不改 CT 画廊 / fixture 既有形态；不动主工作区未提交的 TodoTracker 改动；不改基线文件。
