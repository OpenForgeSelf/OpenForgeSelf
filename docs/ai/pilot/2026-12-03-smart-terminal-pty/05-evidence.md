# Evidence（05）

> 来源等级：除注明外均为 Verified（本机实跑，命令 + 输出正文）。作业环境 = worktree `.worktrees/smart-terminal-pty`（分支 `forge-self/smart-terminal-pty`）。

## 竞品调研与选型（Verified：本机/官方文档核对，2026-12-03）

- **VS Code 终端**：xterm.js 前端 + node-pty（Windows 后端即 ConPTY API）。结论：xterm.js 渲染 + ConPTY 是成熟主流组合。
- **ttyd**：C 服务端 CreatePseudoConsole + WebSocket（二进制=数据、文本=JSON 控制 resize）+ 前端 xterm。结论：协议形态最轻，直接借用其帧协议语义。
- **WebSSH 类（wetty/gotty、ShellInabox、Guacamole）**：或依赖 SSH 服务端、或引入完整协议栈/额外运行时，对本需求（本机伪终端）偏重。
- **选型**：ConPTY 自包含 P/Invoke（零 NuGet——AGENTS §5 依赖引入红线，且 node-pty 原生 addon 无法在纯 .NET 宿主携带）+ ttyd 风格 WS 协议 + @xterm/xterm@5.5.0 + @xterm/addon-fit@0.10.0（MIT，合计 dist 增量内联）。浏览器 WS 无法带 Authorization 头 → 一次性 ticket（60s TTL）鉴权。

## AC1 后端单测（Verified）

- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~SmartTerminalTests.PtyTerminalTests"` → **8/8 通过**（exit 0）。覆盖：会话创建即生还、输出字节可读、resize 生效、进程退出被观测（MarkExited）、detach 后环形缓冲回放、上限/回收配置、ticket 一次性。
- SmartTerminal 全插件过滤集（后台任务 bc14qyn1d）：`--filter "FullyQualifiedName~SmartTerminal"` → 56 + 63 两用例组**全绿**。
- 关键根因修复证据（前轮实跑记录）：子进程继承宿主 std 句柄会把宿主管道当 stdin 读到 EOF 即 0 退出——`STARTF_USESTDHANDLES + hStd*=Zero + bInheritHandles=false` 后 `echo` 回环通过；CreatePseudoConsole 移交后本地 inputRead/outputWrite 副本立即 Dispose，输出泵才能等到 EOF。

## AC2–AC4 浏览器真实交互（Verified，e2e）

- `pnpm exec playwright test e2e/plugins/smart-terminal/smart-terminal-pty.spec.ts`（globalSetup 自动构建并发布宿主到临时目录、起独立宿主 + vite，chrome channel）→ **1 passed (1.3m)，exit 0**（日志 /tmp/e2e-pty2.log）。
- 断言链：PTY 入口按钮出现（meta 探测）→ 新建会话 → 面板出现且 WS 状态机 connected → 键盘输入 `echo ST-E2E-<rand>` **回显 + 命令输出各 ≥1 次**（bufferText 计数 ≥2，证双向 I/O 与 ANSI 行渲染）→ `setViewportSize(640,420)` 后 xterm cols 变小，且 **服务端 dto 尺寸 == 客户端尺寸**（端到端 resize）→ 输入 `exit` → 状态条翻 `exited`（进程退出帧驱动）→ 关标签 → 面板销毁无 JS 异常（pageerror 空数组）。
- 首次运行失败一处：spec 对 `GET /pty/sessions`（返回裸数组）误按 `{data}` 信封解包 → 修 spec 双形态兼容后复跑。
- 截图：`ForgeSelf.Web/screenshots/e2e/smart-terminal/pty-connected.png` / `pty-resized.png` / `pty-exited.png`。

## AC5 前端门禁与构建（Verified）

