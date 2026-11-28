# Evidence

> 阶段：Stage 7｜**只记录实际发生的事情**，不得根据代码推测测试结果。
> 每个验证项标注来源等级：Verified（亲自跑过，有真实输出）/ Inferred（凭代码推断）/ Unknown（未验证）。禁止混用。
> ⛔ 禁用表述：「应该可以」「理论上通过」「看起来没问题」「大概率是」「估计可以」。

## 验收标准对照（AC 覆盖，qa 核销入口）

- **AC1** 五段齐备且为可执行内容、非占位符 → 证据：check ① 段结构校验绿（五段标记逐个命中）+ 落位后 `AGENTS.md` 98 行/8,852 B（63KB 收敛 86%），五段终稿内容见本目录 `AGENTS.draft.md` 正文；占位符扫描 ② 段同绿。
- **AC2** 四命令可复制直接运行且返回 exit code → 证据：下方 Build（typecheck）/ Unit Test（全量对表）/ Smoke Test / Lint 四节逐条命令 + exit code；pwsh 入口双轨按日志正文判（各节已注明）。
- **AC3** review 对照分层与公共契约可机械判定 → 证据：AGENTS.md §2 分层规则（ProjectReference 许可矩阵）+ §3 公共契约（破坏性变更需 ADR）；机械锁 = Smoke Test 节 SolutionContractSmokeTests 9/9 exit 0（分层引用违规即红）。
- **AC4** check 红绿双路径均有 exit code 证据 → 证据：下方「check-agents-md.sh 红绿双路径」节——红路径三变异（删段/占位符/空断言）逐条 rc=1；绿路径预演 ×3 + 正式（默认路径）PASS exit 0。

## Task

PILOT-2026-11-27-t_4a95ae8f（铸己匣 0号卡：AGENTS.md 收敛（五段）+ 命令契约实测）

**证据头（as-of）**：基线与四命令实测的代码锚点 = worktree HEAD `e6b1950be1ee5e8ab8df3a2337c8f5e7861d7882`（分支 `forge-self/t_4a95ae8f-0-agents.md`；AGENTS.md 收敛落位前、业务代码零改动）。唯一例外：§9 的 ConfigUnifierTests.cs 隐式断言显式化（2026-11-28 落盘，语义等价重写、该测试两版均通过，38 红名单不受影响）。

## Changed Files

- `AGENTS.md` — 收敛重写（477 行 / 62,780 B → 五段 ~110 行）**[PENDING：受保护指令文件，写入需守卫批准按钮，见 §11 事件链]**
- `scripts/check-agents-md.sh` — 新增（五段结构 + 命令契约块 + 测试存在性/断言非空机械门禁；ADR-0001；含 ①②红短路③ 与 `AGENTS_MD` 可测性覆盖）
- `scripts/test-baseline.txt` — 新增（后端 38 红名单 v1 + as-of 证据头 + 口径注记）
- `docs/adr/0001-agents-md-convergence-and-check-gate.md` — 新增（Accepted）
- `ForgeSelf.Core.Tests/SolutionContractSmokeTests.cs` — 新增（`[Trait("Category","Smoke")]` 冒烟，9 用例）
- `ForgeSelf.Api.Tests/Unit/ConfigUnifierTests.cs` — 隐式断言显式化（`Record.Exception` + `Assert.Null`，语义等价；归档 PC-053，见 §9）
- `docs/ai/pilot/2026-11-27-t_4a95ae8f/` — 工件 00-07 + `AGENTS.draft.md`（终稿快照：去头注 7 行即落位内容）
- `TODO.md` — 本机 gitignore 活队列，不入库，不列变更面

## Build（typecheck）

Command:

```bash
dotnet build ForgeSelf.slnx --nologo
```

Result: PASS（来源等级：Verified）

- 2026-11-27 attempt-1：exit 0，0 错误 / 1847 警告（全量重建）/ ~48s
- 2026-11-28 复测：exit 0（rc=0，增量）/ 0 错误 / 14.35s

