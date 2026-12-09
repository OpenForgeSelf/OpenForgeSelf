# Evidence

> 阶段：Stage 7｜只记录实际发生的事情。每项标注来源等级：Verified / Inferred / Unknown。

## Task

PILOT：sems Git 远端同步（fetch / pull --ff-only / push + ↑↓ 待同步计数）（2026-12-09）

## Changed Files

后端：
- `Plugins/Sems/Services/GitStatusService.cs` — `GitStatusData` 加 `upstream/ahead/behind`；`ParseHeader` 增 `branch.upstream` / `branch.ab` 两头
- `Plugins/Sems/Services/GitRemoteService.cs`（新）— `Fetch` / `Push`（无上游自动 `-u` 首推）/ `Pull --ff-only`；`GIT_TERMINAL_PROMPT=0`；超时 fetch/pull 60s、push 120s；`GitRemoteErrors.Classify` 七类中文
- `Plugins/Sems/Controllers/ProjectsController.cs` — 注入 `IGitRemoteService` + 三个 POST 端点（git/fetch、git/push、git/pull）
- `Plugins/Sems/SemsPlugin.cs` — 注册 `GitRemoteService`（scoped）
- `Plugins/Sems/plugin.json` — 1.5.0 → 1.6.0

测试：
- `Plugins/Sems.Tests/GitRemoteServiceTests.cs`（新，10 个测试方法）— `NextPushArgs` 两步决策纯函数、错误全分类表、bare 远端 + 双 clone 集成回路（首推 / fetch 后 behind 可见 / pull 快进 / 分叉拒绝无合并提交）
- `Plugins/Sems.Tests/GitStatusParserTests.cs` — 追加远端头解析（有上游 / 无上游 / detached）

前端（`Plugins/Sems/web/`）：
- `src/gitApi.ts` — `GitStatusData` 三新字段 + `fetchGit/pushGit/pullGit` 三函数（成功均携带刷新后状态）
- `src/confirmOps.ts` — push 二次确认文案（列分支与待推送数）
- `src/workbench/views/ProjectGitView.vue` — 头部 `↑N ↓M` 徽标（upstream 非 null 才显示）+「N 项待提交」聚合徽标 + 三按钮（无上游禁用获取/拉取 + tooltip）+ 行内错误留痕
- `src/gitApi.spec.ts` → `gitApi.test.ts` — **改名修复**：vitest include 只认 `*.test.ts`，main 上该文件从未被执行；改名后原 6 用例复活 + 新字段/新函数用例
- `web/package.json` — 1.5.0 → 1.6.0

测试宿主适配：
- `ForgeSelf.Api.Tests/Plugins/Sems/SemsControllerTests.cs` — 控制器构造补第 4 参 `Mock<IGitRemoteService>`（纯构造适配，非行为改动）

文档：
- `docs/02-features/103-sems-git-remote-sync.md`（新）
- `Plugins/Sems/docs/05-git-remote-requirements.md`（新）
- `Plugins/Sems/TODO.md` — 版本行更新 + 新增陈旧断言条目
- `docs/ai/pilot/2026-12-09-sems-git-remote-sync/` 00-07 全链

## 验证记录（判据一律日志正文 / 退出码，非凭感觉）

| 项 | 结果 | 等级 |
| --- | --- | --- |
| `dotnet build ForgeSelf.slnx --nologo` | 0 error（/tmp/build2.log） | Verified |
| `dotnet test Plugins/Sems.Tests/Sems.Tests.csproj` | 109/109 全绿（含新增解析头 + 集成回路） | Verified |
| `dotnet test ForgeSelf.slnx --filter "FullyQualifiedName~Sems"` | 失败 4 = RunnerService×3（基线 v1 既有）+ `EngineeringPluginsControllerTests`（main 陈旧断言 23≠24，归属 46b16c5f，非本卡） | Verified |
| `pnpm -C ForgeSelf.Web lint` | exit 0，0 error / 32 warning | Verified |
| `pnpm test`（根，全 monorepo vitest） | 141 文件 / 1447 用例全绿（含改名后 `gitApi.test.ts`） | Verified |
| UI 像素级走查（Playwright e2e，2026-12-09） | 1 passed（3.7m），四场景截图见 `ForgeSelf.Web/screenshots/sems-git-panel-walk/` | Verified |

## AC 覆盖（02 → 证据映射）

- **AC1**（契约加字段 + 头解析三态）：`GitStatusParserTests` 远端头用例（有上游 / 无上游 / detached）+ Sems.Tests 109/109 — Verified
- **AC2**（↑↓ 徽标 + 待提交徽标渲染）：`gitApi.test.ts` 语义用例 + **UI 走查截图 01/04**（主仓 `main ↑7 ↓0` 真实渲染；无上游仓显示「未设置上游」且徽标隐藏） — Verified
- **AC3**（三端点 + 错误全分类）：`GitRemoteServiceTests` 分类全表 + bare 远端双 clone 集成回路（首推 / fetch / pull 快进 / 分叉拒绝） — Verified
- **AC4**（push 二次确认，取消零请求）：**UI 走查截图 02**（弹窗全文「确认推送分支「main」到 origin/main？将上传 7 个本地提交到远端。」+ 取消/确认按钮）+ **截图 03**（fetch 真实执行后「已获取，↑↓ 计数已按远端刷新」留痕、↑7 保持） — Verified
- **AC5**（防挂起 + 超时）：`GIT_TERMINAL_PROMPT=0` 注入 + fetch/pull 60s / push 120s 超时 + 分类表含认证/网络路径 — Verified

### UI 走查记录（真实登录 + 真实仓库，零 mock）

- 靶子：隔离 e2e 宿主（vite 7002 → publish 宿主 7102），经 `injectRealApiKey` 真实令牌登录；`POST /api/projects` 真实登记两个仓库——主工作区（`main…origin/main [ahead 7, behind 0]`）与本 worktree（feat 分支无 upstream）。
- 四场景：01 有上游渲染（↑7 ↓0 + 三按钮可用）；02 推送确认弹窗（文案含分支/上游/7 个提交，点取消零请求）；03 fetch 真实执行（GitHub 远端，留痕 + 计数保持）；04 无上游态（徽标隐藏 + 获取/拉取禁用 + 推送可点）。
- 走查过程发现并绕过（非本卡代码问题，见 07）：e2e 隔离宿主 ready 早于 XCode 反向工程建表（~10s 窗口，首查 Project 500 no such table，建好后自愈）。

## 存量发现（只记不动）

- `EngineeringPluginsControllerTests.Apply_Registers_EngineeringPluginService` 断言 `HaveCount(23)`，而 main 46b16c5f（第二大脑阶段 0，12-08）已增补 `sems_git_log` 成第 24 工具 → **main 上此测试即红**；基线文件 `scripts/test-baseline.txt` v1（11-28）早于该提交未收录。已记 Sems TODO。
- `gitApi.spec.ts` 命名与 vitest include（`*.test.ts`）不符 → main 上该文件从未被 vitest 执行过（存量盲区）；本卡改名修复。

## 环境事件（不影响结论）

- 开发中途 D 盘满载（0 可用）：新建 `GitRemoteServiceTests.cs` 曾被写空（0 行），腾出 5.1G 后重写并全绿；`GitRemoteService.cs` 本体未受损。
- 新 worktree 环境前置：`ForgeSelf.Web` pnpm install + `AgentHub/RuntimeWorker` node_modules 残缺重装后构建通过。