- `pnpm check`（ForgeSelf.Web，含 vue-tsc + eslint + 组件约定 + check:shared-deps + 本插件 tsconfig 检查）→ **exit 0**。本卡顺带修复两处依赖统一批后的存量断裂：插件 `web/package.json` check 路径深度 bug（`-p ../../../Plugins/...` 从 exec cwd 解析到 repo 外）、`web/tsconfig.json` 类型解析（baseUrl/paths/typeRoots 指向宿主 node_modules，修 TS2688 vite/client）。
- `pnpm test` → 8 文件 / **39 用例全绿**（含新增 ptyProtocol.test.ts 10 例：帧解析/ready 非法尺寸归 0/resize 钳制/wss 升级/退避序列 500·1000·2000 封顶 8s/重试上限）。
- `pwsh scripts/build-plugin-web.ps1 -Plugin SmartTerminal`（日志正文判读）→ exit 0：index.js 504,756 B / style.css 22,634 B；dist 裸导入自检仅 `"vue"`（@xterm 已内联，无 vue 双实例风险）。
- 依赖引入登记（AGENTS §5）：@xterm/xterm 5.5.0 + @xterm/addon-fit 0.10.0，MIT，仅打进 SmartTerminal 插件 bundle（宿主运行时不加载），理由=ANSI 终端渲染无自研合理成本。

## AGENTS 四命令契约对表（Verified，2026-12-03 本 worktree）

- `dotnet build ForgeSelf.slnx --nologo` → **exit 0**（/tmp/ct-build.log）。
- `pnpm -C ForgeSelf.Web lint` → **exit 0**（0 errors / 28 warnings，与 HEAD 基线 28 条既有 warning 一致）。
- `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"` → **exit 0**（/tmp/ct-smoke.log）。
- `dotnet test ForgeSelf.slnx --nologo`（全量）→ 4125 用例 / **41 红**（18m50s）。按 `scripts/test-baseline.txt` 后端段红名单集合 diff：**37 命中基线**，**4 新增红全部非本卡**：
  - `TodoTracker.TodoTrackerWebAssetTests.发布链要求的lockfile与工作区配置都在场` —— 断言 `Plugins/TodoTracker/web/pnpm-lock.yaml` 在场，但依赖统一批 9faa8a40 已删全部插件 lock（`git ls-files` 证实该文件不在库）；属该批未同步更新的存量断言，与本卡 SmartTerminal 无关。
  - `Unit.AIServiceTests.ChatAsync/ChatStreamAsync_WithChatModelId*`（3 条）—— 报错 `no such table: AIModel`（XCode 建表/缓存串扰），**单跑 `--filter ~AIServiceTests.Chat*WithChatModelId` → 4/4 全绿**（exit 0）；属全量并行态测试隔离污染，非本卡。
  - 基线内 `ScriptRunnerTests.CancelAsync_ForRunningScript` 本轮未复现（flaky 当轮未红，按复现标记流程处理，不作修复、不删基线）。
- 结论：**本卡零新增红**。

## 增量：Windows Terminal 式「+」快捷开终端（用户 2026-12-03 追加，Verified）

