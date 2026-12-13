# Spec

> 阶段：Stage 2｜验收标准。Task ID：2026-12-13-sems-handoff-remediation

## 范围

15 张交接卡 + 本批执行中暴露的新问题。**不含** S3-B 与 S9（留用户拍板，只交思路）。

## 不在范围（留用户拍板）

- **S3-B 产物层治本**：架构决策（宿主是否统一托管全部 EP 变量 / 插件构建期是否排除 EP base.css）→ 只交思路。
- **S9 MCP 默认无鉴权**：宿主级默认鉴权/权限策略变更，红线要求先出方案再改 → 只交思路。
- **AGENTS.md / DESIGN.md**：五段契约与设计规范本体，本批不擅自改（需 ADR 或用户拍板）。

## 依赖与前置条件

| 依赖 | 被依赖者 | 说明 |
|---|---|---|
| **S1 修复**（宿主可起） | S5 e2e / S6 对比度实测 / S7 竞态实测 / S3A token 复验 | 宿主起不来 ⇒ 这四张卡的运行时验收全部做不了 |
| **S2 修复**（全仓 build 可跑） | 后续所有卡的编译级验收 | 上游 MSBuild 条件缺陷曾使全仓构建失败 |
| **S3-A 加载层** | S6 的「token 层」部分、S15 守卫的新契约 | S6 的对比度拆分表依赖 S3 先落地 |
| **S13 前端布局** | S6（改同两个 vue 文件）、S7（改同两个 vue 文件） | 同一文件不可并行改 → 强制串行 |
| **S10 脱敏** | S4+S8（在同两个 Service 上继续改） | 同文件不可并行改 → 强制串行 |

## 验收标准（AC）

### AC1 · S1 宿主启动挂起（根因 + 修复）
- **AC1.1** 根因钉死：非死锁，而是 dev 模式 shadow-copy 在插件加载期对整棵产物树做「全量枚举 + SHA256 + 全量复制」；AgentHub 的 bin = 95,539 文件 / 541 MB。
- **AC1.2** 修复后宿主 **60 s 内绑定 7301**；三档 A/B（空插件目录 / `{AIAgent}` / `{AgentHub}`）全 UP。
- **AC1.3** shadow 副本文件数 < 100（实测 35）；`.deps.json` 与 NuGet 私有依赖仍整目录复制；宿主共享程序集零泄漏。
- **AC1.4** AgentHub 的 OAR Worker 仍能启动（实测 `OAR Worker 启动成功` + `/api/agent-hub/runtimes` 返回真实数据）。
- **AC1.5** 生产路径零影响：`FORGESELF_DEV_SHADOWCOPY=0` 时不创建任何 shadow 目录；打包链零引用。

### AC2 · S2 AgentHub.csproj MSBuild 条件缺陷
- **AC2.1** 改前可复现 1 错误（`RuntimeWorker 依赖安装失败（pnpm install exit=）`），改后单工程 build 0 错误。
- **AC2.2** 全仓 `dotnet build ForgeSelf.slnx --nologo` → **0 错误**。
- **AC2.3** 隔离探针四场景：老条件+跳过→复现报错 / 新条件+跳过→无错 / 新条件+exit≠0→仍拦得住。
- **AC2.4** 「未执行」与「执行失败」两条错误文案可区分。

### AC3 · S3-A 加载层 token 污染治标
- **AC3.1** 浅色下 `getComputedStyle` 实测 `--el-color-primary` = **#B45309**（非 EP 默认 #409eff）、`--el-bg-color-page` = #F4EEDF、`--el-color-error` = #C0392B。
- **AC3.2** 暗色（`html.dark`）前后**完全一致**。
- **AC3.3** **类级**：Sems 与另一插件（AIAgent）各验一次，均为宿主主题值。
- **AC3.4** 无回归：几何/结构属性逐项相同；去重、卸载、`?v=` 三个语义保持不变。

