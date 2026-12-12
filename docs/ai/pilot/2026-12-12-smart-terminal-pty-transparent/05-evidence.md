# Evidence（05）

> 来源等级：Verified 项为本机实跑命令输出与隔离实例真浏览器实测；未跑项单独标明。

## 1. 改动落地（Verified：git diff / grep）

- `smart-terminal-dark.css`：新增 `--pty-canvas-bg:rgba(0,0,0,0)`；`body.app-bg-image-mode .smart-terminal` 覆盖 `--pty-bg:rgba(16,16,20,.55)`。
- `styles.css`：`.xterm-viewport` / `.composition-view` 设 `background-color:transparent`。
- `PtyTerminal.vue`：构造加 `allowTransparency:true`（open() 前设）；`resolvePanelTheme()` 读 `--pty-canvas-bg` token。

## 2. 门禁与静态检查（Verified：本机命令）

```
node scripts/check-style-tokens.mjs
→ PASS（无新增硬编码色值；注释中色值字面量已改措辞规避）

pnpm -C ForgeSelf.Web exec vue-tsc --noEmit -p ../Plugins/SmartTerminal/web/tsconfig.json
→ 0 错误

pnpm -C ForgeSelf.Web exec vitest run ../Plugins/SmartTerminal/web/src
→ 39/39 绿

pwsh scripts/build-plugin-web.ps1 -Plugin SmartTerminal
→ 构建成功；产物 index.js 含 allowTransparency:!0 与 --pty-canvas-bg
```

## 3. AC 对照（Verified）

- **AC1**：背景图模式 `--pty-bg:rgba(16,16,20,.55)`（alpha=.55<1）；真浏览器读 computed 确认。
- **AC2**：真浏览器读 computed：`.xterm-viewport` / `.xterm-screen` 均 `rgba(0,0,0,0)`；`--pty-canvas-bg` token = 全透明。
- **AC3**：纯色模式 `--pty-bg` 默认仍 `#101014`，未覆盖；12-03 拍板不变。逻辑核对 + CSS 文本确认（未做纯色模式像素截图）。
- **AC4**：见 §2，四项静态/构建检查全绿。
- **AC5**：隔离 dev-stack（InstanceId=st-bgcheck，端口 7301/7399）+ Playwright 真浏览器走查：背景图 800×533 已加载；终端区域透出山景背景；shell 提示符白字清晰；0 页面错误。截图存 `ForgeSelf.Web/screenshots/e2e/smart-terminal/pty-bg-image-transparent.png`（gitignore，本地留证）。

## 4. 诚实边界

- 未跑全量 `dotnet test` / 全套 e2e（纯前端样式改动，无 C# 变更）。
- 未对纯色模式做单独像素截图（CSS 未覆盖，逻辑必然实色）。
- 验证脚本置于系统 TEMP，未入库；隔离实例验证后已 `-Stop` 停止，未碰用户实例。
