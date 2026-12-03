# Final Report（07）

## 交付

- **后端 PTY 通道（SmartTerminal 插件，零新 NuGet）**：`Services/Pty/`（ConPtyProcess：ConPTY P/Invoke 自包含、std 句柄置空防继承宿主管道、移交端 Dispose、进程退出观察者；PtySession：环形缓冲 256KB 回放、30 分钟空闲回收、8 会话上限；PtyWebSocketPump：ttyd 风格帧协议）+ `Controllers/SmartTerminalPtyController.cs`（meta / sessions CRUD / ticket / resize / input / close / ws，一次性 ticket 60s 鉴权）+ `Models/SmartTerminalPtyModels.cs`；plugin.json 版本与端点登记。
- **前端真终端（xterm.js）**：`PtyTerminal.vue`（ANSI 渲染、FitAddon+ResizeObserver 尺寸同步、指数退避自动重连×3、退出/断开态与手动重连、只读调试观测口）+ `ptyProtocol.ts` 纯逻辑层（10 个单测）+ api/types PTY 契约 + `SmartTerminalView.vue` 集成（新建弹窗 PTY 类型、标签页生命周期、命令闸隔离——PTY 标签禁用一切代写 stdin 路径）+ 样式。
- **宿主基建修复**：vite '/api' 代理 `ws: true`；插件 web check 路径深度 bug 与 tsconfig 类型解析（依赖统一批遗留断裂）；宿主 package.json + @xterm/xterm、@xterm/addon-fit（MIT，仅内联进插件 bundle）。
- **e2e**：`smart-terminal-pty.spec.ts` 真实浏览器全链路冒烟（双向 I/O、端到端 resize、exit 帧、关标签、无 JS 异常）。
- **增量（用户追加）：Windows Terminal 式「+」快捷开终端**：`PtySessionService.DefaultShellId` + meta 下发 `defaultShellId`（系统环境默认终端单一真源）；tabbar 分体「+」——主按钮免弹窗直开默认终端（cwd 回落用户主目录）、箭头下拉列可用终端并标「默认」+「其他会话」入口、点外收起；空态「打开终端」快捷按钮；新建弹窗默认壳从硬编码 bash 改为跟随检测器。
- **二轮修复（用户实点反馈四缺陷）**：①终端面恒定深色（新增 `--pty-*` token 面 + xterm 运行时读取，浅色主题不再灰底白字；`--pty-` 前缀登记例外册）；②下拉菜单 `position:fixed` 锚定逃逸 `.tabbar` overflow 裁剪（此前 e2e `toBeVisible` 假阳性，已加真点击命中守卫）；③④后端 `Create(null)` 默认壳与 meta 同源（修复「meta 报 pwsh 实开 cmd」，PSReadLine 历史建议随之生效）。resize e2e 双 worker 确定性超时经「预览全时序回放 2ms 同步 + 单 worker 复跑绿」判定为**用例并行互扰非产品缺陷**，spec 已串行化（详见 05 二轮段）。

## Validation

- 后端：PtyTerminalTests **9/9 绿**（含增量 DefaultShellId 契约用例）；SmartTerminal 过滤集全插件套件绿（56+63）；`dotnet build` / `Category=Smoke` / 全量 `dotnet test` 按 AGENTS 四命令契约跑，全量红名单对 `scripts/test-baseline.txt` 集合 diff（无本卡新增红）→ 数字见 05。
- 前端：`pnpm check` exit 0；`pnpm test` 39 用例全绿；出树构建 index.js 504,756 B / style.css 22,634 B（dist 裸导入仅 "vue"）；`pnpm -C ForgeSelf.Web lint` 0 errors（28 既有 warning）。
- 真实交互：PTY e2e 用例1 **1 passed (1.3m)**——浏览器敲 `echo <marker>` 回显+输出双现、视口改 640×420 后服务端会话 dto 与客户端 cols/rows 逐值一致、`exit` 后状态条 exited。增量 e2e 用例2（快捷开默认终端）**1 passed (1.2m)**。截图 3 张落 `ForgeSelf.Web/screenshots/e2e/smart-terminal/`。

## 遗留与后续

- 运行实例 :51888 未侧载（红线不碰用户进程）；发布与页面更新走 plugin-publish-verify 流程（本地目录更新源主路径）后对运行实例生效。
- dev-stack：经用户授权停掉另一会话陈旧实例后，本 worktree 已起预览（vite :7399 + 后端 :7301，`env -u SHELL` 启动防 SHELL 污染）；注意 e2e globalSetup 会清杀本 worktree 残留宿主，跑 e2e 与保预览互斥。
- 非 Windows 平台无 PTY（meta supported=false 隐藏入口）；PTY 会话不跨宿主重启恢复，属 ConPTY 语义限制。
- 后续可选：tmux 风格多路复用、shell 集成 OSC 序列、移动端触摸键盘优化。
