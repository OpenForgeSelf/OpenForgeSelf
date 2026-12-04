# Evidence（05）

来源等级：除注明外全部 Verified（命令输出/日志正文摘录，2026-12-04 本卡实测，主仓 worktree main）。

## AC1 有效目录绑定（会话 Context + 全局工作区 + 持久化）

- `dotnet test ForgeSelf.slnx --nologo --filter "FullyQualifiedName~AgentFacadeProjectBinding"` →
  日志正文：「已通过! - 失败: 0，通过: 3，已跳过: 0，总计: 3，持续时间: 19 ms」（Verified）。
- 用例 SetSessionProject_WritesSessionContext_AndSyncsWorkspace：断言 ctx.Cwd 非空（经 project 面板 context.cwd 读回）+ workspace.ProjectRoot 非空。

## AC2 无效目录报错且不覆盖既有绑定

- 同上过滤集：SetSessionProject_InvalidDir_ReturnsError_KeepsPreviousBinding 通过；断言 error 非空、workspace.ProjectRoot 保持 before 值。

## AC3 项目面板 detail 带清单

- 同上过滤集：ProjectPanel_ReturnsProjectList_AndBoundContext 通过；断言匿名对象 projects 属性非空（FakeRegistry 预置 1 项）。

## AC4 前端纯函数单测

- `cd Plugins/AIAgent/web && pnpm run test`（vitest run）→ 日志正文：「Test Files 26 passed (26) / Tests 283 passed (283) / Duration 28.23s」（Verified）。
- 含新文件 project.panel.test.ts 5 用例（camelCase 解析过滤空 root / PascalCase 兼容 / 非数组空清单 / projectBoundRoot 读 cwd 兼容 Cwd / 联动语义）。

## AC5 出树构建 + 设计门禁

- `pwsh -NoProfile -ExecutionPolicy Bypass -File scripts/build-plugin-web.ps1 -Plugin AIAgent` → exit 0，日志正文：
  「vite v6.4.3 building for production... 33 modules transformed. built in 809ms」；产物 index.js 114859 bytes / style.css 54626 bytes（Verified）。dist 不入库（gitignore）。
- `node ../scripts/check-style-tokens.mjs` →「PASS：无新增硬编码色值，较基线减少 2035 处」（合计 466 / 基线 2501）。
- `node ../scripts/check-design-compliance.mjs` →「PASS：无新增设计规范违反」（a=170/基线 209，b/c/d 均 0）。
- `node scripts/check-theme-tokens.mjs`（仓库根执行）→「Theme token check: OK（已校验 568 个 Element token…）」exit 0。
  坑位记录：从 ForgeSelf.Web 子目录手跑会因相对路径报 TodoTracker 假红，必须仓库根执行（shared-deps 卡 06 第 5 条同型，已知坑）。

## AC6 四命令对表

- `dotnet build ForgeSelf.slnx --nologo` → exit 0，0 错误 / 614 存量警告 / 12.59s（Verified；警告为存量 xUnit1031 等，非本卡新增）。
- `pnpm -C ForgeSelf.Web lint` → exit 0（0 error / 28 warning，存量量级）。
- 定向测试见 AC1；全量 `dotnet test ForgeSelf.slnx --nologo` 对表 scripts/test-baseline.txt 见 07 收口。
- 冒烟：本卡为纯后端服务+插件前端，未触宿主启动面，以定向+全量对表替代（冒烟套件 9 用例不覆盖 AIAgent 面板；如实登记不做虚假宣称）。

### 全量对表（2026-12-04，干净 TEMP 轮，19m10s）

- 环境：MSYS bash 将 TEMP 指向 /tmp 会污染 dotnet 子进程环境，致 XCodeTestFixture 建库失败，
  报 `unable to open database file` 大面积假红；干净轮以 cmd 显式重设 TEMP/TMP 至用户本地 Temp 目录后重跑。
- 结果：4214 用例 / 174 红（Api.Tests）+ DbAdmin 1 + Sems.Tests 6；对表基线 v1 红名单集合 diff：
  baseline-hit 37 / non-baseline 138。本卡新增 AgentFacadeProjectBinding 3 用例全绿（不在失败清单）。
- **非基线 138 红归属判定（闭环，Verified）**：环境性竞态红，与本卡无因果。证据链：
  1. 失败形态集中 no such table（115 处：AIModel 29/StoredSecret 17/ChatMessage 13 等），但事后 dump 全量日志
     的 ForgeSelfTest_* 临时库显示 22 张表全部存在 → 运行期绑定被窃/竞态形态（XCodeTestFixture.ReassertBindingsIfStolen 注释记载同型）。
  2. stash 全部工作区改动 → 纯 HEAD `dotnet build`（0 错误）→ 同过滤集定向复验
     （TodoServiceTests|CredentialVaultStoreTests|ApiKeyServiceTests|WorkflowExecutorTests|AIModelFeatureTests）→
     91/91 全绿（.temp/head-verify2.log）。
  3. stash pop 恢复本卡改动 → 重建（0 错误）→ 同过滤集 + AgentFacadeProjectBindingTests →
     94/94 全绿（.temp/wip-verify.log）。
  → 同一组失败在全量并行下红、隔离运行（HEAD 与带改动两种状态）均绿 ⇒ 环境性竞态（全量跑时资源/时序压力），
  非代码回归。其余非基线红：GitBranchServiceIntegrationTests 6 红为本机 git config Permission denied（环境）；
  OarTransportTurnSettleTests 为 OAR Worker 不可用动态 skip；MafEngineGateTests.LegacyContract_Removed 为
  HEAD 既有提交 65c2cdf1 引入的 AgentHub 守卫红（先于本卡）。
  TODO 登记：见 07 收口段；基线 v1 尚未覆盖此类全量并行竞态红（e2e 段 v0=Unknown 同待 t_05fa6cdf）。

## AC7 AgentHub 版本对齐零代码

- `git diff HEAD -- Plugins/AgentHub/plugin.json` → 仅 `"Version": "1.0.11"` → `"1.0.12"` 一行（Verified）。
- 旁证：`OpenForgeSelfPluginUpdates/Agent中枢插件-1.0.12.2611302103.zip` 存在（11-30 发布，包内 plugin.json Version=1.0.12.2611302103）；docs/ai/pilot/2026-12-02-shared-deps-disclosure-head/06-review.md 第 3 条记录该 bump 为「他人在途改动」。

## 附带项

- `.agents/skills/e2e-testing/SKILL.md`：仅去 UTF-8 BOM（git diff 语义为第 1 字节删除），内容零变化；暂存区已有，随本卡一并入库。
- SKILL.md 不在 Pilot 豁免白名单（.agents/** 未登记），故随本卡 trailer 提交；豁免实测见下。
- 豁免预检：`pwsh scripts/check-pilot-exemption.ps1 -ChangedFilesPath <清单>` → FAIL（14 文件不在白名单），与「必须带 Pilot trailer」判定一致（Verified）。