## Unit Test（全量对表）

Command:

```bash
dotnet test ForgeSelf.slnx --nologo
```

Result: 基线对表绿（来源等级：Verified，见 §6 复跑明细）

- 2026-11-27 attempt-1：4399 用例 / 38 红（全部 ForgeSelf.Api.Tests）/ 23m4s → 逐 FQN 落 `scripts/test-baseline.txt` v1
- 2026-11-28 复跑：§6

**基线对表算法（预注册，tl #61-C + review #62 出向锚）**：按红名单**集合 diff** 判责，不按总数：

- 进向 `本次红 ∖ 基线红`：新增红 → 归当卡，block；
- 出向 `基线红 ∖ 本次红`：名单缩水 → 必须审计：仅当对应当卡（或明确归属卡）的**修复 diff**（代码变更或测试修复），或带同卡说明/ADR 的测试删除时放行；flaky 走复现标记流程，不计为修复；
- 总数相等 ≠ 无回归（38→38 但名单换了 = 一进一出，照判）。

**13/32/38 三源收口（tl #61-D）**：旧 AGENTS.md L249「13 红」与 TODO「32 既有失败」双双判旧（套件已长大：仅 Api.Tests 即 4072 用例）。此后对表**只认 `scripts/test-baseline.txt`**（v1；38 = 失败**用例**数，非失败类数）。旧条款处置 = superseded 注记（丢弃清单 §7 注 2 + AGENTS.draft.md 增补段），留指针不删。

## 基线对表（2026-11-28 复跑，集合级 diff）

Command（同 Unit Test）：`dotnet test ForgeSelf.slnx --nologo`——2026-11-28 实测 **失败 38 / 通过 4034 / 总计 4072 / 14m57s**（ForgeSelf.Api.Tests，同 as-of 锚 `e6b1950be1ee5e8ab8df3a2337c8f5e7861d7882`）。

提取：失败行 FQN（`grep -E '^\s*失败' <log> | grep -oE 'ForgeSelf\.[^[:space:]]+'`；剔除汇总行 `.dll` token 污染 1 项）→ 38 FQN。

对表（预注册算法，`comm -13` / `comm -23` 集合 diff）：

- 进向（新增红，归当卡）：**0**
- 出向（名单缩水，须审计）：**0**
- `diff base-reds.txt cur-reds.txt` → **IDENTICAL（38/38 集合级全命中）**

**判定：基线对表绿（无进无出，双向归属放行）。** 本次复跑与 attempt-1（2026-11-27）红名单逐 FQN 一致——无新增红归当卡，无缩水需审计，无 flaky 出现。

## Smoke Test

Command:

```bash
dotnet test ForgeSelf.slnx --nologo --filter "Category=Smoke"
```

Result: PASS（来源等级：Verified）

- 2026-11-27 attempt-1：exit 0，9 用例通过 / 26s
- 2026-11-28 复测：exit 0（rc=0，9/9 通过）

## Lint（Static Analysis）

Command:

```bash
pnpm -C ForgeSelf.Web lint
```

Result: PASS（来源等级：Verified）

- 2026-11-27 attempt-1：exit 0，0 error / 178 warning / 16s（前置 `pnpm -C ForgeSelf.Web install`）
- 2026-11-28 复测：exit 0，0 error / 178 warning

**lint 口径裁决记录**：`dotnet format`（全量 / whitespace 两口径）均 exit 2（存量违规）→ 按卡交付物「不重构现有构建体系」淘汰，选定 `pnpm -C ForgeSelf.Web lint` 为 lint 契约命令；`dotnet format` 存量治理不进本卡（独立工程决定，未立项）。

## check-agents-md.sh 红绿双路径

### 红路径（三变异，2026-11-28 实测；判据 = bash 轨道 exit code）

