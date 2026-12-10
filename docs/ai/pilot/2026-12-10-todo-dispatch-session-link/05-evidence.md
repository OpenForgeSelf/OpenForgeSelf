# Evidence — 待办下发会话深链（049）+ 缺漏收尾

## Verified（实测来源：本机命令直跑，exit code + 输出正文）

### AC1 TodoTracker「打开会话」深链（2026-12-10）

- 命令：`pnpm exec playwright test -g "049" --workers=1`（cwd ForgeSelf.Web）
- 结果：`todo-tracker` 049 用例 passed（下发外部假 agent Cli → dispatch → 详情「打开会话」→ by-key 换 id → 跳转 `/agent-hub?id=` → 任务选中 `ok-task--on`）。
- 截图：`ForgeSelf.Web/screenshots/e2e/todo-tracker/todo-tracker-open-session-deeplink.png`。
- 单测：`deepLink.test.ts` 7 passed + `projectOptions.test.ts` 6 passed（vitest，TodoTracker 域全绿）。

### AC2 AgentHub 深链 + 会话输入通道（2026-12-10）

- 同上命令：`agent-hub` 049 用例 passed（真实 OAR 委派 → 轮询 Succeeded → 深链 `?id=` → 任务选中 → 输入框断言）。
- 数据形态：一次性委派 Succeeded 后会话转 Closed → 输入框按设计禁用 + `.ok-hint` 透出「发送已停用：会话已关闭，不能发送」→ `inputPath=closed-disabled-hint-visible`（evidence log 落盘）。Open 可发送路径保留为防御分支。
- 证据日志：`ForgeSelf.Web/screenshots/e2e/agent-hub/agent-hub-deep-link-input.log`（含 model/status/sessionKey/steerResult）。
- 截图：`ForgeSelf.Web/screenshots/e2e/agent-hub/agent-hub-deep-link-input.png`。

### AC3 AIAgent 深链 + 「继续」状态机驱动（2026-12-10）

- 同上命令：`ai-agent` 049 用例 passed。
- 造数路径（mock 规则驱动，config/mock-llm.json 专用规则）：规划轮命中 → 纯文本 → 设计内回退单步计划；执行轮命中 → 调 `request_help` 出口工具 → Run 确定性落 Stuck（零等待）。
- 证据（ai-agent-deeplink-resume.log 的 liveEvents）：深链 `?planId=` → 面板 runRow「已卡住」→ 点「继续」→ resume 真实驱动状态机再次卡住 → 事件行透出「已暂停等待人工处理：mock 规则触发的确定性卡住」。
- 截图：`ForgeSelf.Web/screenshots/e2e/ai-agent/ai-agent-deeplink-resume.png`。
- e2e 总结论：`--workers=1` 顺序跑 **3 passed / 2.1m**（日志 `/tmp/e2e-049-fix6.log`，EXIT=0）。

### AC4 PC-045 守卫扩面（2026-12-10）

- 命令：`pnpm exec vitest run src/guards/plugin-ep-import.test.ts`（cwd ForgeSelf.Web）
- 结果：**5 passed**（4 个检测函数单测含反模式用例 + 1 个全仓插件 SFC 扫描无漏网）。
- 反模式用例实测价值：首版实现 kebab→Pascal 转换漏 `El` 前缀（`el-dialog`→`Dialog` 不在 EP 集合被跳过）→ 全量扫描将假阴性放行 → **反模式用例当场拦住检测器自身缺陷**，修复后全绿。
- lint：`pnpm -C ForgeSelf.Web lint` exit 0，0 error / 32 存量 warning（数量与基线一致）。

### AC5 build-frontend.ps1 编码修复（2026-12-10）

- 修复内容：`Get-PkgVersion` 的 `Get-Content -LiteralPath $pkg -Raw` 补 `-Encoding utf8`。
- PS 5.1 实测（powershell.exe -NoProfile，GBK 码页环境）：修复后 `(Get-Content -Raw -Encoding utf8 ... | ConvertFrom-Json).version` 对三插件 package.json 正确读出 `1.0.15` / `1.2.4`（修复前同环境无 -Encoding 时 ConvertFrom-Json 崩，见 .forgeself/memory/2026-12-10.md）。
- pwsh 7 全量构建链：`& pwsh -NoProfile -File scripts/release/build-frontend.ps1 -PluginsOnly` 前轮已实测通过（dist 重建成功，alias 扫描三 dist 无未解析 el-*）。

## Derived（推断，未经独立实测）

- CI 等价口径（workers=1）已本地复现，全并行口径下 runtime 探测可能超时（资源竞争，CI 无此问题）。
- 存量基线红（全量 111 failed 等）归基线卡 t_05fa6cdf，本卡未触碰。

### AC6 基线 v1.1 落位批（2026-12-10，用户授权按推荐方案执行）

- **e2e v1.1 增补**：`.temp/e2e-baseline-v1.log`（4761 行）经 `.temp/baseline-diff-049-v11.cjs` 集合 diff → 进 28 条与 TODO 判责分组一一吻合；追加 `scripts/test-baseline.txt`（v1 93 + v1.1 28 = 121 e2e 行，5 组归属注释）。
- **对表演练**：增补后复跑 diff 脚本 → **进 0**（109 失败全命中基线）/ 出 12 维持不放行。
- **盘符断言修复实测**：`dotnet test --filter "FullyQualifiedName~TodoDispatchFlowTests|FullyQualifiedName~OarTransportTurnSettleTests|FullyQualifiedName~OarWorkerClientTests|FullyQualifiedName~Guards_ActivePaths"`（bash 环境 = 盘符小写形态 = 当初致红环境，`DOTNET_CLI_UI_LANGUAGE=en` + 重定向读日志）→ **69/69 passed，exit 0，13s**（日志 `/tmp/verify-rerun.log`）。含：修复的 TodoDispatchFlowTests 全类绿 + 缩水 4 条复跑全绿。
- **缩水 4 条裁决**：单独过滤集稳定绿 + 本卡零后端代码改动（无修复 diff）→ 按「对表算法」flaky（全量并行态时序敏感）成立，**不放行出名单**（基线只增不减需另行 review）；下次全量再取数据点。
- **PC-011 台账索引补行**：`docs/11-troubleshooting/cases/README.md` 表格补 `2026-12-10-todo-dispatch-elimport-full-scan` 行（上轮遗留未提交件，定向验证 `ProblemClassRegistryTests` 5/5 绿）。
