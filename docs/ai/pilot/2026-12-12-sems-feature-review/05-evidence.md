# Evidence

> 阶段：Stage 5｜只记录**实际执行**的证据与来源等级。Task ID：2026-12-12-sems-feature-review

## 证据等级约定

**Verified** = 本批亲手跑过（附命令与读数）；**Inferred** = 读码推断；**Unknown** = 需运行时但本批未取得。

## AC 对照

| AC | 结论 | 证据（来源等级） |
|---|---|---|
| AC1 技能落盘（八分区 ≥65 项） | 达成 | `.agents/skills/plugin-feature-review/SKILL.md` 24326 B，八分区 A/B/I/V/X/T/G/R 共 65 条检查项，CRLF + UTF-8 无 BOM（**Verified**：文件字节与换行统计实测） |
| AC2 三处登记 | 达成 | `.agents/skills/plugin-development/SKILL.md`、`plugin-compliance-audit/SKILL.md`、`docs/04-standards/agent-workflow/a-workflow-core.md` 各命中 `plugin-feature-review`（**Verified**：grep 实测命中行） |
| AC3 报告 70 项逐项结论 | 达成 | `Plugins/Sems/docs/review-2026-12-05.md`（第三轮复核版）：A4 + B15 + I12 + V12 + X6 + T7 + G8 + R6 = 70 项，每项带证据等级与 file:line（**Verified**：文件实测） |
| AC4 亮/暗两态对比度实测 | 达成（数值取自基线 8a75a011 实测） | 真实宿主（dev-stack 7301/7399）+ 真 git 夹具，`getComputedStyle` 取生效 `color`/`background-color` 并向上合成半透明祖先，WCAG 相对亮度实算：亮色 3.18 / 2.80 / 2.78 / 3.12 / **1.63** / 2.50，暗色 5.63 / 4.81 / 8.76 / 5.59 / **2.39** / 9.25 / 17.47 / 16.54（**Verified**，8a75a011 基线；9e2a369b 基线上代码层与产物层逐字未变，运行时复测因宿主挂起未做 → 该项在第三轮记 **Unknown**） |
| AC5 后端运行时实测 | 达成（基线 8a75a011） | dev-stack 7301 + 真 git 夹具实测：无令牌 401、非法名 400、不存在分支 404、删当前分支 409、重复创建 409（**Verified**，8a75a011 基线） |
| AC6 结论可对上游强推复核 | 达成 | `git diff --stat 8a75a011 github/main -- <路径>` 对 `GitBranchService.cs` / `ProjectService.cs` / `RunnerService.cs` / `McpGatewayConfig.cs` / `McpGatewayServer.cs` / `PermissionProfileService.cs` / `pluginViewLoader.ts` / `workshop-forge.css` / `workshop-forge.contrast.test.ts` / `vitest.config.ts` 输出**为空** → 结论逐字延续（**Verified**）；e2e spec 仅一句注释改动（**Verified**） |
| AC7 交接卡 ≥12 张 | 达成 | `Plugins/Sems/docs/review-2026-12-05-handoff.md`：15 张卡（S1–S15），每张含现象+证据 / 修法 / 落点 / 验收命令 / 红线 / 依赖 + 速查表 + 可复制开场白（**Verified**：文件实测） |
| AC8 问题分流落两处 TODO | 达成 | `Plugins/Sems/TODO.md`（插件级，本批新增 11 条含第三轮 7 条）、根 `TODO.md`（新增 15 张卡小节 + 存量条目 6 条状态收口；根文件被 `.gitignore:80` 忽略不入库）（**Verified**） |
| AC9 工作日志落盘 | 达成 | `.forgeself/memory/2026-12-12.md`（11236 B）：输入拆解 / 完成记录 / 证据等级 / 5 条决策记录（**Verified**：文件实测） |
| AC10 提交内容卫生 | 达成 | 首跑 `check-commit-hygiene.ps1 -Staged` → FAIL 2（`hygiene.abs-drive`：`Plugins/Sems/TODO.md:24`、`review-2026-12-05-handoff.md:344`）→ 改写为不含盘符的表述 → 复跑 0 命中（**Verified**，复跑读数见本次提交输出） |
| AC11 Pilot trailer | 达成 | `.agents/skills/**` 不在 `scripts/pilot-exemption-allowlist.json`（豁免仅 `docs/**` / `Plugins/*/docs/**` / 根 `*.md` 等）→ 本 pilot 提供 00–07 八件工件，提交信息带 `Pilot: 2026-12-12-sems-feature-review`（**Verified**：`git check-ignore` + allowlist 读取 + hook 校验） |
| AC12 宿主不可用时记 Unknown | 达成 | 新基线 9e2a369b：宿主起不来（单独加载 AgentHub 即挂，二分实测：空插件目录 UP / `{AIAgent}` UP / `{AgentHub}` HANG×2）→ 第三轮运行时对比度复测与 e2e **未执行**，报告第三节与 T-01 明写「Unknown（被上游阻断）」，未沿用第二轮数值冒充（**Verified**） |