| 变异 | 操作 | exit | 关键输出（原文摘录） |
|---|---|---|---|
| 1 删段 | `sed` 删除 `## 3. 公共契约` 标题行 | 1 | `[FAIL] ① AGENTS.md 缺段：## 3. 公共契约` + `[FAIL] ① 段正文过薄（<3 非空行）：## 3. 公共契约` |
| 2 占位符 | 正文追加 `TBD 待补充探针行` | 1 | `99:TBD 待补充探针行` + `[FAIL] ① AGENTS.md 含占位标记（列出如上）` |
| 3 空断言 | 新增 `ForgeSelf.Core.Tests/SanityMutationProbe.cs`（`[Fact]` 无断言，验证后已删） | 1 | `[FAIL] ② 空断言测试文件 …（列出探针）` |

三变异输出均含 `[info] ③ 跳过命令实测块（①② 结构校验已失败 N 项，先修复结构再跑全量实测）`——①② 红短路 ③，变异红路径**秒级失败**（全程 <15s，ADR-0001 §3 语义实测达成）。变异 3 副产物：② 段首跑暴露存量空断言 1 例（ConfigUnifierTests.cs，§问题类归档）。

**qa 复现方法**：`AGENTS_MD=<变异文件路径> bash scripts/check-agents-md.sh`（`AGENTS_MD` 环境变量覆盖被检文件，默认行为不变；免改仓库根）。

### 绿路径预演（AGENTS_MD=draft 模式，两轮）

| 轮次 | ①② | ③ 全量实测 | exit | 说明 |
|---|---|---|---|---|
| 预演 1 | 绿（五段齐备；测试文件 377 个断言全非空） | 新增红 **3**（ProblemClassRegistryTests 的 Cases/FrontMatter/Ledgers——**对表算法当场抓到本次落盘的 PC-053/case 未按台账 frontmatter 注册**） | 1 | 预演抓真红：PC-053/case 补 frontmatter（10 必填键 + `pc` 引用）+ 两处 README 台账行后消除 |
| 预演 2 | 绿 | 基线命中 37 / **新增红 2**（InstallGitHooksGuardTests 中文断言确定性红 = **PC-011 测试面新实例**，RunInstall 改走 ProcessOutputText 真源裁决修复 rc=0；ForgeConfigTests 一例单独复跑即绿 = 并行污染 flaky）+ **出向 1**（PC-004 Guards 摇摆见下） | 1 | 预演抓真红 #2：InstallGitHooksGuardTests.cs RunInstall 重写为 `ProcessOutputText.Capture/Decode`（PC-011 唯一裁决范式），定向复跑 rc=0；case `2026-11-28-installgithooks-guard-decode-mismatch` 归档挂 PC-011 |
| 预演 3 | 绿 | 基线命中 **37** / **新增红 0** / **出向 1**（DesignSystemTests.ExecuteAsync_空参数_不抛——总数 4072 闭合证明其跑了且绿；定向 3 连跑 rc=0/2 用例全绿 → 归属 **flaky**，非修复非删除，基线行保留、处置记 TODO 归独立卡） | **0** | 绿路径 exit 0 实证（15m46s；`check-preview3.log`）；Guards_ActivePaths 本轮回归基线命中（预演 2 的摇摆判 flaky 确认） |

**预演 2 的 37/38 出向说明（名单缩水审计）**：预演 2 出向 1（Guards_ActivePaths 时序摇摆）已在预演 3 复核——Guards 回归基线命中，属并行时序 flaky；预演 3 自身出向 1 = DesignSystemTests.ExecuteAsync_空参数_不抛（flaky，见预演 3 行），两次出向均完成归属审计，无真实名单缩水。

预演 2 与预演 3 的基线命中集合均含存量红 `ProblemClassRegistryTests.Guards_ActivePaths…`（PC-004 planned 守卫的 todo 字符串在 **worktree 本机 TODO.md** 检索不到——TODO.md 是 gitignore 本机文件，无法跨 worktree 同步，每个新 worktree 基线天然含此红；属机制性尾巴，处置归 tl/独立卡，本卡不动 TODO.md 以维持集合零 diff）。

