# Repository Understanding

> 阶段：Stage 0｜事实盘点，只写实测到的事实。Task ID：2026-12-12-sems-feature-review

## 仓库与基线

- 仓库：`OpenForgeSelf`（铸己匣），.NET 10 + Vue 3 + Element Plus 的插件宿主；前端 `ForgeSelf.Web`，插件在 `Plugins/<X>`。
- 远端名 `github`（github.com/OpenForgeSelf/OpenForgeSelf），跟踪分支 `main`。
- 本批基线：上游 **两次强推重写**（第一轮 `525e7c6` → `8a75a011`，第二轮 `8a75a011` → `9e2a369b`）；第二次强推后 `8a75a011` 不再是 `github/main` 的祖先（共同祖先 `35baf75a`，449 提交分歧）。
- 对齐手法：`git stash push -u` → `git reset --hard github/main` → `git stash pop`（第二轮出现 `Plugins/Sems/TODO.md` 冲突，两侧保留合并）。

## 与本任务相关的关键事实（实测）

- 插件前端产物由 `scripts/build-plugin-web.ps1` 出树构建（宿主树内 vite 驱动），产物为 `web/dist/index.js` + `web/dist/style.css`；上游已删除 `pnpm -C Plugins/Sems/web build`。
- `element-plus/es/components/*/style/css.mjs` 每个都先 `import "../../base/style/css.mjs"` → `element-plus/theme-chalk/base.css`（7848 B，含 1 个 `:root` EP 默认 token 块）⇒ 任何引入 EP 组件样式的插件产物必带 EP `:root`。
- 宿主 `ForgeSelf.Web/src/utils/pluginViewLoader.ts:73-77` 用 `document.head.appendChild(link)` 追加插件样式（在主题 CSS 之后）⇒ 同特异性后者胜。
- 宿主主题真源 `ForgeSelf.Web/src/styles/themes/workshop-forge.css`：浅色 `:98 --el-color-primary:#B45309`、`:123 --el-color-error:#C0392B`、`:141 --el-bg-color-page:#F4EEDF`、`:150 --el-text-color-primary:#14110F`；暗色块 `:187/:214/:232/:240`。
- 宿主 vitest `ForgeSelf.Web/vitest.config.ts:31-41`：`include` 含 `../Plugins/*/web/src/**/*.test.ts`，`exclude` 含 `**/*.spec.ts`（排除优先）⇒ `.spec.ts` 用例静默不执行。
- 宿主 `plugins/AgentHub/AgentHub.csproj:106-112`：安装 Exec 有跳过条件，但 `<Error Condition="'$(RuntimeWorkerInstallExit)' != '0'">` 未考虑属性未赋值 ⇒ 属性为空即失败。
- `Plugins/McpCenter/Services/McpGatewayConfig.cs:20,42` 默认空令牌；`McpGatewayServer.cs:215-224` 空令牌直接放行；`ForgeSelf.Api/Services/PermissionProfileService.cs:81-83` 无匹配规则默认 Allow。
- 宿主前端与插件的既有审查方法学：`plugin-compliance-audit`（插件层合规）与 `plugin-development`（插件开发闭环）；缺「功能层（对不对/好不好用）」的审查技能。

## 门禁与提交约束

- 提交前钩子（`scripts/hooks/pre-commit`）：pilot 工件链、设计规范守卫（前端源码改动时）、问题类台账扫描、**提交内容卫生**（`scripts/check-commit-hygiene.ps1 -Staged`：暂存新增行禁绝对盘符/UNC/POSIX 用户目录/个人标识）、工程规则守卫。
- 提交信息钩子（`scripts/hooks/commit-msg`）：非豁免改动须带 `Pilot: <docs/ai/pilot 下的目录名>` trailer，且该目录工件链齐全。豁免表 `scripts/pilot-exemption-allowlist.json` 含 `docs/**`、`Plugins/*/docs/**`、根 `*.md`；**`.agents/skills/**` 不在豁免表内**。
- 工作日志真源：`.forgeself/memory/YYYY-MM-DD.md`（不入库）；根 `TODO.md` 为任务队列（`.gitignore:80` 不入库），插件级 `Plugins/*/TODO.md` 入库。
