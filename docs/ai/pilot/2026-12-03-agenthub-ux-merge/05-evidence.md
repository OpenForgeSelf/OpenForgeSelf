# 05 Evidence — 任务台合并 + 友好流式展示

> 环境：dev-stack 实例（`.temp/dev-stack.json`，前端 http://localhost:7399/api 代理 7301，token 已注入浏览器），全程只读走查，未停启宿主、未提交。

## 门禁

| 项 | 结果 | 等级 |
|---|---|---|
| `pnpm run build`（Plugins/AgentHub/web） | 第三轮通过：`dist/index.js 146.43 kB`、`style.css 27.18 kB`（首轮 143.59 / 26.76） | Verified |
| `pnpm run test` | 第三轮 4 个测试文件 56/56 通过（friendlyStream.spec.ts 18 条：新增工具行只留退出码、超长命令截断） | Verified |

## Interaction Design 逐项核对（dev-stack 实点）

| 交互点 | 实测结果 | 等级 |
|---|---|---|
| 页签只剩三项 | 本机 Agent / 发起委派 / 任务台（快照无「会话」页签） | Verified |
| 任务列表 | 11 条任务 + 分组「未关联任务的会话」11 条（CodeBuddy/Grok/Claude，含状态与模型） | Verified |
| 选中任务 | 右列：状态徽标 + 标题 + 「任务与会话标识」折叠 + 会话条「codebuddy · 模型未记录 · 已关闭」+ 用此会话继续委派（禁用并注明原因） | Verified |
| 对话气泡 | 提示词「你」气泡右对齐主色浅底；Agent 文本块「12 段 / 21:46」等；连续 Text 合并为一段 | Verified |
| Markdown 轻渲染 | `<strong>` 13 处、`<code>` 94 处；`**`/反引号字面量 0 处；注入 `<script>` 未出现（转义生效） | Verified |
| 工具折叠 | 连续工具调用收组：6 组「执行了 N 个步骤 · 工具调用 Bash/PowerShell」，默认收起；对话区 scrollHeight 从 8887 → 1471 | Verified |
| 原始事件 | 默认折叠「查看原始事件（4338 条）」；原始 JSON 仅存在于折叠区 `<pre class="ok-conv__raw">`（TreeWalker 检查无泄漏到对话区） | Verified |
| 失败任务 | 选「reply with one word: ok」：红色「失败」徽标、错误块「错误 Agent 执行失败：计费或额度出现问题（HTTP 402）。21:30」、退出行「进程退出 · 退出码 1」 | Verified |
| 会话禁用原因 | 「发送已停用：会话已关闭，不能发送 / Abort 已停用 / 关闭已停用」+ 输入框与三按钮全禁用 | Verified |
| 空态 | 未选任务时「选一条任务，对话会显示在这里。」（快照核对） | Verified |
| Console | error/warn 消息 0 条 | Verified |

## 亮/暗对比度实测（WCAG，实际取 computedStyle 计算）

| 表面 | 亮色 | 暗色（html.dark） | 判定 |
|---|---|---|---|
| 用户气泡文字 | 15.06 | 13.17 | ≥4.5 ✅ |
| Agent 气泡文字 | 17.59 | 15.54 | ≥4.5 ✅ |
| 选中任务行 | 15.06 | 13.17 | ≥4.5 ✅ |
| 「你/Agent」署名 | 5.71 | 5.14 | ≥4.5 ✅ |
| 工具组摘要/工具行 | 9.46 | 7.16 | ≥4.5 ✅ |
| 会话条提示 / 退出行 | 5.71 | 5.14 | ≥4.5 ✅ |
| 分组标题「未关联任务的会话」 | 9.46（修前 6.00） | 7.16（修前 4.42） | 修后 ≥4.5 ✅（本轮唯一修复项） |
| 次要时间/元信息 | 3.42 | 5.14 | ≥3.0（次要文字口径）✅ |