### 绿路径（正式，AGENTS.md 默认路径）

**PENDING**：AGENTS.md 落位被守卫人工批准按钮阻塞（§AGENTS.md 落位守卫事件链）。落位后跑 `bash scripts/check-agents-md.sh`（默认路径，含 ③ 命令实测对表），exit 0 证据补入本节并同步卡评论。

## 基线文件关系（tl #66 终审检查点）

- 唯一权威基线 = **`scripts/test-baseline.txt`**：机器可读红名单 + 人类证据头并入同一文件头（as-of SHA / 日期 / 生成命令 / 档位 / 计数口径）。
- **未创建** `docs/ai/baseline-test-reds.md`——#17 第 5 条原指定文件名由 `test-baseline.txt` 承担，**避免两套竞争基线**（两个都自称权威 = 对表失效 + 洗绿通道 +1）。
- 本文件（05-evidence）= 人类叙事层：引用基线文件，**不复制名单**；基线文件变更进 review 审计面（tl #66 拍板）。

## 丢弃清单（63KB → 五段收敛，被移除条款去向指针）

> 约束：`sanity_*` 占位测试与 `scripts/check-agents-md.sh` **不在**丢弃清单（qa cross-check 项）——前者不存在（SmartTerminal.Tests 等四个测试工程均为真测试，无占位需求），后者是本卡新守卫本体。

| 旧版条款 | 旧版位置 | 去向 |
|---|---|---|
| §0 预飞铁律（首动作日志/建待办/读规范/查技能/闭环/出口清单） | L11-53 | 细则 → `docs/04-standards/agent-workflow/README.md` Part A；工件链闸门 → `docs/04-standards/ai-native-engineering-workflow.md` §0；新版头注一行指针 |
| §0 红线（temp 探针禁令等 4 条） | §0 尾 | → agent-workflow Part B（机械守卫不变，仍在 pre-commit/CI） |
| §1 Goal（任务来源/DoD/范围控制） | L54-72 | → agent-workflow Part A |
| §2.1 项目地图 | L73 内 | → openwiki（自动生成）+ agent-workflow Part A |
| §2.2 收集清单 / §2.5 唯一真源流程 | L73-146 内 | → agent-workflow Part A |
| §2.3 约定速记（pnpm/pwsh/端口/发布规范/打包真源指针） | L73-146 内 | 关键操作项进新版 §1 上下文行；全文 → agent-workflow Part B |
| §2.4 技能清单 | L73-146 内 | → 新版 §4 指针（`.agents/skills/`）+ agent-workflow Part A |
| §3 Plan / §3.1 对外方案六段 | L147-174 | → agent-workflow Part A |
| §4 Execute（安全约束/编码规范精华） | L175-190 | → agent-workflow Part B |
| §5.0-§5.6 验证门禁（环境前置/前后端验证/测试铁律/严重级别/门禁分档快中深） | L191-254 | 四命令契约进新版 §1（命令契约表，含 L199 双轨裁决原文）；分档细则 → agent-workflow Part A §5.6；L249 基线对表条款原文进新版 §1 |
| §6 Iterate | L255-270 | → agent-workflow Part A |
| §7 Persist / §7.5 文档工作流 | L271-329 | → agent-workflow Part A |
| §8 设计稿工作流 / §8.5 自动迭代与决策规范 | L330-368 | → agent-workflow Part A |
| §9 specs/speckit 弃用公告 | L369-374 | 历史条款；`ai-native-engineering-workflow.md` 已自含同类禁令（新版头注指针） |
| §10 任务完成判定与汇报铁律 | L375-414 | → agent-workflow Part A（新版保留一行完成定义指针） |
| §11 AI-Native Engineering 闭环九阶段 | L415-432 | → `docs/04-standards/ai-native-engineering-workflow.md`（唯一真源；新版头注一行） |
| Cursor Cloud specific instructions | L433-459 | → agent-workflow Part A（平台专属细则） |
| OpenWiki / CodeGraph 注入块 | L460-477 | **原块迁入**新版尾部（逐字保留） |