### AC4 · S3-C 产物层守卫 + S15 宿主 token 守卫盲区
- **AC4.1** 新守卫扫描全部 `Plugins/*/web/dist/**/*.css`，取**完整** `:root{}` 块，判「块内是否有 `--el-*` **声明**」→ 当前基线报红 5 插件 10 处；不误伤 `DesignSystem` 的 `--ds-*` 块。
- **AC4.2** 宿主守卫补**运行时级联**校验：从 `it.fails` 改为**两条硬断言**（新契约 + 旧顺序机制对照），**带电证明**（篡改即红）。
- **AC4.3** jsdom 边界写进文件头注释（不实现特异性；按挂载顺序而非 DOM 位置 → 需归一化）。

### AC5 · S4 + S8 后端语义与健壮性
- **AC5.1** 写与读解耦：回读失败不改写操作成败语义（写成功 + 刷新失败提示），契约向后兼容。
- **AC5.2** 重试同一操作不再拿 409；409 文案区分「已存在」。
- **AC5.3** 非 `Win32Exception` 异常 → 200 + `success=false` + 中文原因（不是 500 空体）。
- **AC5.4** `skip` 超限有明确提示；分支名语义校验剔除 `HEAD` / 远端跟踪名。
- **AC5.5** N+1 消除；写操作有审计日志留痕。

### AC6 · S5 插件 e2e 修复与真跑
- **AC6.1** 三个断点全修：选择器改 `.sems-root`、去文件级 `mode:'serial'` 改用例级独立 + 跨进程写锁、MCP 按 `content-type` 分支解析 SSE。
- **AC6.2** 新增 Git 分支管理主链路用例（列→建→切→删，含二次确认取消**零请求**）。
- **AC6.3** e2e **日志正文**显示全绿（以 passed/failed 行为准，不拿 exit code 当证据）。
- **AC6.4** 红灯必须分类为「陈旧断言」/「真缺陷」/「环境」，**不许**为了让用例变绿去改产品代码掩盖。

### AC7 · S6 对比度 + spinner + 动效降级
- **AC7.1** 六处表面在**亮/暗两态**实测对比度均 ≥4.5:1（真实宿主 + 真 git 夹具 + `getComputedStyle` 实算）。
- **AC7.2** spinner：`animationName !== 'none'` 且 `getAnimations().length > 0`。
- **AC7.3** `prefers-reduced-motion: reduce` 下动画关闭（`emulateMedia` 实测）。
- **AC7.4** 交出「S3 修好的 vs 插件自身仍不达标」的**拆分表**。

### AC8 · S7 前端竞态与状态闸
- **AC8.1** 请求世代守卫：Playwright 拦截 GET 延迟 500 ms → 点「刷新」→ 立刻点「切换」→ 当前徽标与目标分支一致。
- **AC8.2** `busy`/`loading` 合并为总闸，写操作与刷新互斥；禁用原因随 busy 类型变化。
- **AC8.3** 错误态有「重试」入口；401 给专门文案与「检查令牌」指引。
- **AC8.4** 分支名非法时**不发请求**即给行内提示；`maxlength` + `aria-invalid` 就位。

### AC9 · S10 stderr 回显脱敏
- **AC9.1** 脱敏落在**单一实现点**（后端两 Service 共用 + 前端镜像），覆盖 URL userinfo 整段、盘符/UNC/POSIX 绝对路径。
- **AC9.2** 分类表补「网络不可达」类且**不携带原始 stderr**；普通信息不被误伤。
- **AC9.3** 探针 ≥6 例全 PASS；前端展示层只显示分类文案。

### AC10 · S11 测试覆盖缺口
- **AC10.1** 折叠深树守卫由「假阳性、永远绿」改为**真守卫**，并用**先红后绿反证**证明。
- **AC10.2** 三个新端点补 HTTP 层矩阵；折叠徽标与 `pushBranchMessage` 补前端用例（放 `.test.ts`，确保真被执行）。
- **AC10.3** 前端用例数从基线 3 文件 42 例提升且 0 红。

### AC11 · S12 文档回填 + 折叠根因归因修正
- **AC11.1** 两份需求文档补「视觉与明暗态」可测阈值（改前 grep「对比度|暗色|WCAG|色差」= 0 命中）。
- **AC11.2** `ui-design-brief.md` 有实测数值表 + 五态 + token 约定。
- **AC11.3** 折叠根因**实测裁定**并更正注释 / pilot 证据 / 审查报告 / 交接卡四处出处。