- 诉求：默认终端 = 系统环境默认终端；参考 Windows Terminal「+」旁加下拉选终端，否则「+」直开默认终端；默认用户目录作为终端目录；简化开终端操作。
- 后端：`PtySessionService.DefaultShellId`（复用 `IShellProfileDetector.PreferDefaultShellId()`：SHELL 环境变量优先，其次本机检测优先级）→ `GET /pty/meta` 增 `defaultShellId` 字段。cwd 缺省即回落用户主目录（`StStartDir.Resolve(null)`，既有单一真源，无需新代码）。
- 前端：tabbar「+」改为分体按钮——主按钮 `quickOpenPty()` 不弹窗直建 PTY 标签（shellId 省略=系统默认壳，cwd 省略=主目录）；箭头 `st-quick-caret` 下拉列 `quickShells`（可用壳，默认项标「默认」）+「其他会话（SSH / 命令闸）」入口；点外部收起（document click 监听，onUnmounted 注销）。新建弹窗默认壳同步改为优先 `defaultShellId`（原硬编码 bash）。非 PTY 机器「+」保持原弹窗行为。
- 门禁：`pnpm check` exit 0；`pnpm test` 8 文件 / 39 用例全绿；`build-plugin-web -Plugin SmartTerminal` exit 0（index.js 509,186 B / style.css 24,166 B）。
- 后端单测补充：`PtyTerminalTests.默认壳_跟随检测器且不支持时为null`（DefaultShellId == PreferDefaultShellId 且不支持时为 null 的单一真源契约）→ `dotnet test --filter ~PtyTerminalTests -p:OutputPath=bin/ShadowPTY/`（预览实例锁 bin/Debug，影子输出绕锁不动用户进程）→ **9/9 通过，exit 0**（/tmp/pty-unit2.log）。
- e2e 增量用例「快捷开默认终端」：空态 `st-empty-pty-add` 免弹窗直建 → 会话 cwd 非空（=用户主目录回落）→ WS connected → `st-quick-caret` 下拉含「默认」标记（`.qi-def`）与「其他会话」入口 → tabbar「+」再直开第二会话（后端列表 +1、新标签可见、面板仍单 pane 计数 1）→ **1 passed (1.2m)，exit 0**（/tmp/e2e-pty4.log）。
- e2e 首轮失败一处（断言错）：单 pane 语义下第二个 PTY 标签不增 `st-pty-panel` 计数 → 改为断言后端列表多出第二会话 + 新标签可见 + 面板计数保持 1。
- 提交时 design 门禁拦截 6 处新增硬编码色（`check-style-tokens` +6 / `check-theme-tokens` 4 处）：`.quick-menu` 阴影→`var(--shadow-glass)`、`.pty-panel` 底色→`var(--surface-sunk)`（与伪终端 `.term` 同档下沉面）、pty-bar 边框/文字→`var(--glass-border)`/`var(--el-text-color-secondary)`、滚动条→`var(--el-border-color)`、xterm 底色改运行时读 `.pty-panel` 计算值（xterm 不解析 CSS 变量）。复跑 `check-style-tokens` / `check-design-compliance` / `check-theme-tokens` 全 PASS，`pnpm check` / `pnpm test`（39 用例）exit 0，dist 重建 510,276 B / 24,211 B。
- 本地预览（用户 2026-12-03 授权停旧实例后从本 worktree 起）：vite http://localhost:7399/smart-terminal + 后端 :7301 存活；`GET /pty/meta` 实测 `{"supported":true,"maxSessions":8,"ticketTtlSeconds":60,"defaultShellId":"pwsh"}`。
- 环境坑登记：①从 Git Bash 起 dev-stack 会把 `SHELL=/bin/bash.exe` 继承进后端，使 `PreferDefaultShellId()` 误报 bash——须 `env -u SHELL pwsh -File scripts/dev-stack.ps1` 启动（本轮已如此）；②e2e globalSetup 会清杀本 worktree 残留宿主，跑 e2e 与保预览互斥。

## 用户实点反馈四缺陷修复（2026-12-03 第二轮，Verified）

用户预览实点反馈：①白色主题终端面难看；②下拉看不到终端列表；③默认终端非 ps7；④输入 `cd` 无 PSReadLine 历史建议。逐条浏览器复现定位（一次性诊断脚本，未入库）：

