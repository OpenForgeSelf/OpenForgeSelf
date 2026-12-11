# Sems 插件 TODO（插件级遗留）

> 条目格式：`- [ ] <事项>（P<优先级>，来源）`；完成即移除，不留 ✅ 堆积（AGENTS §7.5）。
> 当前版本：`plugin.json` 1.6.0（Git 远端同步，2026-12-09 随 feat/sems-git-remote-sync 落地，未发布未 push）；运行实例 `:51888` 上的版本以实例为准，未核实。

## ⬜ 待办

- [x] **git/status 深目录树超出 STJ MaxDepth=32 → 响应中途断流（P1，2026-12-10 拍板方案 A 已修复；2026-12-11 按用户指令折叠形态升级 + 前端提示）**：仓库含 ≥14 段深层未跟踪路径（如 `Tools/dotnet-counters/.store/**`）时，`BuildTree` 建 13+ 层目录树，System.Text.Json 默认 MaxDepth=32 在序列化中途抛 JsonException（响应头已发 → 连接掐断 → 前端拿到半截 JSON → DevTools 预览降级纯文本/UI 读取失败）。✅ 修复：`GitStatusParser.MaxTreeDepth=12` 封顶；✅ 形态升级（2026-12-11 用户指令）：达上限的目录节点标记 `folded=true`+`foldedCount=N`（WhenWritingDefault 省略 false/0，浅树 JSON 形状不变），深层子目录不返回（children=null），不再用合成文件叶；前端 `ProjectGitView` 折叠目录显示「深层 N 项已折叠」徽标、不可展开，`gitApi.ts` 类型同步。验证：单测 114/114（折叠形态 3 条改写 + 新增共存测试）、前端 vitest 42/42、全量 build 0 错误、sems dist 重建、隔离实例毒仓库端到端 200/24081B/JSON 合法/树恰 12 层/4 个折叠节点 folded 字段正确。

- [ ] **git/status「无改动返回纯文本」报告未复现（P2，来源:2026-12-10 用户报告+四路排查）**：用户报告干净工作区 `/api/projects/{id}/git/status` 返回纯文本而非 JSON。四路证据均无纯文本路径：① 读码——Controller `Ok(new{success,data})`，Service 全部失败分支（目录不可达/非仓库/超时/未装 git）也是 HTTP 200+success=false JSON，干净工作区 Parse(空)→空 groups；② 单测覆盖干净仓库绿；③ 实测 51888 九项目（全脏）+ 隔离实例注册真实干净仓库（upstream +0-0）端到端均 application/json；④ 12-08/12-10 两版前端 dist 均 `.json()`，GitStatusService 双版结构一致。401/404 均空体非文本。阻塞于用户观测缺失：待提供实际状态码+Content-Type+响应体原文。备注：PS `Invoke-WebRequest` 的 `.Content` 恒为字符串属观察方式；11-29 7dabc2f6 前端「双重解包」bug（API 200+JSON、UI 报读取失败）形态相似已修，两发布版均含修复。

- [x] **ForgeSelf.Api.Tests 陈旧断言：EngineeringPluginsControllerTests 期望 23 个工具，main 实际 24（P2，来源:2026-12-09 sems-git-remote-sync 全量对表）**：46b16c5f（第二大脑阶段 0，12-08）增补 `sems_git_log` 成第 24 工具未同步断言。✅ 已修复落 main：提交 8c1f6fc0（pilot 2026-12-09-sems-toolcount-assert-fix，经用户授权「把 46b16c5f 那个断言也同步到 main」），单跑 1/1 绿。

