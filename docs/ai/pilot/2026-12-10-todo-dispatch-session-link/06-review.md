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
