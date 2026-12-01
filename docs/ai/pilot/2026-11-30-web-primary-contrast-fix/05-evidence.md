# 05 Evidence — 2026-11-30 主色实底文字透明修复

来源等级：**Verified**（本人/负责人本机实测；命令与日志正文如下，非转述）。

## AC1 语义归位复查
- `rg -n "^\s*color:\s*var\(--el-bg-color-page\)" ForgeSelf.Web/src` → **0 处**（旧写法清零；background 等背景用法按工单保留原样）
- `rg -c "--primary-contrast" ForgeSelf.Web/src` 合计 **20 处** = 18 处视图引用 + 2 处主题定义（亮 :root 段 #F4EEDF、暗 html.dark 段 #0B0908）
- 13 文件（12 视图 + 主题 css）改名后旧名 `el-color-primary-contrast` 全仓 **0 残留**；主题对比测试 workshop-forge.contrast.test.ts 不引用该 token 名，改名无影响

## AC2 三段门禁（改名后复跑）
- `pnpm -C ForgeSelf.Web lint` → exit 0："✖ 178 problems (0 errors, 178 warnings)"（既有警告，与本次无关）
- `pnpm -C ForgeSelf.Web check` → exit 0：vue-tsc 无错 + eslint 0 errors + "[component-conventions] PASS（story 6 个 / ct.spec 6 个）"
- `pnpm -C ForgeSelf.Web test` → exit 0："Test Files 133 passed (133)" / "Tests 1338 passed (1338)"（两次复跑：34.5s / 42.4s 均 0 失败；scripts/test-baseline.txt 的 38 红为 ForgeSelf.Api.Tests 后端套件，与 vitest 零交集，无新增红）

## AC3 主题 token 门禁
- 首次提交被 pre-commit 拦截：`check:theme` 报 18 处"未知的 Element token -> --el-color-primary-contrast"（--el- 前缀只认 EP 官方清单 element-tokens.json，生成物不可手改）
- 合规处理：token 改名 `--primary-contrast`（品牌扩展命名族，同 --border-brand/--gold-tint）+ 登记 `scripts/custom-tokens-allow.json`
- `node scripts/check-theme-tokens.mjs` → "Theme token check: OK（已校验 568 个 Element token；自定义 token 白名单 6 个命名空间 + 39 个独立 token）"
- 重新提交 pre-commit 全链 PASS：design:check（style-tokens 较基线减 2045 处）/ design-compliance / check:theme / check-commit-hygiene (files=15) / check-engineering-rules

## AC4 背景图模式效果（Verified）
- 临时 dev 实例 :7013（验证后已停；未动 7002 运行实例与任何宿主进程），写 forgeself:bg 开背景图模式（熔炉预设），.app-layout.has-bg-image 挂载、背景图 img naturalWidth>0
- 暗主题：「全部」标签与「打开」按钮 computed color = rgb(11,9,8)=#0B0908（主色底 #F59E0B）→ 可见
- 亮主题（禁用过渡稳态读数）：computed color = rgb(244,238,223)=#F4EEDF（主色底 #B45309）→ 可见
- 负责人像素级复核截图（screenshot-2026-11-30T14-32-58-447Z-e2ba4849.png）：「全部」标签橙底内出现清晰深色文字笔画群（#0B0908 系抗锯齿，每行 10-19px × 30 行字高）；修复前用户截图同位置 0 文字像素

## AC 逐条
- [x] AC1 语义归位（0/20 计数吻合）
- [x] AC2 lint/check/test 三段绿
- [x] AC3 check:theme PASS
- [x] AC4 背景图模式暗/亮两主题文字可见

## 改动面
- git status 核对：本次 15 文件（12 视图 + 主题 css + e2e + custom-tokens-allow.json）+ Pilot 工件；McpCenter/AgentHub 在途 5 文件（ListToolsToolFunction.cs、两个 plugin.json、McpCenterTests、docs/02-features/034-mcp-center.md）原样未动、未入暂存区
