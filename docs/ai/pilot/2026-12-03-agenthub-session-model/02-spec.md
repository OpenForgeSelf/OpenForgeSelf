# 02 Specification — 会话模型回写

> Task ID：PILOT-2026-12-03-agenthub-session-model

## Functional Requirements

- FR-1 用户未显式选择模型时，`OarTransport` 在会话存活期内调用 `session.status`，解析 `model` 值并写回会话记录。
- FR-2 两个时点都要尝试：`session.open` 成功后、以及回合结束 `dispose` 之前（部分运行时在回合结束才确定模型）。
- FR-3 用户显式选择模型时完全跳过读取与写入。
- FR-4 写入采用「库内为空才写」语义，只更新 `Model` 与 `UpdateTime` 两列。

## Input

- `req.Model`：可能为空（未选）或用户显式值。
- Worker `session.status` 的 `model` 字段：折叠对象 `{value:String?, seq:Int32}`；兼容早期裸字符串。

## Output

- 会话记录 `AgentHubSession.Model` 写入运行时报告值；读取失败/无值时不写。

## Business Rules

- BR-1 用户显式选择 > 运行时报告。
- BR-2 一次运行最多写一次（库内已有值即拒绝）。
- BR-3 部分更新不得覆盖其它写方并发更新的列（Generation / LastTaskId / 事件序号等）。
- BR-4 静态更新绕过 XCode 实体缓存，必须同时失效 `Meta.Cache` 与 `Meta.SingleCache`。

## Boundary Conditions

- `sessionKey` 为空 / `model` 为空：直接返回 false。
- 会话不存在：返回 false，不抛。
- `session.status` 非 JSON 对象、或缺 `model`、或 `value` 非字符串：返回，不写。
- Worker 已退出 / RPC 失败 / 超时：捕获并降级为空，不阻断回合。

## Error Handling

- 任何读取异常只记 Debug 日志，不改变回合结果与任务状态。
- 写入后若进程在回读缓存前退出，下次读取以库为准（缓存已失效）。

## Compatibility

- 折叠对象与裸字符串两种 `model` 形状都接受。
- 历史会话 `Model = null` 保持原样；前端「模型未记录」降级文案不变。
- 不改实体列、不改 DTO、不改前端。

## Non-functional Requirements

- 读取发生在已有会话生命周期内，不新增进程、不新增协议调用类型。
- 读取失败路径不得增加回合耗时（错误立即吞掉并降级）。

## Interaction Design（交互说明）

本任务不改前端代码，用户可见变化仅来自数据：

| 交互点 | 触发 | 结果 |
| --- | --- | --- |
| 任务详情标题 | 打开含关联会话的任务 | 新会话显示「运行时 · 实际模型 · 状态」；历史空值会话仍显示「模型未记录」 |
| 会话列表行 | 打开任务台列表 | 同上，模型有值即显示 |

五态：加载/空/出错/无权限不变；正常态在模型可用时展示真实值，不可用时维持原文案。不改颜色、布局与对比度。

## Acceptance Criteria

- AC1 未显式选模型时，回合结束后会话 `Model == "scripted-1"`（真实 Worker）。
- AC2 运行实例/单测中显式模型优先，运行时值不覆盖。
- AC3 `FillModelIfEmpty` 只写一次，且不覆盖 Generation/LastTaskId/Status。
- AC4 读取失败/无模型时保持空值，回合结果不受影响。
- AC5 AgentHub 命名空间用例不新增失败（与修改前的 10 项既有失败基线一致）。
