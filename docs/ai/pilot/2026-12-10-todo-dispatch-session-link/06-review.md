## Final Decision

APPROVED——按需求文档 049（方案 A'）全量兑现，e2e 三用例全绿，缺漏两条收尾完成。可合并。

## 关键决策与理由

1. **方案 A'（零后端改动零契约变更）**：外部链路走既有 `/agent-hub?id=` 深链 + 既有 `POST sessions/{sessionKey}/input`；内置链路走 `/ai-agent?planId=` 深链 + RunRecordPanel 内部接 resumeAgentRun（此前 emit('resume') 无人监听属半成品）。TodoTracker 深链需数字 id 而任务只有 sessionKey → by-key 换取纯函数化（deepLink.ts 可单测）。
2. **会话生命周期修正（Closed 判定）**：实测确认 OAR 一次性委派 Succeeded 后会话转 **Closed**（推翻早前「成功后会话仍 Open」的假设）。UI 按 closedSessions 拦截逻辑设计为禁用 + 透出停用原因——功能正确；e2e 断言改为双路（Closed 禁用提示 = 通道接通；Open 可发 = 防御保留）。
3. **ai-agent e2e 造数路径推翻两次**：「显式假 chatModelId → 规划失败落 Failed」前提不成立——AIService 对未命中模型回退默认配置不报错，且 PlanGeneratorService 设计为规划永不失败（未提交/异常一律回退单步计划，PlanJson 恒有值）。最终改为 mock 规则驱动 `request_help` 出口工具 → Run 确定性落 Stuck（零等待），resume 真实驱动状态机。选这条路径因为它是**设计内的确定性卡住机制**，不依赖环境时序。
4. **ElInput attr 转发**：`inheritAttrs: false` 使 data-test 落在内部原生 input，选择器用 `input[data-test="task-input"]` 而非 `[data-test="task-input"] input`。
5. **守卫扩面策略**：EP 组件集合运行时从 element-plus 包导出抓取（零维护），不硬编码映射表；检测逻辑抽纯函数 + 反模式单测（实测当轮就拦住一次检测器自身缺陷——kebab 转换漏 El 前缀导致全量扫描假阴性）。
6. **build-frontend.ps1 属门禁脚本（公共契约）**：本改动是缺陷修复（显式编码与文件真实编码一致），非行为变更，不触发 ADR；已在 TODO 与本工件登记通知调用方。

## 判责（基线对表）

- 全量 e2e 111 failed（首轮误全量跑出）与既有 agent-hub:89（模型弹窗 5s 超时）、todo-tracker:42（.tt-stage-select 断言陈旧）两处新失败点：本卡改动不触碰其被测路径，判责归基线卡 t_05fa6cdf，真实报错已在 TODO 049 卡内登记。
- 后端零改动，dotnet 侧无新增风险面（本轮未重跑后端全量，前端域单测/lint/e2e 已覆盖改动面）。

## 遗留

- ~~`config/mock-llm.json` 追加的规则仅服务 e2e 造数（gitignore 不入库，本地有效）；若未来 CI 需要同款造数，需把规则迁入受控配置。~~ **已解决（2026-12-10 15:1x）**：规则已同步进受控样例 `config/mock-llm.sample.json`（ignore 本体 / 入库样例的既有设计不变，CI 复现走复制样例）。
- ~~工件节名硬校验（05 Verified/06 Final Decision/07 Validation）踩坑一次才知，无文档明示~~ **已解决（2026-12-10 15:1x）**：完整校验表已明示进 `docs/04-standards/ai-native-engineering-workflow.md` Stage 7/8。
- TODO 两条 P2/P3 本卡收尾后勾销；基线卡 t_05fa6cdf 另行推进。

---

## 增补节：e2e 基线 v1.1 落位 review（2026-12-10，用户授权按推荐方案执行）

**决策**：e2e v1.1 增补 28 行落 `scripts/test-baseline.txt`（对表演练进 0/出 12 维持不放行）；后端盘符断言 2 条修复；后端缩水 4 条复跑核对。全程判责见 TODO 2026-12-10 条目。

### ① e2e v1.1 增补 28 行（本节）

- **数据源**：`.temp/e2e-baseline-v1.log`（4761 行，顺序全量 144 passed/109 failed/13 did-not-run/5 skipped）经 `.temp/baseline-diff-049-v11.cjs` 集合 diff（key = spec 文件名 + 用例名末段，剥行号容忍漂移），产出与 TODO 判责分组一一吻合（feature-map-reach ×13 + map-reach ×1 / file-tools ×5 / todo-tracker:42 + agent-hub:89 / ai-agent:110 改名对新名 / 新用例红 6）。
- **落位**：28 行按 5 组归属注释追加基线段（v1 93 + v1.1 28 = 121 e2e 行）；行格式与 v1 同源（日志 recap 逐字）。
- **演练**：增补后复跑 diff 脚本 → **进 0**（109 失败全部命中基线）/ 出 12 维持。出 12 审计不放行（9 条真缩水疑 workers=1 vs workers=4 时序 + 改名对互抵旧名侧），基线只增不减需另行 review。
- **替代方案不选**：不落基线继续挂 TODO——违反「基线红先对表再判责」的权威基线原则，下次全量对表还会被 28 条噪音淹。

### ② 后端盘符断言修复（TodoDispatchFlowTests ×2）

- **根因**：期望侧 `Path.GetFullPath(dir)`/`RepoRoot` 保留 `AppContext.BaseDirectory` 的盘符大小写（bash 拉起 testhost 时盘符可呈小写形态），实际侧归一器固定大写盘符 → `Be` 大小写敏感判红。本机 pwsh 环境盘符恰为大写时恒绿，环境敏感。
- **修复**：3 处断言（:98/:110/:138）`Be` → `BeEquivalentTo`（FA 字符串等价默认 OrdinalIgnoreCase），注释写明「盘符大小写随运行环境漂移，不参与等价判定」。FA 7.0.0 无 `Be(ignoreCase:)` 重载（XML 文档核实），`BeEquivalentTo` 是等价语义的正规表达。
- **验证**：过滤集实测（bash 环境 = 当初致红环境）`TodoDispatchFlowTests` 全类 + 缩水 4 条复跑，结果见 05-evidence 增补。

### ③ 后端缩水 4 条复跑核对

- 基线 48 条中本轮绿 4 条（OarTransportTurnSettleTests.Scripted_hold / OarWorkerClientTests ×2 / ProblemClassRegistryTests.Guards_ActivePaths）：本卡零后端代码改动、无对应修复 diff → 按「对表算法」**不放行出名单**，仅复跑取数据点：稳定绿 → 挂 flaky 观察待后续全量再判；复跑红 → 证实时序敏感，基线维持。结果见 05-evidence 增补。
