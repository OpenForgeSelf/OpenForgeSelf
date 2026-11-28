# 00 Repository Understanding — t_05fa6cdf

- 仓库：铸己匣 OpenForgeSelf——.NET 宿主 + 插件（20 个）+ React 前端（ForgeSelf.Web，vite）+ e2e（Playwright，ForgeSelf.Web/e2e，~254 用例，chromium channel=chrome）。
- 基线对表机制（0号卡 t_4a95ae8f 落地）：唯一来源 `scripts/test-baseline.txt`，被 `scripts/check-agents-md.sh` 以 `BASELINE` 变量接线；③ 段对表 = dotnet 日志→基线单向 `grep -F`，命中=归属放行，未命中=新增红（exit 1）。后端段 v1=38 红已实测落盘；e2e 段 v0=Unknown 占位（本卡目标）。
- AGENTS.md 对表算法（预注册）：按红名单集合 diff 判责不按总数；新入基线必须附归属理由；「新增红挪进基线=洗绿通道，零容忍」。
- e2e 执行姿势：`cd ForgeSelf.Web && pnpm exec playwright test --config=playwright.config.ts`（globalSetup 发布隔离实例，per-worktree 端口 7102/7002 注册表认领，缺件 fail-fast）；list reporter 非 TTY 时错误详情在尾部编号错误区。
- 铁律：pwsh/重定向入口一律读日志正文判据（L199），exit code 仅辅助；环境红三类（NO_PROXY/TEMP/fresh-worktree 缺件）不进基线（L196 裁决）。
