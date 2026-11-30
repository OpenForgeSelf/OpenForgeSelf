# 00 Repository Understanding — t_8e3b3b63

> 阶段：Stage 0｜仓库现状实证（与本卡相关的切面）。

## 前端构建链（ForgeSelf.Web）

- `ForgeSelf.Web/package.json`：`"build": "npm run clean && vue-tsc -b && vite build"`；`clean` = `node scripts/clean.mjs`（不清 `*.tsbuildinfo`）。
- `vue-tsc -b` 为 solution build：根 `tsconfig.json`（`files: []`）引用四个项目 `app / node / e2e / ct`，各自独立 program。
- 版本（本 worktree 实测）：vue-tsc 2.2.12 / typescript 5.7.3 / vue 3.5.38。

## 插件前端进入宿主 program 的两条链

1. **app program**：`ForgeSelf.Web/src/components/*StoryHost.vue` 相对导入 `../../../Plugins/<X>/web/src/<X>View.vue`（画廊 story 壳）。
2. **ct program**：`ForgeSelf.Web/ct/plugins-define.d.ts` 头注：「跨包插件视图（Plugins/<X>/web/src）经画廊 story 壳进入本 program」；ct spec 挂载真实组件。

## 插件 web 包是独立 workspace

- `Plugins/DbAdmin/web/`、`Plugins/SmartTerminal/web/` 自带 `package.json` + lockfile（devDependencies 自带 typescript ^5.8.2 等）；本 worktree 只执行了 `pnpm -C ForgeSelf.Web install`，两插件目录均无 node_modules。
- 两插件 src 的外部 bare import 清单（grep 实证）：仅 `vue`（测试文件另有 `vitest`，不进 program）。

## 运行时既有决策（与本卡强相关）

- `ForgeSelf.Web/ct/vite.config.ts:16` 注释原文：「共享依赖别名到**宿主 node_modules 的同一份**：插件前端（Plugins/<X>/web）自己装了」——即运行时 vite 早已决定插件共享依赖用宿主单实例。
- `tsconfig.app.json` 头注：「插件源码为 JS 风格 SFC/工具函数，随 story 一起进本 program：只做类型检查、不检查 JS 内部（checkJs: false）」——类型层设计意图早已把插件源码纳入 program。
