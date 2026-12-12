# Mini-Task：智能终端 PTY 面板在背景图模式下透出宿主背景

- **诉求来源**：用户反馈智能终端插件命令行区域「黑麻麻一片」，要求背景图模式下终端背景透明、融入主题。
- **承前**：用户 2026-12-03 拍板「终端面恒定深色，对齐 Windows Terminal 观感」；本次仅改背景图模式，不动该决定。
- **Interaction Design**：纯视觉样式调整，不改变 PTY 交互流程与信息架构。背景图模式下终端面板由实色黑改为半透明深底 + xterm 画布透明，透出宿主背景图；ANSI 浅字保持可读。纯色模式观感不变。

## 背景与目标

宿主 `bg-image-mode.css` 只覆盖 `--el-*`，管不到插件自定义 token。PTY 面板 `--pty-bg:#101014` 实色 + xterm.js canvas 自绘底色，双重黑底完全挡住背景图。需让终端区域在背景图模式下透出背景，同时守住终端可读性。

## 范围与改动

- `Plugins/SmartTerminal/web/src/styles/themes/smart-terminal-dark.css`：新增 `--pty-canvas-bg:rgba(0,0,0,0)`；背景图模式覆盖 `--pty-bg` 为半透明深底。
- `Plugins/SmartTerminal/web/src/styles.css`：覆盖 xterm 自带 `.xterm-viewport`/`.composition-view` 默认黑底为 `transparent`。
- `Plugins/SmartTerminal/web/src/PtyTerminal.vue`：Terminal 构造开 `allowTransparency:true`；`resolvePanelTheme()` 改从 token 读画布背景色。

## 验收对照

- AC1 背景图模式下 PTY 面板背景带 alpha（可透出背景图）→ 05
- AC2 xterm viewport/composition-view 与画布透明，不盖住衬底 → 05
- AC3 纯色模式终端观感不变（仍实色深底，不推翻 12-03 拍板）→ 05 / 06
- AC4 样式门禁、类型检查、单测、插件构建通过 → 05
- AC5 真浏览器验证透出背景图且文字可读 → 05

## 边界

- 允许：改上述 3 个源码文件；背景图模式下终端底色与 xterm 透明设置。
- 禁止：改宿主 `bg-image-mode.css`、其它插件、后端；改纯色模式终端深色策略；硬编码色值（须走 themes 层 token）。

## 风险

- L1：xterm `allowTransparency` 透明渲染性能略降；背景图偏亮时 ANSI 白字对比度下降（本次背景图实测清晰）。纯色模式零改动，无回归风险。