> 暗色经由给 `html` 注入 `dark` 类实测（宿主主题 store 未切换，顶栏为宿主组件不在本插件范围）；测后已还原。

## 窄屏

- 1024×800：`documentElement.scrollWidth - clientWidth = 0`，对话区、任务列表横向溢出均为 0；双栏布局不重叠、不裁切（截图实读）。等级：Verified。

## 第二轮修复复验（子代理验收后）

子代理独立验收 11/11 通过，同时指出 4 个 Minor；本轮修复后逐项复验：

| 修复项 | 复验结果 | 等级 |
|---|---|---|
| 工具步骤按 callId 归并（141 ToolCall + 13 ToolResult → 13 行摘要，`（无摘要）` 消失） | 任务 11 实点：步骤行为 `Bash · pwd · 退出码 0` 形态，无 `（无摘要）`；单测 2 条锁定 | Verified |
| 去除对话头「N 段」计数（信息噪声） | 实点快照：Agent 头、思考折叠头只保留时间，无「N 段」chip | Verified |
| 粗体包行内码渲染修复（`**`code`**`） | 1024 实点：`.ok-md__body` innerHTML 含 `<strong><code class="ok-md__code-inline">`，字面 `**` 0 处、字面反引号 0 处 | Verified |
| 1024 双栏溢出根治（grid 子项 `min-width:0` 收缩链） | 1024×800：grid 列实宽 `320px 593.333px`，详情区最右元素边缘 953 < 1024，`scrollWidth-clientWidth=0` | Verified |
| 中英文间距（正文补空格，代码内容原样） | 单测 `这个 shell 里跑 .NET 构建`；实点正文间距正常 | Verified |

复验时亮/暗两态（1920×1080）截图已读图：亮色文字正常、暗色文字可读（沿用上表对比度数值，本轮未改色），Console 0 条。测后已还原亮色与 1920×1080。

## 第三轮修复复验（子代理第二轮提出 3 个 Minor）

| 修复项 | 复验结果 | 等级 |
|---|---|---|
| 失败/错误徽标对比度（原 danger 原色压 light-9，2.61:1） | 改为 `color-mix(danger 60%, text-primary)`：浅色实测 5.55–5.57:1、暗色 8.08–8.10:1；`--el-badge--err`、`--el-badge--busy` 同步同口径 | Verified |
| 工具行混入长输出/乱码（原 output 全量拼进行内） | 行内只保留 `退出码 N` 状态，终端原文留在折叠区；最长行 91 字符、乱码 0、`（无摘要）` 0；13 行归并不变 | Verified |
| Agent 块与对话区同色不可辨 | Agent 气泡改用 `--el-fill-color` + 1px `--el-border-color-lighter`：浅色底 244,238,223 vs 区底 251,247,238、暗色 27,24,21 vs 20,17,15；文字对比度亮 16.24 / 暗 15.54 | Verified |

第三轮独立验收结论：12 项全 PASS，剩余问题「无」，`VERDICT: NO PROBLEMS`。1024 最右元素 953.3、超界 0、grid 320+593.33；控制台 0 条。



## 截图

- 亮色任务详情、暗色任务详情、失败任务详情、1024 窄屏：均通过 chrome-devtools 内联截图后**已读图核对**；该通道不支持落盘（filePath 被拒），故无持久化文件。等级：Verified（读图）/ 文件留存 Unknown。

## 观察到的数据侧不一致（非本批前端问题）

- 部分任务徽标为「成功」但结果文案是「Agent 执行失败：计费或额度出现问题（HTTP 402）」（后端把退出码 0 + 失败文案记为成功）。属后端状态判定口径，已记 TODO，不在本批改动面。

## 未覆盖 / Unknown

- 插件层冒烟 e2e（`e2e/plugins/agent-hub`）本批未跑（要求零 mock 起隔离宿主，耗时且不属本批改动面）；待下批补跑。
- 流式增长过程中「有 N 条新输出」按钮未在真实运行中触发（当前任务均为终态）；逻辑由 watcher 覆盖，未实测。
