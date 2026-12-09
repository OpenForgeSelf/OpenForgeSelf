# AGENTS.md — 铸己匣（OpenForgeSelf）工作契约

> 唯一工作契约，五段。流程细则与工程规则 → `docs/04-standards/agent-workflow/README.md`（Part A 工作流 / Part B 不变规则）；
> 架构决策 → `docs/adr/`（§4）；技能 → `.agents/skills/`（宿主/插件任务必读 `plugin-development`）。
> 本文件由 `scripts/check-agents-md.sh` 机械守护（五段齐备 / 测试断言 / 命令实测块）；决策依据 ADR-0001。
> 开发类任务仍走 AI-Native 九阶段闭环（`docs/ai/pilot/` 工件链由 pre-commit 硬拦，不再在此重复规则）。

## 1. 命令契约

四命令按 2026-11-27 实测登记（证据：`docs/ai/pilot/2026-11-27-t_4a95ae8f/05-evidence.md`）。
**证据双轨（ADR-0001）**：bash/脚本类（dotnet 直调、pnpm、check 脚本）以 **exit code 为判据**；pwsh 入口按仓库铁律**重定向读日志正文**（PASS/通过数），exit code 仅辅助。每条证据可复制贴出。

| 命令 | 用途 | 实测基线（2026-11-27，worktree t_4a95ae8f） |
|------|------|------|
| `dotnet test ForgeSelf.slnx --nologo` | 后端中档全量 | 4399 用例 / 38 红（全部命中基线，对表绿）/ 23m4s |
| `dotnet build ForgeSelf.slnx --nologo` | typecheck | exit 0，0 错误 / 1847 存量警告 / 48s |
| `pnpm -C ForgeSelf.Web lint` | lint（前端 eslint） | exit 0（0 error / 178 warning）/ 16s |
| `dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"` | 冒烟 | exit 0，9 用例 / 26s |

- 环境前置：新 worktree/新 clone 先 `pnpm -C ForgeSelf.Web install`（根 `pnpm install` 仅 dev-stack 需要；postinstall 自动装 git hooks）
- `- 基线红先对表再判责`（L249 原文，逐字保留）：
  > **基线红先对表再判责**：本 worktree 全量并非全绿（后端 1516/13 红、e2e 102 passed/82 failed，多为环境依赖与陈旧断言；PILOT-050 起后端测试总数因 040-B1 新增已超 1686，基线数字以最近一次全量日志为准）。跑完全量先比对基线清单（项目记忆 `project-baseline-test-reds` / `TODO.md`），**新增的红才是我的**；非我的红也要给真实报错 + 归属并记 TODO，不许一句「无关」带过。
  注记（superseded，2026-11-28）：L249 原文 2026-09 写就的「1516/13 红」「102 passed/82 failed」计数已过时——旧记 13 与 TODO 旧记 32 **双双判旧**（套件已长大：仅 ForgeSelf.Api.Tests 即 4072 用例）。现行唯一权威基线 = `scripts/test-baseline.txt` v1（后端段 38 = 失败**用例**数，非失败类数；e2e 段 v0 = Unknown，独立卡 t_05fa6cdf 落地）。此后对表**只认基线文件**，旧数字不再作判责依据。
  基线清单现在落 `scripts/test-baseline.txt`（后端段 v1 = 38 红，e2e 段 v0 = Unknown，独立卡 t_05fa6cdf 落地）；新入基线必须附归属理由，只增不减需 review 同意。
- **对表算法（预注册，2026-11-28）**：按**红名单集合 diff** 判责，不按总数——总数相等 ≠ 无回归。
  进 = 新增红，归当卡；出 = 名单缩水**必须审计**：仅当缩水对应当卡（或明确归属卡）的修复 diff（代码变更或测试修复）、或带同卡说明/ADR 的测试删除时放行；删/禁/skip 测试导致缩水而无说明 = 当卡红打回；flaky 当轮未跑按复现标记流程处理，不计为修复。
- `- 取读数`（L199 原文，逐字保留）：
  > **取读数**：判据一律看**日志正文**（`*> <log>` 重定向后读），**不许拿 exit code 当证据**；PowerShell 工具**可能不回显 stdout**，没回显 ≠ 没跑（先重定向再读，别重复执行）。
- PowerShell 入口一律 `pwsh`（禁 `powershell` 5.1；`.ps1` 带 UTF-8 BOM）；判定看日志正文 PASS/通过数
- 禁止：一次性 `temp/*.cjs` 当验证；绕过 `scripts/dev-stack.ps1` 手起宿主/vite；`build.ps1`（打包发布链）不在此契约内
- 上述四命令被 check 脚本逐条执行（test 段含基线对表）：
<!-- check-agents-md:commands:start -->
dotnet test ForgeSelf.slnx --nologo
dotnet build ForgeSelf.slnx --nologo
pnpm -C ForgeSelf.Web lint
dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"
<!-- check-agents-md:commands:end -->

## 2. 分层规则

依赖 DAG（2026-11-27 逐 csproj ProjectReference 实测；review 对照本节机械判定 diff 中的新增引用）：

