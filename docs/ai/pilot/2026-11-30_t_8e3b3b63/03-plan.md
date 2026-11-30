# 03 Plan — t_8e3b3b63

> 阶段：Stage 3｜取证驱动的实施计划。

## 方法：先复现取证，再归因，后修复

1. **复现基线**：`pnpm --dir ForgeSelf.Web build` 全量落盘（1231 error TS）。
2. **隔离复现**（scratch 工程，插件源码原样拷贝）：
   - 实验 B：vue 经 paths 映射可解析 → 真实 114KB DbAdminView.vue **0 错** → 证伪「大 SFC 推断丢失」。
   - 实验 C：vue 不可解析 → 45 错（TS7006×43 + TS2307），无崩塌 → vue-any 非充分根因。
3. **崩塌单因子定位**（compilerOptions 二分 + 对照）：
   - app 全选项克隆探针 → 412 错崩塌复现（签名 `Property 'X' does not exist on type '{}'`）。
   - 逐组剔除后锁定单因子：`types: ["vitest/globals"]` 可解析 + vue 不可解析 → 412 错崩塌。
   - `-p` vs `-b` 对照：同配置 `-p`（app 单项目）0 错；`-b` solution 615 错。
   - references 二分：`[app,node]` 0 错、`[app,e2e]` 0 错、**`[app,ct]` 615 错** → 翻转项 = ct program（插件 SFC 经 story 壳同时进 app/ct 两个 program；日志程序化 diff 证明 pre-fix 615 唯一站点 ×2 次重复上报）。
4. **修复**：
   - `tsconfig.app.json` + `tsconfig.ct.json`：paths 增加 `"vue": ["./node_modules/vue"]`，与 ct/vite.config.ts 运行时别名决策对齐（ADR-0002）。
   - e2e spec：`type Page` 改从 `@playwright/test` 导入（仓库惯例；fixtures/e2e 仅导出 test/expect）。
5. **验证**：三命令全绿 + git status 仅本卡文件。

## Files To Change

| 文件 | 变更 |
|---|---|
| `ForgeSelf.Web/tsconfig.app.json` | paths + `"vue": ["./node_modules/vue"]` + 注释 |
| `ForgeSelf.Web/tsconfig.ct.json` | 同上 |
| `ForgeSelf.Web/e2e/trust/feature-map-reach.spec.ts` | `import type { Page } from '@playwright/test'` |
| `docs/adr/0002-*.md` + `docs/adr/README.md` | ADR 短评 + 索引行 |
| `docs/ai/pilot/2026-11-30_t_8e3b3b63/*` | 本工件链 |

## 被否方案（记录避免复审重提）

- 为 build 增加插件 workspace 安装前置（`pnpm -C Plugins/*/web install`）：多两个安装步骤，CI/新 worktree 易漏；双 typescript 版本漂移（^5.8.2 vs 5.7.3）。
- `@ts-nocheck` / 把插件源码排除出 program：掩盖根因，失去画廊消费面类型检查。