注 1（计数口径）：上表「新版」指 `docs/ai/pilot/2026-11-27-t_4a95ae8f/AGENTS.draft.md`（落位后 = `AGENTS.md`）。
注 2（superseded 注记）：旧版 §5 内 L249 段的「13 红」计数已由新版 §1 命令契约段内 superseded 注记取代 → 指向 `scripts/test-baseline.txt`（v1，38 = 失败用例数）；TODO「32 既有失败」同口径判旧（TODO 为本机 gitignore 文件，worktree 副本注记已落，主仓副本 merge 后由 tl 同步）。

## 问题类归档（ConfigUnifierTests 隐式断言，PC-053）

- 现象：check-agents-md.sh ② 段首跑列出 `ForgeSelf.Api.Tests/Unit/ConfigUnifierTests.cs` 为空断言文件（非探针、非变异，存量真实文件）。
- 根因：该测试（B9-5 门禁「配置目录不可写时降级不抛」）用隐式「不抛即过」断言——语义合法但机械不可判定。
- 同类扫查：② 段本身即全仓扫描，首跑仅此 1 例（探针除外）。
- 处置：xUnit 官方 `Record.Exception` + `Assert.Null` 模式显式化（语义完全等价：原隐式版与显式版均通过）；守卫 = ② 段（本卡新产物，永久在 pre-commit/CI 语义内）。
- 归档：case `docs/11-troubleshooting/cases/2026-11-28-configunifier-implicit-assertion.md` → PC-053（新建，首见）；台账 index 已加行。

## Known Limitations

- e2e 基线 v0 = **Unknown**（拆独立卡 t_05fa6cdf，其 DoD 第一条 = L196 环境三项预检）；`test-baseline.txt` e2e 段如实标注，不挡本卡过 qa（tl #61-2 拍板）。
- ~~AGENTS.md 落位 PENDING（守卫批准按钮，§11）~~ → **已落位**（2026-11-28：用户卡上批准 + 守卫按钮通过；98 行 / 8,852 B，提交 aeafdd18）。绿路径正式 check 证据见「attempt-3」节。
- `dotnet format` 存量违规（exit 2）未治理——按「不重构现有构建体系」出卡，未立项。

## AGENTS.md 落位守卫事件链（如实记录）

1. 2026-11-27 attempt-1：写入 AGENTS.md 超时未获批准，守卫拒绝，旧文件原样未动；草稿+四命令+基线+脚本+smoke+00-04 已就绪。
2. 2026-11-28 写入 #1/#2（守卫源码核实后带响应窗口）：再次 BLOCKED（守卫文案原文："BLOCKED, not run; the user did NOT consent, do not retry or reach the same outcome another way"）——**未重试、未绕路**。
3. 守卫机制（源码 `tools/file_tools_write_guards.py`，37,890 chars 已读）：AGENTS.md 属 protected agent-instruction file，写入**永远人工批准**（不受 --yolo / 看板评论影响），按钮消息「Write to protected agent-instruction file(s): AGENTS.md」发往用户订阅本任务的聊天渠道。
4. 用户已卡上批准（2026-11-28 12:47，微信原话入卡评论）；按钮点击仍待用户在其聊天渠道完成；备选（用户手跑）：`cd <worktree> && sed '1,7d' docs/ai/pilot/2026-11-27-t_4a95ae8f/AGENTS.draft.md > AGENTS.md`（终稿快照去 7 行头注即终稿，已逐行核实头注恰 7 行）。

## attempt-3（2026-11-28 第三次唤醒接管）：正式绿路径首跑 + 新增红修复（PC-054 闭环）

### 正式 check 首跑（默认路径，AGENTS.md 已落位）

- ①② 段全绿（测试文件 377 个，断言全部非空；slnx 内测试工程全部产出测试）。
- ③ 段全量 `dotnet test ForgeSelf.slnx --nologo` 报 **1 个新增红**：
  `ForgeSelf.Api.Tests.ForgeConfigTests.ForgeSetting_配置文件归一到数据根config目录`
  （基线命中 37 项；PC-011 守卫红在 `scripts/test-baseline.txt` L9 放行）→ check rc=1。
