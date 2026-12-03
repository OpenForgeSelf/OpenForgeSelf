# Mini-Task：智能终端「真终端 (PTY)」——Windows ConPTY 交互式伪终端

- **诉求来源**：用户 2026-12-03 指令：为「智能终端」(Plugins/SmartTerminal) 增加真正的 TTY（伪终端 PTY）可交互能力；先建新 worktree 隔离作业；先摸清现状并调研竞品给出选型对比；实现真实 PTY 会话、双向交互、ANSI 渲染、cols/rows 同步、会话生命周期；跑通构建与测试并做一次真实交互验证；范围聚焦不顺手重构。
- **承前**：智能终端既有交互是「命令闸」模型——REST 提交命令、后端 Process 一次性执行取 stdout，无持续会话、无交互输入、无控制序列渲染。本卡新增与之并列的 PTY 真终端通道，既有命令闸路径不动。
- **Interaction Design**：新建会话弹窗增「真终端 (PTY)」类型按钮（仅 meta 探测 supported 时出现）与提示块；PTY 标签页整体替换输出区为 xterm 终端面板（顶部状态条：连接中/已连接/重连中/已断开/已退出 + 手动重连按钮）。关键交互契约：PTY 字节直达 shell，**不经过**既有命令权限闸，故助手注入、单字符快捷键注入、历史召回等「代写 stdin」路径对 PTY 标签一律禁用（早退 + toast 说明），避免绕过闸的隐形写入。

## 背景与目标

竞品调研结论（详见 05）：VS Code 终端 = xterm.js + node-pty(ConPTY)；ttyd = C 服务端 ConPTY + WebSocket 裸字节 + 前端 xterm；WebSSH 类（wetty/gotty、Shellinabox）多走 SSH 或 Guacamole 协议栈。选型：**后端 Windows ConPTY 自包含 P/Invoke（零 NuGet，遵守 AGENTS §5 依赖红线，等价 node-pty 的 StartProcess 做法）+ ttyd 风格 WS 协议（二进制帧=终端字节、文本帧=JSON 控制）+ 前端 @xterm/xterm + addon-fit**，浏览器 WS 握手带不了 Authorization 头 → 一次性 ticket 鉴权。

目标：真实 PTY 会话（pwsh/cmd/bash 按壳检测）、双向交互 I/O、ANSI 控制序列渲染、cols/rows 端到端同步、会话生命周期（创建/attach-detach/回放/回收/上限/退出观测）。

## 范围与改动

- 后端新目录 `Plugins/SmartTerminal/Services/Pty/`：ConPtyProcess.cs（CreatePseudoConsole + PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE；STARTF_USESTDHANDLES 置空子进程 std 句柄防继承宿主管道；移交端 Dispose；进程侧退出观察者）、PtySession.cs（环形缓冲 256KB 回放、30 分钟回收、8 会话上限）、PtyWebSocketPump.cs（WS 帧协议泵）。
- 新 `Controllers/SmartTerminalPtyController.cs`：meta / sessions CRUD / ticket / resize / input / close / ws（ticket 60s 一次性鉴权）。
- 新 `Models/SmartTerminalPtyModels.cs`；`plugin.json` 版本与端点清单、`SmartTerminalPlugin.cs` 注册。
- 前端 `Plugins/SmartTerminal/web/`：ptyProtocol.ts（纯逻辑 + 10 个 vitest）、PtyTerminal.vue（xterm 组件：ANSI 渲染、fit/ResizeObserver、退避重连×3、只读调试观测口）、types.ts/api.ts PTY 契约、SmartTerminalView.vue 集成（入口/标签/生命周期/闸隔离）、styles.css。
- 宿主基建修复（本卡验证路径所需，非顺手重构）：`ForgeSelf.Web/vite.config.ts` '/api' 代理加 `ws: true`（开发态 WS 升级转发）；插件 `web/package.json` check 脚本路径深度 bug、`web/tsconfig.json` 类型解析指向宿主 node_modules（依赖统一批 9faa8a40 后的存量断裂，TS2688）；宿主 package.json 新增 @xterm/xterm + @xterm/addon-fit（MIT，插件 bundle 内联、宿主 import map 不含——唯一裸导入仍仅 "vue"）。
- 新 e2e：`ForgeSelf.Web/e2e/plugins/smart-terminal/smart-terminal-pty.spec.ts`（真实浏览器全链路冒烟）。

## 增量（用户 2026-12-03 追加）：Windows Terminal 式「+」快捷开终端

诉求：默认终端改为系统环境默认终端；参考 Windows Terminal 在「+」旁加下拉选终端，否则「+」直开默认终端；默认用户目录作为终端目录；简化开终端操作。

- 后端：`PtySessionService.DefaultShellId`（复用既有 `IShellProfileDetector.PreferDefaultShellId()` 单一真源：SHELL 环境变量优先，其次按 OS 优先级 pwsh→powershell→cmd→bash…）→ `GET /pty/meta` 增 `defaultShellId`。cwd 缺省回落用户主目录（既有 `StStartDir.Resolve(null)`，零新代码）。
- 前端：tabbar「+」→ 分体按钮（主按钮 `quickOpenPty()` 免弹窗直建 PTY 标签：shellId 省略=系统默认壳、cwd 省略=主目录；箭头下拉列可用壳并标「默认」，附「其他会话 SSH/命令闸」入口；点外部收起）。新建弹窗默认壳同步从硬编码 bash 改为优先 `defaultShellId`。非 PTY 机器「+」保持原弹窗。
- 环境说明：dev-stack 预览实例默认壳受启动环境 `SHELL` 影响（Git Bash 下报 bash）；用户从 PowerShell/cmd 正常启动即解析为 pwsh（Windows 原生默认），属 `PreferDefaultShellId` 既有语义、非缺陷。

## 验收对照

- AC1 PTY 会话可创建、后端单测全绿（ConPTY 生还/输出/resize/退出观测）→ 05
- AC2 浏览器真实交互：回显 + 命令输出 + ANSI → 05（e2e + 观测口断言）
- AC3 窗口尺寸端到端同步（视口→xterm→WS→ConPTY→服务端 dto）→ 05
- AC4 生命周期：exit 帧→exited 态；关标签→后端 close；断开仅 detach + 重连回放 → 05
- AC5 前端门禁（check/test/出树构建）+ AGENTS 四命令对表 → 05

## 边界

- 允许：SmartTerminal 插件前后端、宿主 vite/e2e/package.json（xterm 依赖与 ws 代理）、pilot 工件。
- 禁止：改既有命令闸/会话模型语义、动公共契约冻结字段、停启用户运行中的实例（:51888）、无关重构。

## 风险

- ConPTY 为 Windows 专属：meta 端点报 supported，非 Windows 环境 UI 不出现入口（本期范围即 Windows 宿主）。
- 运行实例 :51888 未侧载验证（红线：不碰用户进程），交付后需按 plugin-publish-verify 流程另行发布。
- WS 长连接经宿主鉴权中间件的 ticket 通道是新增面：一次性 + 60s TTL + 会话归属校验，已在 controller 落实并有单测路径覆盖。