```
Core ← Abstractions ← Host ← Api                Api → Plugins/* 与 UpdateAgent：
                └────── Tray                        仅允许 ReferenceOutputAssembly=false
UpdateAgent（零内部引用）  Bootstrapper（零内部引用，动态加载宿主）
Plugins/<X> → Core + Abstractions（20 个插件一致）   测试工程 → 被测工程
```

- **Core**：禁止引用任何内部工程；**Abstractions**：只可引用 Core；**Host**：只可引用 Abstractions；**Tray**：只可引用 Host
- **Api**：可引用 Host/Core/Abstractions；对 Plugins/* 与 UpdateAgent 只允许构建顺序引用（`ReferenceOutputAssembly=false`），禁止程序集引用
- **Bootstrapper / UpdateAgent**：保持零内部 ProjectReference（根启动器与更新器经动态加载解耦；新增引用须 ADR）
- **插件 Plugins/<X>**：只可引用 Core + Abstractions；禁止引用 Api/Host/其他插件
- 跨层穿透禁令：下层引用上层 = 禁止；生产代码引用测试工程 = 禁止
- 测试工程：只引用被测工程（既有例外：Api.Tests 引用 Abstractions.Tests；不在 slnx 的测试工程不受契约保护）；占位测试机制见 §1 基线条款与 sanity_*.cs 约定（仍须断言最小真实行为，删占位须同卡补真测试）

## 3. 公共契约

公共契约 = `ForgeSelf.Abstractions` 公共类型 + 插件 `plugin.json` 清单 + 宿主 HTTP API 形状 + `scripts/*` 门禁脚本与 hooks 的行为。

- 修改流程：影响面分析（列出全部消费方）→ 通知消费方（卡片评论）→ 兼容期优先（新增可选、旧路径保留过渡）
- **破坏性变更**（签名/语义/清单字段改名删除/脚本行为变化）：必须先写 ADR（Accepted）再动代码
- plugin.json 的 `Id / EntryAssembly / EntryType / Permissions / frontend.entry` 为冻结字段，改动须 ADR
- 门禁脚本（`scripts/check-*`、`verify-pilot-*`、hooks）行为变更属公共契约变更，同步通知调用方

## 4. ADR

- 位置 `docs/adr/`，规范与索引见 `docs/adr/README.md`：`NNNN-kebab-title.md`，必备 Status/Context/Decision/Consequences
- 谁写：任何 agent 可起草（Proposed）；review 放行置 Accepted；tl merge 时核编号与格式
- 触发最低集：本契约五段的任何修改 / 公共契约破坏性变更 / 分层依赖方向新增 / 推翻既有 ADR

## 5. 安全红线

- **密钥/凭据不入库**：API key、token、连接串走运行时设置（ForgeSetting）或环境变量；入库只允许 `.env.example` 模板（真实 `.env` 必须 gitignore）；发现泄漏立即作废轮换
- **危险命令**：禁止停/启/杀**用户运行中的**宿主实例（含 `:51888` 发布实例）与不可逆写（删库、清目录、覆盖用户数据）；测试禁删数据库文件/目录。
  保护对象是「用户在用的那个实例」，不是「宿主进程」这个类别。**正向许可**：agent 为本地验证可自由起停自己拉起的**隔离实例**（`scripts/dev-stack.ps1` / e2e globalSetup，三件套隔离：独立 InstanceId + DataRoot + 端口；teardown 只杀本次进程），**无需问用户**——本地验证直接用隔离实例，不要因「宿主不能动」停下。
  判定依据看三件套环境变量与实际端口，**不靠进程名猜测**；可见外部动作（弹浏览器标签等）仍按 SOUL.md 先问。详见 ADR-0004。
- **依赖引入**：新增第三方依赖（NuGet/npm）须在卡片/PR 说明理由、许可证与体积代价；优先复用既有依赖
- **鉴权/输入校验**：新增 HTTP 端点默认走宿主令牌鉴权（forge_api_token）+ 入参校验；插件端点不得绕过宿主鉴权中间件

<!-- OPENWIKI:START -->

## OpenWiki

This repository uses OpenWiki for recurring code documentation. Start with `openwiki/quickstart.md`, then follow its links to architecture, workflows, domain concepts, operations, integrations, testing guidance, and source maps.

The scheduled OpenWiki GitHub Actions workflow refreshes the repository wiki. Do not hand-edit generated OpenWiki pages unless explicitly asked; prefer updating source code/docs and letting OpenWiki regenerate.

<!-- OPENWIKI:END -->

<!-- CODEGRAPH_START -->
## CodeGraph

In repositories indexed by CodeGraph (a `.codegraph/` directory exists at the repo root), reach for it BEFORE grep/find or reading files when you need to understand or locate code:

- **MCP tool** (when available): `codegraph_explore` answers most code questions in one call — the relevant symbols' verbatim source plus the call paths between them, including dynamic-dispatch hops grep can't follow. Name a file or symbol in the query to read its current line-numbered source. If it's listed but deferred, load it by name via tool search.
- **Shell** (always works): `codegraph explore "<symbol names or question>"` prints the same output.

If there is no `.codegraph/` directory, skip CodeGraph entirely — indexing is the user's decision.
<!-- CODEGRAPH_END -->
