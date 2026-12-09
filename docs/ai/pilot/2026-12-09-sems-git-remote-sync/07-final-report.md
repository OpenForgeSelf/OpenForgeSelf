# AI-Native Pilot Result（最终汇报）

> 任务：sems Git 远端同步（fetch / pull --ff-only / push + ↑↓ 待同步计数）｜状态：**已提交至 `feat/sems-git-remote-sync`（未 push）**；UI 像素级走查已由 agent 完成（四场景截图 Verified），真实推送（↑N 归零）留待用户日常首次推送体验。
> 状态只报事实，禁止模糊表述。

## 1. Repository Understanding

- main 上 Sems 已有 Git 只读状态面板（03，porcelain v2 解析）+ 分支管理页签（04，for-each-ref/switch/安全删除），但解析器丢弃 `# branch.upstream` / `# branch.ab` 头——待同步计数是零新进程的免费增量。
- 服务层惯例：`SemsResult<T>` + 设计内失败（HTTP 200 + success=false + 中文原因）+ 参数列表传参（不经 shell）+ 操作后回读；`GitRemoteService` 完全同型。
- 前端惯例：`gitApi.ts` 薄封装 + `confirmOps.ts` 二次确认（取消零请求）+ 视图行内错误留痕；vitest include 只认 `*.test.ts`（发现 `gitApi.spec.ts` 存量盲区，本卡改名修复）。

## 2. Selected Task

把项目工作台 Git 栏从「本地视角」补齐为「远端视角」：↑N ↓M 计数 + 待提交徽标 + fetch / pull --ff-only / push 三操作，对齐 VS Code 的 Git 状态模型（用户拍板 B 档：安全拉取，零合并冲突）。

## 3. Changed Files

详见 05-evidence「Changed Files」（后端 5 + 测试 3 + 前端 5 + 文档 4 类，版本 1.5.0→1.6.0）。

## 4. Validation（验证记录，全部只读判据）

- build 0 error；Sems.Tests 109/109；monorepo vitest 141 文件 / 1447 用例全绿；lint exit 0（0 error / 32 warning）。
- Sems 过滤全量对表：4 失败均非本卡（RunnerService×3 基线既有；EngineeringPluginsControllerTests 为 main 陈旧断言 23≠24，归属 46b16c5f——**该断言已另卡修复落 main**（pilot 2026-12-09-sems-toolcount-assert-fix，提交 8c1f6fc0））。
- UI 像素级走查（Playwright + 真实登录 + 真实仓库，零 mock）：1 passed。四场景截图 `ForgeSelf.Web/screenshots/sems-git-panel-walk/01~04`：↑7 ↓0 渲染、推送确认弹窗全文（分支/上游/7 个提交）、fetch 真实执行留痕、无上游禁用态。
- 走查附带发现（非本卡、记 TODO）：① Sems 插件前端 dist 不入库，本地 dev/e2e 需 `scripts/build-plugin-web.ps1 -Plugin Sems` 出树构建后才可加载；② e2e 隔离宿主 ready 早于 XCode 反向工程建表（首查 Project 500 后自愈，~10s 窗口），e2e 基建既有问题。

## 5. 决策与偏差

- **特性卡编号 103 而非 049**：开工时误判下一个空号为 049，收尾核实 `docs/02-features/` 实际已到 102（100-102 为加密/GitHub 账号/运行实况），改用 103 并同步修正 pilot 00/03/04 引用。
- **gitApi.spec.ts → gitApi.test.ts 改名**：超出原计划文件清单，但属测试可执行性的必要最小修复（不改名则本卡前端测试根本不会运行）；已记录为存量盲区修复。
- **不加 MCP 工具**：与分支写操作口径一致（04 明确「避免未拍板的对外写能力暴露」），避开工具计数断言面。
- **版本 1.6.0**：沿用 1.4.0（分支）/1.5.0（提交分页）的 minor 递增惯例。

## 6. 待办与遗留

- 用户按 `Plugins/Sems/docs/05-git-remote-requirements.md` §5 清单做 UI 验收（含首次真实 push）。
- Sems TODO 新增：`EngineeringPluginsControllerTests` 陈旧断言修复建议（HaveCount(23)→24，归属 46b16c5f 作者确认）。
- 旧 worktree `wt-sems-git-panel`（未提交的 048 旧版实现）已按用户 2026-12-09 指令确认作废并删除（分支零独有提交，先核对后 `worktree remove --force` + 删分支）。
