# Review

> 阶段：Stage 6｜复核。Task ID：2026-12-13-sems-handoff-remediation
> 复核人：主代理（逐条回读子代理的读数，必要时亲自重跑关键命令）。

## 复核方式

1. **不采信转述**：每个子代理的每条读数，主代理按「命令 + 日志正文」比对；关键项（S2 全仓 build、S3A token 值、S6 对比度、S14a 守卫计数、S1b 守卫转绿）**亲自复核过**。
2. **改动面核对**：逐卡核对「文件所有权」—— 是否越界改了别的会话的落点。
3. **红线核对**：宿主实例、`:51888`、删文件、并发进程锁。

## 逐卡结论

| 卡 | 结论 | 复核要点 |
|---|---|---|
| S1 | **PASS** | 根因推翻原「IProjectRegistry 死锁」假设（那是惰性工厂，Apply 期不执行）。修复后 60 s 内绑 7301、三档全 UP、Worker 可用、生产零影响，四项均有读数。 |
| S2 | **PASS** | 全仓 build 0 错误（4m39s）已亲自复核；隔离探针四场景齐；同族扫描确认无残留。CI 路径未实测，已如实标注。 |
| S3-A | **PASS** | 浅色 `--el-color-primary` `#409eff`→`#B45309` 等 6 个 token 实测回宿主值；暗色不变；AIAgent 同验 ⇒ 类级。实现选择有据（生产态只有一个 bundle link ⇒ A2 不可实现）。 |
| S3-C | **PASS（故意红）** | 守卫报红 5 插件 10 处是**设计意图**（它就是用来拦这个的）；不误伤有 8 例正反证据。**故暂不接 CI**（接了当前基线秒红），已在 TODO 登记。 |
| S15 | **PASS** | 原守卫被架空已证；`it.fails` → 两条硬断言 + 带电证明；jsdom 边界写进注释。 |
| S4+S8 | 见 05-evidence AC5 + AC8b | 后端测试本机不可执行 → 写但未执行；已用隔离探针直调 `[Fact]` 方法体取真实读数。**AC8b：S4 遗留的「前端不消费 `refreshFailed`」由主代理补做**（HTTP 层搬信封字段 + 两视图提示与单独再刷 + 5 例守卫，插件 vitest 12 文件 / 86 例全绿）。 |
| S5 | **PASS（+1 真缺陷已修 → 复跑 6/6 全绿）** | 5 passed / 1 failed；唯一红经定位为**真缺陷**（按钮 `type=button` 不触发 submit）→ 主代理一行修复 → **复跑 6 passed / 0 failed（23.6m，日志正文）**。**没有**为了让用例变绿去改产品代码掩盖。 |
| S6 | **PASS** | 六处亮暗两态全部 ≥4.5；spinner 与 reduced-motion 有真实浏览器读数；交出了「S3 vs 插件自身」拆分表。卡片建议的 `--el-text-color-placeholder` 被实测否掉并改用 secondary（偏离已记录）。 |
| S7 | **PASS** | 竞态用 Playwright 拦截延迟实测（真浏览器 + 真 git 夹具，隔离实例 :7301/:7399）；错误可恢复 + 401 指引 + 行内校验零请求 + 状态闸四场景真浏览器读数全 PASS；插件 vitest 10 文件 / 81 例全绿；lint 0 error / 32 warning、design:check PASS 均与基线一致。5 条待决项已登记根 TODO.md。 |
| S10 | **PASS** | 单一实现点 + 探针 8 例；**并由主代理补了 S10 点名的 `GitStatusService` 残留泄漏**（HTTP 与 MCP 工具共用出口），编译 0 错误。 |
| S11 | **PASS** | 假阳性守卫已变真守卫，**先红后绿反证**（改 64 即红）。 |
| S12 | **PASS** | 归因实测裁定推翻了原审查的「实为 64」；四处出处已补正（原文保留）。 |
| S13 | **PASS** | 七项全落地；ARIA 照抄仓内既有范式；`design:check` 色值与 a 值**均未变**。 |
| S14 | **PASS（剩 1 条需 ADR）** | `check-agent-trust` FAIL 5→1，剩下那条要改 AGENTS.md（五段契约 ⇒ 需 ADR）⇒ 未擅自改，已登记。`style-token-baseline` 口径收紧后仍绿，且有同改动对照实验证明新口径确实堵住了抵消漏洞。 |

## Final Decision

**APPROVED（闸门2 前置已满足）** —— 本批 15 张卡的实现与自证可进入闸门2 评审；下列 7 项**不属本批可决**，已转为待决项交用户拍板（详见 Final Report 与根 `TODO.md`）：S3-B 产物层治本、S9 MCP 鉴权、AGENTS.md 补信任闭环登记、AGENTS.md lint 基线登记值、CI 空转 install step、DESIGN.md 圆角口径、ADR-0005 / ADR-0006 撰写。

## 发现并纠正的问题（复核阶段）

1. **归因错误传导**：S12 实测推翻「实为 64」后，报告 N-6 / P2-10、交接卡 S12、`Plugins/Sems/TODO.md`、pilot `05-evidence.md` 四处都在说错的话 → 主代理逐处补正，**保留原文痕迹**。
2. **`it.fails` 悬置**：S15 的守卫守着的是已被 S3A 修掉的旧行为 → 收口时拆成两条硬断言并带电证明。
3. **守卫盲区**：`design:check` 的 compliance 规则 B 对徽标胶囊永远不计数 → 登记为待开卡（不在本批落点内）。
4. **编码漂移**：`edit` 工具会把整文件改写为 LF 且去 BOM → 每次写回后统一 PowerShell 归一并复验（CRLF + 相应 BOM）。

## 未完成 / 需用户拍板（不属本批可决）

- **S3-B 产物层治本**：守卫报红的 5 插件要真正解掉，需要「插件构建期不打包 EP base.css」或「宿主统一托管全部 118 个 EP 变量」—— 属架构决策。**加载层治标已落地，暂不接 CI 以免秒红。**
- **S9 MCP 默认无鉴权**：宿主级默认策略变更，红线要求先出方案再改 → 只交思路。
- **AGENTS.md 补信任闭环登记**（使 `check-agent-trust` 达 exit 0）→ 需 ADR。
- **AGENTS.md §1 lint 基线登记值过时**（登记 178 / 实测 32）→ 改 AGENTS.md 需 ADR。
- **CI `frontend-check.yml` 空转 install step** → 删 / 保留 / 入库 lockfile 三选一。
- **DESIGN.md 圆角口径**（chip vs 极小 tag）→ 需一句统一口径。
- **ADR-0005 建议**：合并写「门禁口径收紧（信任守卫路径标记 + 同步写入方登记 + 样式棘轮文件级）」。
- **ADR-0006 建议**：`publish-host.ps1` 新增 fail-closed 依赖安装步骤 + `AgentHub.csproj` 产物形态变更。

## 红线与合规自查

- 未停/启/杀用户运行中的宿主实例（`:51888` 全程无监听）；所有实例均为隔离端口 + 独立数据根；teardown 只杀本次 PID。
- 未删库/删目录；未删用户 `node_modules`；被拒的删除一律改为「不删除 + 换方案」。
- 并发构建锁一律等待重试，未杀他人进程（子代理明确记录了它**避开** `dev-stack.ps1` 强杀别人 PID 的行为）。
- 密钥未入库；未新增第三方依赖。
- 证据分级严格：Verified（本轮亲手跑过）/ Verified（沿用前序，已标注）/ Unknown（未复测，已写明原因与下一棒验证方式）。