## 门禁实测（第三轮基线 9e2a369b）

| 命令 | 读数 | 等级 |
|---|---|---|
| `dotnet build ForgeSelf.slnx --nologo` | 首次 **FAIL 1 错误**（上游 `AgentHub.csproj:111`：`pnpm install exit=` 空）；按上游意图先出 Worker 产物后 → **0 错误 / 844 警告 / 6m17s** | Verified |
| `dotnet build Plugins/Sems/Sems.csproj --nologo` | **0 错误 / 0 警告 / 2.03s** | Verified |
| `pnpm -C ForgeSelf.Web lint` | exit 0，**0 error / 32 warning** | Verified |
| `pnpm -C ForgeSelf.Web design:check` | PASS：硬编码色值 **466**（基线 2501）；a=170（基线 209），b/c/d=0 | Verified |
| `pwsh scripts/build-plugin-web.ps1 -Plugin Sems` | PASS：index.js **228,135 B** / style.css **145,944 B** | Verified |
| `pnpm -C Plugins/Sems/web test` | **3 文件 / 42 例全绿**（14.12 s） | Verified |
| `node scripts/check-agent-trust.cjs` | **FAIL 5**（3× feature-map 选择器失配 + single-writer 41→42 + AGENTS.md 未登记信任闭环） | Verified |
| `dotnet test ForgeSelf.slnx --nologo` | 沙箱阻断（testhost `OpenProcess` 被拒 → `Win32Exception(5)`；单工程 / `--filter` / `vstest.console` / `--ParentProcessId:0` 四路同错） | Unknown（环境） |
| `pnpm -C ForgeSelf.Web test:e2e -- e2e/plugins/sems` | 未执行（宿主挂起） | Unknown（上游阻断） |

## 关键机制证据（第三轮新增）

- **`:root` 污染结构性必然**：`element-plus/es/components/*/style/css.mjs` 每个都 `import "../../base/style/css.mjs"` → `theme-chalk/base.css`（7848 B，1 个 `:root` 块）；Sems 新产物 2 个 `:root` 块、`--el-color-primary:#409eff` / `--el-bg-color-page:#f2f3f5` / `--el-color-error:#f56c6c` / `--el-text-color-primary:#303133`（全 EP 默认，宿主主题值为 `#B45309` / `#F4EEDF` / `#C0392B` / `#14110F`）——**Verified**（文件内容扫描）。
- **宿主挂起二分**：`-PluginsDir` + NTFS 联接子集 → 空目录 UP（10 s 绑定 7301）、`{AIAgent}` UP、`{AgentHub}` HANG（复现 2 次）——**Verified**（受控 A/B）。
- **上游 MSBuild 缺陷**：`AgentHub.csproj:106-112` 安装 Exec 跳过时属性为空 → `<Error>` 条件成立 → 构建失败；手工 `pnpm install` 正常（`Already up to date`）——**Verified**（两次复现 + 绕过验证）。

## 未验证项（Unknown）

- 9e2a369b 基线的运行时 token 取值与对比度数值（宿主不可用）；9e2a369b 的 e2e 结果；后端测试运行证据；AgentHub 挂起的内部死锁点；CI 远端流水线结果。