### AC12 · S13 前端布局与可访问性
- **AC12.1** 七个子项全落地（长名截断+title / 日期列定宽 / 字号归一 / 胶囊改 token / 页签 ARIA / `flex:none` / 反馈范式统一）。
- **AC12.2** `design:check` PASS（色值数与 a 值不变）、lint 0 error、插件 vitest 0 红。
- **AC12.3** 页签 ARIA 有**组件级断言**（roving tabindex、`aria-controls` 指向真实 panel id、方向键循环 + 焦点跟随）。

### AC13 · S14 仓库级零散
- **AC13.1** `classify-risk.ps1 -Format json` 不再崩溃 + `-SelfTest` 冒烟；text 模式输出逐字不变。
- **AC13.2** `dev-stack.ps1 -DataRoot` 相对路径不再落进宿主 bin 目录，并打印生效路径。
- **AC13.3** 插件前端构建通道全仓统一为 `scripts/build-plugin-web.ps1`。
- **AC13.4** `check-agent-trust.cjs` FAIL 5 → 仅剩「AGENTS.md 未登记信任闭环」1 条（该项需 ADR，不擅自改 AGENTS.md）。
- **AC13.5** `style-token-baseline` 口径由目录计数改**文件级增量**（同目录「别处少、此处多」不再抵消），收紧后 `design:check` 仍绿。

### AC14 · S1-b AgentHub 构建产物瘦身
- **AC14.1** dev 构建产物**不再**含 `RuntimeWorker/node_modules`（95,539 → 39 文件），且旧副本自愈清理。
- **AC14.2** **发布包仍含**依赖：插件更新包与宿主发布包内均有 `RuntimeWorker/dist/index.js` + prod node_modules + `@botiverse/oar`。
- **AC14.3** `scripts/check-plugin-bin-size.ps1` 由红转绿（exit 0）。
- **AC14.4** 增量构建耗时 1m37s → 6.7s。

### AC15 · 归因补正（自我修正留痕）
- **AC15.1** 审查报告 N-6 / P2-10、交接卡 S12、`Plugins/Sems/TODO.md`、pilot `05-evidence.md` 四处出处全部更正为「上限 32 来自 MVC `JsonOptions.MaxDepth` 默认值」，并保留补正痕迹（不改写历史原文）。

## 证据等级

- **Verified**：本批亲手跑过、读数为日志正文。
- **Verified（沿用前序，已标注）**：前序批次实测、本批未重跑，文中已标明基线。
- **Unknown**：本机沙箱阻断或宿主不可用而未复测，已写明原因与下一棒的验证方式。

## Interaction Design

本批以**缺陷修复**为主，界面交互改动集中在 Sems 插件的 Git 分支视图与规格面板，遵循既有设计系统：

- **视觉与明暗态**：六处对比度按 WCAG AA（≥4.5:1，亮/暗两态）验收；数值进 `ui-design-brief.md`；次要文案用实色 secondary token，不用 `opacity` 降级。
- **可访问性**：页签用 WAI-ARIA tabs 范式（照抄仓内 `Plugins/DesignSystem/web/src/shell/ModeBar.vue`）—— `role="tablist"` + `aria-selected` + roving `tabindex` + `aria-controls`/`aria-labelledby` 配对；面板常驻 DOM（`v-show`）以保证 `aria-controls` 目标 id 存在，子组件仍按需挂载（`v-if`）避免预取数据。
- **错误态**：加载错误块与操作错误面板均提供「重试」入口；401 给出专门文案与「检查令牌」指引；分支名非法在**输入时**给行内提示（`aria-invalid`），不发请求。
- **竞态与状态闸**：写操作与刷新互斥，禁用原因随 busy 类型变化；请求世代守卫保证迟到响应不覆盖新状态。
- **动效**：spinner 恢复动画；`prefers-reduced-motion: reduce` 时关闭动画与过渡。
- **反馈范式**：同页统一 `showToast`（成功）+ 页内常驻失败留痕（`data-test="git-op-error"`）。
- **插件界面由宿主远程加载**：插件样式注入顺序纳入宿主加载层契约（插件样式排在宿主样式之前），保证宿主主题 token 生效。