- 失败断言实际路径 `Temp\qa-b9\nested-level-overflow-directory-name\...`——非本测试创建的临时根，
  指向进程级全局态被其他测试污染。日志：`$TMPDIR/check-agents-md-formal-2026-11-28.log`、失败明细 `/tmp/check-agents-md/cmd-1.log`。

### 根因链（全部落证）

1. 唯一泄漏源 = `Unit/ConfigUnifierQaAdversarialTests`：三条用例调 `ConfigUnifier.UnifyAllConfigFiles`
   （制造 `Temp\qa-b9` 深目录等），既无 `[Collection("SharedGlobalState")]` 也无还原。
2. 生产语义：`ConfigUnifier.UnifyAllConfigFiles`（ForgeSelf.Api/ConfigUnifier.cs L73）将四个已知
   Config Provider.FileName 永久改写为 `<传入目录>\X.config`（无 config 段，与失败路径吻合）——
   宿主启动语义、不还原，修复只能在测试侧。
3. 受害者：`ForgeConfigTests` 尾断言要求路径以 `config\ForgeSetting.config` 结尾（注释点名全局状态）。
4. 程序集 DisableTestParallelization → 红的实质是**类执行顺序耦合**（对抗类先跑 → 泄漏态必中）。
   预演 2 曾判「flaky/并行污染」**不成立**，定性更正。
5. 同类扫查收敛：`Unit/ConfigUnifierTests`（文件路径用例在 Provider 改写前提前 return，无泄漏面）；
   测试内其余 `FileName = ` 命中均为 ProcessStartInfo 局部变量；基础设施 `TestDataRootIsolation`
   （ModuleInitializer）程序集加载期一次性重定向，在测试串行域之外。唯一源 = 对抗类。

### 修复（按预注册算法归当卡新增红）

- 双件套（canonical fix = 同根 ConfigUnifierTests 既有铁律范式，见 PC-054 §canonical fix）：
  ① 对抗类挂 `[Collection("SharedGlobalState")]`；② 每用例 `WithProvidersRestored` save/restore
  四个 FileName（XCodeSetting / NewLife.Setting / NewLife.Agent.Setting / Models.ForgeSetting）。
  只挂集合不还原不够：集合内类序仍可能让改写方先跑 → 双件套缺一不可。
- `Unit/ConfigUnifierTests` 同挂集合（守卫不变量：UnifyAllConfigFiles 测试调用方一律入集合，
  防 future-refactor 后静默失保护；remarks 注明其用例提前 return 无泄漏面）。
- 新增 G1 守卫 `Architecture/SharedGlobalStateCollectionGuardTests.cs`（54 行，源码扫描）：测试文件内
  UnifyAllConfigFiles 调用方必挂集合，违规逐文件列出；豁免 = 基础设施 ModuleInitializer。

### 复测与归档

- 定向复测（filter：ConfigUnifier*|ForgeConfig|SharedGlobalStateCollectionGuard|ProblemClassRegistry）：
  **12 用例 11 绿 1 红**——唯一红为 PC-004 存量基线红（test-baseline.txt L43，归 tl，与本修复无关）。
- 问题类归档：case `2026-11-28-forgeconfig-global-filename-leak` → **PC-054 新建**
  （`problem-classes/PC-054-test-global-singleton-state-leak.md`，guarded-partial）；
  台账三处齐（cases/README、index、problem-classes/README tags + 台账行）；
  Registry 守卫复测 **4/5 绿**（唯一红仍 PC-004 基线）。
- 正式 check 复跑（修复后）：**PASS，exit 0**（见下节）。

### 正式 check 复跑结果 + 对表审计（预注册算法集合 diff）

