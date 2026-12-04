# Evidence（05）

来源等级标注：Verified = 本卡命令输出/日志正文/实测画面直接摘录；Recorded = 本卡改造当时实测、
后续未再重跑（附注原因）；Read = 源码/契约阅读所得（用于「设计上不可能」类论证）。

证据产物落点（均在工作区忽略目录 `.temp/`，不入仓）：
`.temp/evidence/{04-viewport-final,05-rail-closeup,06-terminal-closeup,01-rail-mounted,02-assistant-drove-terminal,03-assistant-panel}.png`、
`.temp/evidence/transcript.json`、`.temp/evidence/README.md`、`.temp/evidence/e2e-smoke-rerun.log`、
`.temp/evidence/toolscope2.log`。

## AC1 助手真驱动终端（端到端实跑，非模拟）

- 环境：`pwsh scripts/dev-stack.ps1 -SkipBuild` 起真宿主（后端 :7301 / 前端 :7399，数据根 `.temp/dev-stack/data`，
  插件源 `Plugins`）；模型用宿主已配置的 `mock` provider（MockLlmProvider，规则文件 `config/mock-llm.json`
  已被 `.gitignore` 排除，验证后已删除）。浏览器 Playwright + Chrome headless（`--device-scale-factor 2`）。
- Run B（定稿取证，2026-12-04）：终端会话 `s-cb91550f1c6b49678d4d5d448be20a50`，
  侧栏输入「帮我确认一下当前终端环境」→ 回合发出 `st_run_command{sessionId,command}` →
  命令 `uname -a && id -un && date -u +%FT%TZ` 真执行 → 块 `exitCode:0` 且带真实回显（Verified，
  可在 `.temp/dev-stack/data/plugins/smart-terminal/SmartTerminal.db` 与会话审计流
  `audit/smart-terminal-202612.jsonl` 复核）。
- Run A（结构化记录 `.temp/evidence/transcript.json`，Verified）：会话 `s-48e9b3241b1a4f69aa07c1207c6e364a`、
  块 `b-a17c083ed7ca495ba70ee36d39e6e0f0`、`source:"agent"`、`exitCode:0`、`pageErrors: []`。
  块 `source` 为 `agent` = 后端 `ISmartTerminalV2.SubmitCommand(..., "agent")` 的实际入口标记，
  非人工在命令行敲的（前端提交路径写 `user`）。
- 画面：`04-viewport-final.png` 同一屏内左侧终端块（命令行 + 真实回显 + 退出码）与右侧助手对话
  （用户气泡、`st_run_command` 工具行、收束回复）；特写 `05-rail-closeup.png` / `06-terminal-closeup.png`。

## AC2 复用 ai-agent 组件而非重造

- `SmartTerminalView.vue` 经 `inject('forgeAgentAssistant')` → 兜底 `window.__FORGE_AGENT_ASSISTANT__`
  取加载器，`markRaw` 一次后 `<component :is>` 挂 `layout="panel"`（Verified，diff）。
- 桥缺失时走显式降级：`[data-testid="st-agent-unavailable"]` 文案「未取到智能体助手组件…」；
  实测与 e2e 均断言该节点 `toHaveCount(0)`（Verified，见 AC6 日志）。
- 旧版单发对话路径未留第二套真模式 UI：`isFixture` 分支才保留原静态聊天标记（CT 画廊故事线不变）。
  Read：改造前实现为 `IChatCompletion.CompleteAsync` + 正则抽命令，无工具调用回路，故架构上不可能驱动终端。

## AC3 嵌入参数生效（隐藏智能体、保留模型下拉、默认「通用助手」）

- 实测（Run A/B，Verified）：rail 内 `select.aa-select` 数量 = 1；该下拉为模型选择器（选项 `["mock"]`、
  值 `mock:mock`，可切换），智能体下拉不再出现。
- 默认角色：`pickDefaultAgentId(agents, '通用助手')` 命中即取该角色 id；名单没有该名称或未指定 → 退回首项；
  空名单 → 空串（Verified，vitest 新增用例）。
- 绑定说明行实测文本 `已绑定会话「Bash · local」· AskWrite · <仓库工作目录>`（Verified）。

## AC4 权限边界不放宽

- 白名单只有 `st_run_command / st_get_output / st_list_sessions / st_set_permission_mode`，
  **不含** `st_resolve_approval` 与建会话工具（Verified，diff 常量 `AGENT_ST_TOOLS`）。
- 无新增端点、无绕过闸门的「直接执行」接口；命令仍进本插件 `SubmitCommand` 权限裁决
  （AskWrite 默认：只读直放，写/高风险人审）（Verified：AC1 实跑 + Read：`SmartTerminalToolFunctions.cs`）。
- 后端窄化语义（scope 只能收窄不能放大）：`dotnet test Plugins/AIAgent.Tests/AIAgent.Tests.csproj
  --filter "FullyQualifiedName~ToolScope"` → 日志正文
  「Passed! - Failed: 0, Passed: 4, Skipped: 0, Total: 4, Duration: 113 ms」（Verified，
  `.temp/evidence/toolscope2.log`）。注：该项目不在 `ForgeSelf.slnx`，按 csproj 直跑。
- 宿主上下文附注里显式写入「写命令与高风险命令仍由人在界面审批，不得自行批准」。

## AC5 前端质量闸门（本卡改后全部重跑）

- `pnpm -C Plugins/AIAgent/web run test` →「Test Files 26 passed (26) / Tests 289 passed (289) / Duration 14.39s」
  （Verified；`session.logic.test.ts` 用例数 26 → 32，即本卡新增 6 条）。
