---
risk: L1（三插件前端功能新增 + e2e 修复 + 守卫扩面 + 构建脚本编码修复；零后端改动、零契约变更、无数据迁移）
feature: 049
rollback: 还原本批文件即可（功能代码与测试均可独立回退，无库表/配置迁移）；插件 version bump 回退后需重建 dist
expected_files:
  - Plugins/TodoTracker/web/src/TodoView.vue
  - Plugins/TodoTracker/web/src/components/TaskDetail.vue
  - Plugins/TodoTracker/web/src/deepLink.ts
  - Plugins/TodoTracker/web/src/deepLink.test.ts
  - Plugins/TodoTracker/web/package.json
  - Plugins/AgentHub/web/src/AgentHubView.vue
  - Plugins/AgentHub/web/package.json
  - Plugins/AIAgent/web/src/AiAgentView.vue
  - Plugins/AIAgent/web/src/components/RunRecordPanel.vue
  - Plugins/AIAgent/web/package.json
  - ForgeSelf.Web/e2e/plugins/todo-tracker/todo-tracker.spec.ts
  - ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts
  - ForgeSelf.Web/e2e/plugins/ai-agent/ai-agent.spec.ts
  - ForgeSelf.Web/src/guards/plugin-ep-import.test.ts
  - scripts/release/build-frontend.ps1
  - ForgeSelf.Api.Tests/Plugins/TodoTracker/TodoDispatchFlowTests.cs
  - scripts/test-baseline.txt
  - docs/11-troubleshooting/cases/README.md
---

# Mini Task — 待办下发会话深链与会话内操作（049）+ 缺漏收尾（PC-045 守卫扩面 / build 编码修复）+ 基线 v1.1 落位（e2e 增补 28 行 / 盘符断言修复 / 缩水 4 条复跑）

> Task ID：2026-12-10-todo-dispatch-session-link｜标准形态（需求文档 + 实现 + e2e）+ 两条缺漏收尾｜risk: L1

## Intent

需求文档 `docs/02-features/049-todo-dispatch-session-link.md`（方案 A'：零后端改动零契约变更）：

1. **TodoTracker「打开会话」**：任务详情新增跳转——builtin agent 直跳 `/ai-agent?planId=`；agenthub 任务 by-key 换取数字 id 后跳 `/agent-hub?id=`（深链参数为数字 id，任务里只有 sessionKey，需换取）。
2. **AgentHub 任务会话输入框**：任务详情支持向会话发送新指令（`POST sessions/{sessionKey}/input`），终态拒绝原因透出；OAR 一次性委派 Succeeded 后会话转 Closed，输入框按设计禁用并提示原因。
3. **AIAgent RunRecordPanel「继续」闭环**：深链 `/ai-agent?planId=` 直达执行记录面板；「继续」按钮调 resumeAgentRun SSE 真实驱动状态机（此前 emit('resume') 无人监听）。
4. **缺漏收尾（049 e2e 过程暴露）**：① PC-045 守卫从「只锁 el-dialog」扩为全量 el-* 扫描（ElButton/ElSelect/ElOption 漏 import 二次翻车，e2e 才暴露）；② build-frontend.ps1 Get-PkgVersion 补 `-Encoding utf8`（PS 5.1 GBK 读 UTF-8 崩）。
5. **基线 v1.1 落位（2026-12-10 增补批，用户授权按推荐方案执行）**：① e2e v1.1 增补 28 行进 `scripts/test-baseline.txt`（对表演练进 0，出 12 不放行）；② TodoDispatchFlowTests 盘符大小写敏感断言 ×3 处改等价比较（环境敏感：bash 拉起 testhost 盘符小写致红）；③ PC-011 cases/README.md 台账索引补行（ProblemClassRegistryTests 5/5 定向已验绿）。

## Spec

- `Plugins/TodoTracker/web/src/deepLink.ts`：深链纯函数（by-key 换取 + 两类目标 URL 组装）+ `deepLink.test.ts` 单测。
- `Plugins/TodoTracker/web/src/components/TaskDetail.vue`：详情页「打开会话」按钮（按 agent 类型分流）。
- `Plugins/AgentHub/web/src/AgentHubView.vue`：任务详情会话输入块（activeTaskSession/taskSteer 判定 + 发送 + 终态/Closed 禁用路径）。
- `Plugins/AIAgent/web/src/components/RunRecordPanel.vue`：「继续」内部 SSE 闭环（与 restart/cancel 同模式）。
- 三插件 `package.json` version bump（1.2.4 / 1.0.15 / 1.4.4）强制 dist 重建；三视图补 `<el-button>` 显式 import（PC-045 同类缺陷修复）。
- `ForgeSelf.Web/src/guards/plugin-ep-import.test.ts`：检测逻辑抽纯函数 + EP 导出名动态抓取 + 反模式单测 + 全量 el-* 扫描。
- `scripts/release/build-frontend.ps1`：Get-PkgVersion 补 `-Encoding utf8` + 中文注释。
- e2e 三用例：todo-tracker 深链 / agent-hub 深链+输入 / ai-agent 深链+继续。

## Interaction Design

- TaskDetail「打开会话」按钮：仅在任务已委派（有会话）时可用；点击后按 agent 类型跳转（内置→AIAgent 面板深链；外部→AgentHub 任务深链）。
- AgentHub 输入框：会话 Open 可发送（成功/被拒/失败经消息条反馈）；Closed/终态禁用并透出停用原因（「发送已停用：会话已关闭，不能发送」等）。
- RunRecordPanel：runRow 行内「继续」按钮仅 stuck/failed 可用；点击后事件流（run_stuck/步骤/出错）实时透出到面板事件行。

## Plan / Allowed

- Allowed：上列 expected_files 全集（功能 9 文件 + e2e 3 文件 + 守卫 1 + 脚本 1 + 收尾批 3 文件：测试断言修复 / 基线 v1.1 / 台账索引）。
- Forbidden：不动后端生产代码/契约/mock-llm.json 以外配置；不碰其他 spec 的 e2e 用例；不 push。

## Task

1. 需求文档 + 三处功能实现 + 深链纯函数单测。
2. e2e 三用例编写与修复（选择器/Closed 双路断言/mock 规则造数）。
3. 缺漏收尾：守卫扩面 + 构建脚本编码修复。
4. 验证：vitest（深链 7 + projectOptions 6 + 守卫 5）、lint 0 error、e2e `-g "049" --workers=1` 3 passed、三截图落盘。

## 验收标准

- AC1：TodoTracker「打开会话」深链全链路绿（e2e `todo-tracker` 049 用例 passed + 截图 todo-tracker-open-session-deeplink.png）。
- AC2：AgentHub 深链选中 + 会话输入通道接通（Closed 禁用提示路径 inputPath=closed-disabled-hint-visible；e2e `agent-hub` 049 用例 passed + 截图 agent-hub-deep-link-input.png）。
- AC3：AIAgent 深链直达面板 + 「继续」真实驱动状态机（liveEvents 透出「已暂停等待人工处理」；e2e `ai-agent` 049 用例 passed + 截图 ai-agent-deeplink-resume.png）。
- AC4：PC-045 守卫扩面后 vitest 5 passed（含反模式用例），全仓插件 SFC 无漏网 el-*；lint 0 error。
- AC5：build-frontend.ps1 Get-PkgVersion 在 PS 5.1 下读 UTF-8 package.json 不再崩（`-Encoding utf8` 显式指定）。