- `bash scripts/check-agents-md.sh` → **①②③ 全过，FORMAL_CHECK_EXIT=0**（2026-11-28，全量约 18 分钟）。
- ③ 段：36 项失败**全部命中基线**（`scripts/test-baseline.txt` 38 项 FQN 名单）→ 进向 = **0 新增红**；
  `ForgeConfigTests.ForgeSetting_配置文件归一到数据根config目录` 修复后未再出现。
- 日志：`$TMPDIR/check-agents-md-formal-run2-2026-11-28.log`（PASS 尾注「失败 36 项全部命中基线（对表归属放行）」）。

**出向审计（38 → 36，缩水 2 项，逐项归属）**：

1. `Plugins.DesignSystemTests.DesignAgentToolContractTests.ExecuteAsync_空参数_不抛` —— 已知 flaky
   （TODO.md 防雷注记在案：DesignSystemTests.ExecuteAsync flaky，此前 3 连跑绿）；定向复跑**复绿**。
   按出向条款第 3 类（flaky 当轮未跑）处理，不计为本卡修复。
2. `Unit.ScriptRunnerTests.CancelAsync_ForRunningScript_ShouldCancelExecution` —— 全量绿 / **定向复跑红**
   （隔离环境反向顺序耦合，疑 PC-054 同类症状：依赖前置测试态才绿）。基线在案成员，本卡 diff
   零接触（git 名单核对：仅 ConfigUnifier 测试三件 + docs），不对应本卡修复 diff → **非本卡修复，
   归属存量**。防雷注记：后续卡如触碰 ScriptRunner/取消语义面，先对表此条（test-baseline L 名单成员，
   定向环境必红、全量环境绿的双向耦合）。

两出向项均非测试删除/skip（文件与用例俱在），名单缩水审计通过。

### 提交门禁修复（pre-commit 三拦，逐项如实记录）

1. **PC-053 S1 未知 kind 'script'**：PC-053（组 3 暂存件）frontmatter 签名用了扫描器不接受的
   `kind: script`（首提交才触发——9941c237 仅含 3 个测试文件，PC 文档从未入库）。修正为
   `kind: test, path: "scripts/check-agents-md.sh"`（扫描器合法形态，PC-011 S4 同款：kind:test =
   守卫工件路径存在性；真实行为门禁 = 该脚本本身在命令契约内每 check 运行）。
2. **PC-004/PC-009/PC-039 planned-guard todo 在 TODO.md 逐字检索不到**：TODO.md 为 gitignore 本机
   文件，worktree 副本缺字符串（PC-004 机制尾巴，归 tl）。本地旁路：TODO.md 回填三条逐字 todo
   （标注「worktree 副本同步，主仓 merge 后由 tl 核对」）；机制修复仍归 tl，不在本卡。
3. **PILOT 回写门禁 ChangedFilesPath /tmp/tmp.XXX 不存在**：本会话 TMPDIR 指向 Hermes scratch，
   hook 链 MSYS mktemp 与 pwsh 路径翻译错位（15:22 两次提交时无此覆盖故通过）。提交命令改用
   `env -u TMPDIR git commit` 恢复默认 /tmp 语义。

### Registry 5/5 与第三笔出向（PC-004）

- TODO.md 回填后定向复跑 ProblemClassRegistry：**5/5 全绿**（PC-004 todo 可检索，存量红消除）。
- 出向 +1：`ProblemClassRegistryTests.Guards_ActivePaths_Exist_And_PlannedGuards_CarrySearchableTodo`
  （基线 L43 成员）将自终态全量消失。归属：**TODO.md 本地副本回填（环境同步）**，非本卡测试修复
  diff、非测试删除——按出向条款记同卡说明，机制尾巴修复权在 tl。
- **终态全量实测（run3，2026-11-28 提交后复跑）**：check-agents-md PASS exit 0；对表 = **37/38 命中，
  进向 0，出向 1 = PC-004 本条**（comm 集合 diff 实证；此前预估 35 有误——DesignSystem/ScriptRunner
  当轮正常命中基线，非出向）。