- `pnpm -C Plugins/SmartTerminal/web run test` →「Test Files 8 passed (8) / Tests 39 passed (39)」；
  `run check`（vue-tsc --noEmit 插件 tsconfig）exit 0（Verified）。
- `pnpm -C ForgeSelf.Web exec vue-tsc -b` → 无输出 exit 0（Verified）。
- `pnpm -C ForgeSelf.Web lint` →「✖ 28 problems (0 errors, 28 warnings)」，warning 为存量量级（Verified）。
- 出树构建 `pwsh scripts/build-plugin-web.ps1 -Plugin ai-agent -PluginDirName AIAgent` exit 0：
  `index.js 115697 bytes / style.css 26975 bytes`；`-Plugin smart-terminal -PluginDirName SmartTerminal` exit 0：
  `index.js 516622 bytes / style.css 24509 bytes`（dist 不入库）。
  坑位记录：只传 `-Plugin smart-terminal` 会按运行时 id 找目录，须带 `-PluginDirName` 指定 PascalCase 目录名（Verified）。
- 设计三门禁：`check-style-tokens.mjs`「硬编码色值合计 468（基线 2501）→ PASS」；
  `check-design-compliance.mjs`「a(token族)=170 b=0 c=0 d=0（基线 a=209）→ PASS」；
  `check-theme-tokens.mjs`（仓库根执行）「OK（已校验 568 个 Element token…）」（均 Verified）。

## AC6 仓库冒烟 e2e

- `pnpm exec playwright test e2e/plugins/smart-terminal/smart-terminal.spec.ts`（merge origin/main 后重跑）
  → 日志正文「Running 1 test using 1 worker … 1 passed (1.2m)」（Verified，`.temp/evidence/e2e-smoke-rerun.log`）。
- 环境坑位（Verified，均已解决后才拿到绿）：harness `spawn dotnet ENOENT` → PATH 加 dotnet；
  e2e 宿主 :7102 起不来且 backend.log 空 → apphost 找不到运行时，需 `DOTNET_ROOT` 指向 dotnet 根；
  `playwright.config.ts` 硬编码 `channel:'chrome'` → `pnpm exec playwright install chrome`。

## AC7 主题回归修复

- 现象（修复前，`02-assistant-drove-terminal.png` 可见整页灰白 wash）：插件入口引
  `element-plus/es/components/button/style/css`，其自带 `:root{--el-color-primary:#409eff;--el-bg-color:#fff;…}`
  随插件 `style.css` 后置注入覆盖宿主 `workshop-forge` 主题令牌。
- 修复后实测（Verified，Run B 页面 computed style）：`--el-color-primary` = `#B45309`、
  `--el-bg-color` = `#FBF7EE` 保持不变；`04-viewport-final.png` / `05-rail-closeup.png` 配色与宿主一致。
- 同批：`.aa-tool`（实为 el-button，继承 EP `height:32px`）折行溢出压到下一条气泡 —— HEAD 既有缺陷，
  放开高度后 `05-rail-closeup.png` 工具行不再与下一条气泡重叠（Verified，画面比对）。

## AC8 历史回显不泄漏宿主上下文

- `stripContextNote` 与 `withContextNote` 共用同一 `CONTEXT_NOTE_MARK` 字面量，历史装载处调用（Verified，diff）。
- vitest 覆盖：写入→读回原文的往返用例、无附注原样返回用例（Verified，含在 AC5 的 289 用例内）。

## 后端对表（本卡零 .cs 改动，如实登记口径）

- `dotnet build ForgeSelf.slnx --nologo -p:EnableWindowsTargeting=true` → 0 错误（改造当时实测，Recorded；
  `Bootstrapper` 目标 Windows，Linux 沙箱必须带该参数，否则 NETSDK1100）。
- `dotnet test Plugins/SmartTerminal.Tests/SmartTerminal.Tests.csproj`（merge origin/main 后重跑）→
  「Passed! - Failed: 0, Passed: 58, Skipped: 0, Total: 58」（Verified）。
- 全量 `dotnet test ForgeSelf.slnx`（改造当时，Recorded）：ForgeSelf.Api.Tests 4093 passed / 87 failed / 11 skipped，
  Core 47/2、Abstractions 44/2、DbAdmin 172/0、Sems 84/0。失败集中在 Windows 路径 / shim / 编码类存量红；
  **本卡未做 HEAD 红名单集合 diff 闭环**，且本卡 diff 不含任何 `.cs` 文件 → 登记 07 遗留，不做「零新增红」宣称。

## 豁免与门禁预检

- `pwsh scripts/check-pilot-exemption.ps1 -ChangedFilesPath <暂存清单>` → exit 1：
  「FAIL: 以下变更文件不在 Pilot 豁免白名单内」列出 13 个非文档文件（`ForgeSelf.Web/src|e2e`、
  `Plugins/AIAgent/web/src`、`Plugins/SmartTerminal/web/src`），3 篇插件文档命中 `Plugins/*/docs/**` 豁免；
  与「必须带 `Pilot:` trailer」判定一致（Verified）。
- `pwsh scripts/verify-pilot-artifacts.ps1 -TaskId <本目录> -EnforceHeader -EnforceAcCoverage -EnforceInteraction`
  与 `scripts/verify-pilot-feature-writeback.ps1` 结果见 07（hooks 已通过 `scripts/install-git-hooks.ps1` 安装）。