- [ ] **B1 规格功能（v1.2.0）未发布未走查（P1，来源:输入7，2026-10-30 更新）**：9 个规格工具已实现，连同既有 13 个共 22 个 sems_* 工具；验收标准覆盖与注册守卫已有单测。2026-10-30 `.temp/results-sems-b1b/sems-b1b.trx` 为 passed=103 failed=0。剩余：冒烟 e2e、dev-stack 源码走查、本地目录发布（须用户同意）、`:51888` 只读复验。运行时匿名 401 仍 Unknown。
- [ ] **安全：sems_add_command 接受任意 script，配合 sems_run_command 可在项目目录执行任意命令（P1，来源:输入1/2 读码发现）**：mcp-center 调用是否鉴权未核实；修复方式由用户另立任务决定，本任务不改。
- [ ] **运行实例 1.1.1 激活后只读复验（P1，来源:输入12/13）**：用户在 `:51888` 运行实例把 sems 更新到 1.1.1（激活 `current` 或页面自动更新）后，按 `plugin-publish-verify`「运行实例只读复验」执行：验 token 有效（401 立即上报）→ 注入 `forge_api_token` → 核 `.view-title` 版本徽标 = 1.1.1 → 走一条主链路并采中间态 → 截图存 `ForgeSelf.Web/screenshots/live-<端口>/` 并读图。只读、不点不可逆、不启停宿主。
- [ ] **sems e2e :261 负载 flake 加固（P2，来源:输入13 深档全量实测）**：4 worker 全量下「确认停止」后 `.run__item` 20s 不归零（期望 0 实得 1）；单跑 4/4 绿（53.8s）。与 RunnerServiceTests 并发 flake 同根。根治两处：① 宿主 `RunnerService.KillTree` 退出码判定加「进程已不存在视为成功」（host 侧，`taskkill /T /F` 返回非 0 时进程可能已退出）；② `RunPanel.vue` 停止后以 `list_runs` 真值兜底刷新，不依赖单次停止响应。
- [ ] **运行实例插件目录旧产物清理（P3，来源:输入1 发布实测；agent 删工作区外文件被拦，需手清或授权）**：`D:\src\tools\ForgeSelf\plugins\sems\versions\1.1.0` 与 `_backups\sems\1.1.0` 里的 `ForgeSelf.Abstractions.pdb`/`ForgeSelf.Core.pdb`（宿主共享 pdb 不应随插件包）；上游布局已「去 _backups」，`_backups/` 目录本身可一并清。

## 📌 宿主级/仓库级暂寄（根 TODO.md 随 worktree 销毁，先寄存在此防丢；处理时可挪回根队列）

- [ ] **批次E 存量红（7 项）收口（P2，来源:输入1 全量门禁实测；输入13 复跑实名定性）**：`WorkflowPlanningIntegrationTests`×6 + `ScriptRunnerDiIntegrationTests.GetRuntimes_...`（测试宿主缺插件 DLL/路由 404，`ForgeSelf.Api.Tests.csproj:74-87` 失效模式）。注意：原第 8 项 TerminalCommandGuard 大小写断言已实测 55/55 全绿（过时，移出）。
- [ ] **ApiKeyServiceTests 文件锁 flake 根治评估（P3，来源:输入13 全量复跑定性）**：`System.IO.IOException 无法删除要被替换的文件`——NewLife FileConfigProvider 在 Dispose/ctor 落 config 时文件被占用，每轮全量浮 1-2 例；单跑即绿。方向：测试独占 temp config 路径或 Save 带重试。
- [ ] **新 worktree 跑插件 UI e2e 前须先构建全部带界面插件的 web/dist（P2，来源:输入1 回归定位）**：待回写 `e2e-testing` 技能前置检查单。
- [ ] **e2e 隔离宿主 ready 早于 XCode 反向工程建表（P2，来源:2026-12-09 Git 面板 UI 走查实测）**：宿主日志 17:39:05「所有 XCode 实体表初始化完成」后，`Project`/`RunCommand` 实际由首次 API 访问触发的反向工程在 17:39:14 才建表（窗口 ~10s）；期间 POST /api/projects 500 no such table，建好后自愈。走查 spec 以 GET 预热轮询绕过；根治方向：globalSetup 就绪判据加「首个插件 API 200」探针，或宿主启动时同步触发全实体反向工程。