- **③④同根因（后端双默认源）**：复现实测「+」直开会话 `shellId=cmd`——meta 的 `DefaultShellId` 走 `PreferDefaultShellId()`（pwsh），而 `Create(null)` 的 `ResolveShell` 按检测列表顺序取首个 pwsh/powershell/cmd（cmd 排前）。cmd 无 PSReadLine ⇒ ④随③消。修复：`ResolveShell(null)` 优先取 `PreferDefaultShellId()` 结果（与 meta 同源），回落链保留。回归守卫单测 `Create_省略壳_用首选壳而非列表顺序`（列表顺序与首选刻意错位的陷阱桩）→ PtyTerminalTests **10/10 绿**。
- **②菜单被裁剪**：DOM 里菜单存在（10 项）但 `document.elementFromPoint` 命中 `.pty-bar`——`.tabbar{overflow-x:auto}` 裁剪了 `position:absolute` 子元素；原 e2e `toBeVisible()` 拦不住（裁剪元素仍有包围盒）。修复：`.quick-menu` 改 `position:fixed` + 开启时按 caret 视口矩形内联锚定（fixed 不受祖先 overflow 裁剪）。e2e 加强：真 `click()` 首个菜单项（Playwright 命中测试即回归守卫）并断言新建会话 `shellId='cmd'`。
- **①浅色主题终端面**：上一轮为过 design 门禁把固定深色改成 `--surface-sunk`（半透明黑），浅色主题下成灰底白字。修复：插件主题文件（token 定义层，门禁豁免）新增 `--pty-bg/fg/bar-fg/bar-border/thumb` 固定深色面，styles.css 只 `var()` 引用；`PtyTerminal.vue` 运行时读面板计算底色 + `--pty-fg` 传 xterm theme；`scripts/custom-tokens-allow.json` 登记 `--pty-` 前缀（理由含用户拍板记录）。
- **验证（真实浏览器 + 白色主题截图）**：修复后复跑诊断——`NEW_SESSION_SHELL= pwsh`、输入 `cd` 后缓冲区出现 PSReadLine 历史建议（`cd <本仓库根>\` 灰字预测）、菜单命中测试 `itemIsInsideMenu=true`。截图 `.temp/repro-shots/1-light-cd-suggest.png`（深色终端面+建议行）/ `2-quick-menu.png`（下拉 10 项含「默认」徽标）。
- **存量断裂补修（收口时发现的 `pnpm check` 红）**：宿主 `SmartTerminalStoryHost.vue` story 壳把 `PtyTerminal.vue` 拉进 tsconfig.app/ct 两个 program（ADR-0002 通道），但其 `@xterm/*` import 在宿主 program 内不可解析（插件目录向上无 node_modules 祖先）→ 按「vue 统一映射」同 precedent 给 `tsconfig.app.json` / `tsconfig.ct.json` 补 `@xterm/xterm`、`@xterm/addon-fit` 的 paths → `pnpm check` **exit 0**（vue-tsc + eslint 0 errors/28 存量 warning + 组件约定 PASS + shared-deps PASS）。
- **resize e2e 时序**：加强断言后测试 2 过；测试 1 的「服务端同步」比对原用固定 1200ms 等待，pwsh 重绘洪峰下控制帧排队误报（客户端 38x11 vs 服务端 122x31）→ 改轮询至一致（20s 上限），非产品缺陷（用户拖窗口实测同步正常）。**根因判定（2026-12-03 收口，Verified）**：轮询版双 worker 仍确定性失败 → ①活预览按测试1 完整时序回放（1280×720 视口、弹窗新建、`keyboard.type` echo 突发、缩 640×420、轮询）：**2ms 即同步、state=connected 全程**，产品链路排除缺陷；②`--workers=1` 复跑 → **2 passed**；③给 spec 加 `test.describe.configure({ mode: 'serial' })`（根因 = 测试2 并行连开 3 个 ConPTY 会话抢宿主线程池/会话资源，干扰测试1 的 resize 控制帧泵；仓内 im-gateway/design-system 有同型先例）→ 默认并行度复跑自动降为 1 worker，**2 passed (45.9s)**（/tmp/e2e-pty7.log、/tmp/e2e-pty8.log）。

## 自主交互走查（2026-12-03 第三轮，Verified）

用户追问「你自己走查过吗？交互不合理的改下」，遂以真实浏览器 + 真实 ConPTY 会话逐项点验 PTY 面板交互，发现并修复：

- **exited 态「重新连接」无效**：进程已退出后点「重新连接」只能回到退出态（走查实测）→ 改为「打开新终端」按钮（`st-pty-open-new`，`emit('openNew')` → `SmartTerminalView.onPtyOpenNew`：先 `closeTab(deadId)` 关掉死标签再 `quickOpenPty()` 直开默认终端，等价 Windows Terminal 重开页签）。`closed`（进程仍在、仅断连）态保留「重新连接」。
- **Esc 键语义**：原「+」下拉打开时按 Esc 不关菜单 → `onGlobalKey` 里 Esc 优先 `quickMenuOpen=false` 并 return，再走原弹窗关闭链。
- **复制/粘贴**：xterm 内建 Ctrl+C 在有选区时不落剪贴板（走查实测）→ `attachCustomKeyEventHandler`：有选区的 Ctrl/Ctrl+Shift+C 复制选区并 preventDefault，无选区 Ctrl+C 原样直达 shell；新增 capture 阶段 `paste` 监听（`sendToPty` 统一换行 `\r`，阻断避免双通路重复粘贴）与右键 `contextmenu`（有选区先复制、无选区读剪贴板粘贴，权限被拒回退提示「请用 Ctrl+V」）。hint 文案同步更新。
- **门禁**：宿主 `pnpm check` exit 0 / `lint` exit 0 / `pnpm test` 136 文件 1386 用例全绿；插件 `vue-tsc check` exit 0、`vitest` 8 文件 39 用例全绿；e2e `smart-terminal-pty.spec.ts`（serial）复跑 **2 passed (1.7m)** exit 0；`build-plugin-web -Plugin SmartTerminal` exit 0。走查截图存 `.temp/repro-shots/`（exited 按钮 / 下拉 Esc 收起 / 选区复制 clip / 右键粘贴）。

## Ctrl+C 中断根因与判定（2026-12-03 第四轮，Verified）

走查发现 PTY 面板按 Ctrl+C 不能中断运行中的前台命令（`ping` / `Start-Sleep`）。定位链：

- **前端已正确**（一次性诊断脚本，未入库）：WS 帧哨兵捕获到发送的单字节 `0x03`（`["3"]` = `String(Uint8Array[3])`），即 ETX 确实发出。
- **后端根因**（临时 `PtyCtrlCReproTests`，走真实 `PtySessionService→ConPtyProcess→cmd.exe/pwsh.exe` 产品路径，三用例）：`WriteInput("\x03")` 后 cmd `ping -n 30` 与 pwsh `Start-Sleep 25` 均**不中断**（`resumed=False`）、idle 态也**不回显 `^C`**（`hasCaretC=False`）；而同帧随后 `echo alive-check` 正常回显——证明输入通路存活，只是 **ConPTY 输入管道把 0x03 当字符事件入缓冲区，不像真实键盘那样合成 Ctrl+C 键事件，conhost 故不据 ETX 生成 CTRL_C_EVENT**。
- **尝试修复无效**：`ConPtyProcess.SendCtrlC()`（`FreeConsole→AttachConsole(child)→GenerateConsoleCtrlEvent(CTRL_C_EVENT,0)`，带吞信号 handler 防自杀）。复跑仍 `resumed=False`——跨进程 AttachConsole 对 ConPTY 伪控制台不投递信号到前台命令；裸版（无吞 handler）曾直接崩 testhost（信号回灌自身进程组）。
- **判定 = 回退，不引入侧信道**（依据 evidence-before-done + AGENTS §5）：侧信道既不能证明生效，其 `FreeConsole/AttachConsole` 又是**进程级**全局态——finally 只解绑子控制台、无法把宿主回附到它原来的控制台（无同控制台存活进程），运行实例 :51888 上第一次 Ctrl+C 即会永久剥离宿主自身控制台，风险不对称。故 `WriteInput` 恢复**纯透传基线**（node-pty 式），仅在 `ConPtyProcess.WriteInput`/`PtySession.WriteInput` 加注释登记该限制；删除一次性 `PtyCtrlCReproTests.cs`。收口：插件 `build` 0 error、`SmartTerminalTests` 过滤集 **65/65 绿**、前端 check/vitest 绿（见上轮）。
- **后续可选方案**（本期不冒险引入，可另立卡）：独立 helper 进程持子控制台投递 Ctrl+C，或前端加显式「中断」按钮走后端受控 kill-foreground 路径。当前兜底 = 关闭/重开会话（exited/closed 态已有对应按钮）。

## 诚实边界（Unverified，如实说明）

- **PTY 下 Ctrl+C 中断运行中的前台命令不生效**——ConPTY 输入管道无键盘 Ctrl+C 键事件合成、跨进程 AttachConsole 投递又不可靠且危及宿主控制台（详见第四轮根因）。裸 `\x03` 仍作字符到达 shell（对 vim 等自行处理 ETX 的程序无碍），但 `ping`/`Start-Sleep` 这类由 conhost 据 Ctrl+C 键事件中断的命令打不断。已知限制，如实登记。
- 运行实例 :51888 未侧载本插件新版（红线：agent 不停启用户进程）——发布走 plugin-publish-verify 流程后另行生效。
- ~~dev-stack 本地起服务路径本轮**不可用**~~（更新：用户 2026-12-03 授权「停掉旧实例再起新的」后，已停另一会话 2026-12-02 的陈旧实例并从本 worktree 起 dev-stack 预览；真实交互验证先于预览完成，走的是 e2e globalSetup 独立宿主，验证强度等同——真实浏览器 + 真实 ConPTY + 真实 WS）。
- 非 Windows 平台行为未实现（meta 报 supported=false，UI 无入口），属本期范围外。
