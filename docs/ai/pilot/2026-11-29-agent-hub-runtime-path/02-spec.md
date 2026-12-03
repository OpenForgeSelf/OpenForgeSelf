# 02 Spec

## Functional Requirements
- FR-01：运行时列表加载完成前只显示局部 loading，不显示登记补集。
- FR-02：模型弹窗点击即打开并显示 loading；请求完成展示名单；仅用户点击模型后写入选择。
- FR-03：安装态统一映射为已安装、未安装、当前版本不支持、随插件内置、待确认；原因详情折叠。
- FR-04：一屏只保留一个实心主操作；安装使用次按钮。
- FR-05：登记弹窗正文滚动、标题和操作区固定，取消/保存始终可达。
- FR-06：委派候选严格来自真实已安装 runtime；提交前保证同 RuntimeId 的默认 OAR 口。
- FR-07：任务标题为可读提示词摘要；检测乱码并显示替代说明。
- FR-08：OAR 事件映射为规范类型，Text 只累积真实回复；未知结构不默认当回复。
- FR-09：任务结果与 Records 默认可读，原文展开；截断 JSON 不得破坏结构。
- FR-10：品牌浅色图标使用当前文字色清晰版本，尤其 Antigravity。
- FR-11：安装预览拆分人话说明与命令块，不直接铺厂商 source/display。
- FR-12：会话行以 Agent 名、运行时名、模型和状态为主，SessionKey 作为次要可复制信息。
- FR-13：Closed/Interrupted 会话禁用发送、Abort、关闭并显示原因；后端同样拒绝。
- FR-14：显式模型贯通 DelegationRequest → 会话身份 → AgentRunRequest → Worker session.open 与会话持久化。

## Input
用户点击、提示词、RuntimeId、模型 id、会话操作；OAR models/installPlan/install/event/records 外部载荷。

## Output
本机 Agent 卡片、模型名单、安装结果、委派任务、可读回复、会话 Records、明确禁用原因。

## Business Rules
- available 仅由真实 installation `available + executable` 推出。
- 模型默认标记不等于用户选择。
- 模型选择按 RuntimeId 保存，提交时随请求发送。
- 无 model 的新会话保持未指定，不用默认模型静默替代。
- 已关闭会话不是可操作会话。

## Boundary Conditions
空模型、模型请求失败、超长文本、损坏/截断 JSON、纯文本历史 Records、未知 OAR kind、加载竞态、Closed/Interrupted、无 CLI profile、bundled/unsupported。

## Error Handling
局部 loading 必须结束；错误显示人话和重试；原始错误放详情；旧响应不得覆盖新请求；关闭态返回明确业务拒绝。

## Compatibility
兼容旧任务/Records 的 JSON、纯文本和损坏载荷；不改实体结构；保持既有 API 包装和鉴权。

## Non-functional Requirements
亮暗主题对比度达标；按钮键盘可达；禁用原因可见；长原因不撑破卡片网格；弹窗操作不超出一屏。

## Interaction Design
| 交互点 | 触发 | 结果 | 状态模型 | 反馈 | 空态 | 边界 |
|---|---|---|---|---|---|---|
| 进入本机 Agent | 打开页面 | 先 loading，后卡片与计数 | loading/error/empty/normal | 局部“正在读取” | 读取完成后显示无 Agent | 不先显示 extraAgents |
| 模型 | 点模型 | 立即开弹窗并 loading，后名单 | loading/empty/error/normal | 弹窗内状态 | 无可选模型 | 不自动选中；旧响应丢弃 |
| 安装 | 点安装 | 显示人话步骤与独立命令块 | preview/running/done/error | 次按钮，不抢主操作 | 不支持时解释 | unsupported 不提供执行 |
| 委派 | 选已安装 runtime、填提示词 | 同 RuntimeId 默认 OAR 口，提交模型 | idle/submitting/error | 主按钮 loading | 无已安装 runtime | 不可用 runtime 不在下拉 |
| 任务台 | 点任务 | 显示提示词摘要与可读回复 | loading/empty/error/normal | 原文可展开 | 无回复说明状态 | 乱码替代；JSON 不作正文 |
| 会话 | 点会话 | 显示 Agent/runtime/model 与可读 Records | loading/closed/interrupted/normal | 操作禁用原因 | 无记录 | 关闭态不可发送/Abort/关闭 |
| 登记 | 点新增/编辑 | 固定标题与操作，正文滚动 | idle/saving/error | 保存反馈 | 无 | 取消始终可见 |

视觉规格：沿用 `--el-*` token；卡片网格等高，不长英文撑行；主按钮每屏一个；亮暗两态分别验证；图标使用当前文字色；间距沿用既有卡片/弹窗节奏。

## Acceptance Criteria
- AC-01..AC-13 与用户 13 项逐条对应，均有自动测试或浏览器证据。
- AC-14：Worker 请求和会话实体中的 model 等于用户选择。
- AC-15：无 CLI profile 的已安装 runtime 能直接委派，不出现“没有可用交互口”。
- AC-16：文档与真实页面一致，刷新会探测，委派候选来自已安装 runtime。
- AC-17：浏览器实点覆盖本机 Agent、模型、安装结果、委派、任务台、会话和一台未点名已安装 Agent。

## Unknown
- 当前运行实例加载新后端产物的实际更新入口需浏览器确认；不擅自重启。
- 某台真实 Agent 的模型列表是否返回可用项，以现场实测为准；不伪造。
