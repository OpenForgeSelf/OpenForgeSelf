# Review（06）

## Final Decision: APPROVED（自评，待 review 复核）

### 设计裁决

1. **助手能力归属 ai-agent，宿主只给桥**：`main.ts` provide `forgeAgentAssistant` + `window.__FORGE_AGENT_ASSISTANT__`
   双通道（沿用既有 `forgeOpenPage` 规格：inject 主路、window 硬兜底，因插件与宿主可能不是同一份模块实例）。
   SmartTerminal 不再自造聊天/执行 UI —— 与 `chat-page-redesign/03-frontend-component-scheme.md` 的嵌入契约一致。
   权衡：宿主多一条全局桥；换来的是所有插件共用同一个智能体（会话、SSE、审批卡、模型路由只有一份实现）。
2. **隐藏智能体下拉走参数，不走 CSS**：`AgentAssistant.hideAgentPicker` → `AgentComposer.showAgent` → `v-if`。
   模型下拉完全不动（需求明确「模型必须仍是下拉」）。用 CSS 隐藏会留下无效 DOM 与后续样式对撞。
3. **默认角色按名称匹配（「通用助手」）而非硬编码 agentId**：`pickDefaultAgentId` 命中取该角色，
   未命中/未指定退回首项，空名单给空串。各环境 agent id 不同，硬编码必坏。
4. **宿主上下文随消息附注下发**：后端 `AgentFacadeRunExecutor` 只把 `TaskInput = snap.Text` 送进 prompt，
   embed context 落库但不注入模型 —— 前端没有别的通道让模型知道「驱动哪个会话 id」。
   代价如实登记：会话库里的用户消息带 `[宿主上下文] …` 尾巴，故展示层（新气泡 + 历史装载）统一用
   `stripContextNote` 摘除；若后续要更干净的口径，应在后端加 embed 上下文注入位（属 ai-agent 卡，另立）。
5. **工具白名单只放 4 件 st_*，不放 `st_resolve_approval`**：Agent 不得自批，也不得自己开会话；
   写/高风险命令仍走人在界面审批。配合后端 `AgentToolScopeRules.Narrow` 只能收窄的语义，
   嵌入方即使传错参数也放大不了权限（05 AC4 有定向测试证据）。
6. **回显可见性用侧栏期间的 1.2 s 增量拉块**：Agent 在服务端执行，前端没有「本地提交」动作，
   而既有 `startPoll` 在没有运行中块时会自行停表 → 助手执行的命令永远看不见。
   触发条件收紧到「真模式 + 侧栏开 + AI 标签 + 已连接 + 非 PTY」，切标签/关侧栏/卸载即停；
   PTY 会话不轮询（走 WS 帧泵自带回显，重复拉块会与帧泵打架）。
7. **EP 组件样式引用删除随本批入库**：这不是可选优化——嵌入 `AgentAssistant` 后插件 `style.css` 注入即
   把宿主 `workshop-forge` 主题令牌整体盖掉（实测「一开助手侧栏全站退回 EP 默认蓝白」），属本卡引入的
   暴露面，必须同批修，不留中间坏状态。
8. **版本号随功能入库**：SmartTerminal 2.1.0→2.2.0、AIAgent 1.10.3→1.10.4（Description 追加 v1.10.4 一句），
   与本仓既有惯例一致（功能批 bump，插件更新通道按版本号判更新）。frozen 字段未动，无需 ADR。
9. **CT 画廊 / fixture 保留旧静态聊天标记**：画廊是设计资产，不为本次改动重写；真模式与 fixture 分支分开。

### 风险与遗留（如实登记）

10. **真实 LLM 路径未验**：沙箱无外网模型凭据，端到端用宿主已配置的 `mock` provider 的
    `toolCalls` 规则触发工具调用。执行链（`st_run_command` → `SubmitCommand` → 真 bash → 回显）是真的，
    但「真实模型是否会稳定选对工具/带对 sessionId」未实测。
11. **Windows / PTY 分支未实机验证**：沙箱 `meta.features.pty=false`，验证走的是本机 bash 非 PTY 会话。
    PTY 会话下助手执行命令的回显路径（WS 帧泵）本卡刻意不轮询，需 Windows 实机复验。
12. **全量 `dotnet test` 未做 HEAD 红名单集合 diff 闭环**：本卡 diff 零 `.cs`；当时全量红集中在
    Windows 路径/shim/编码类存量红。不做「零新增红」宣称，见 07。
13. **`surfaceKey` 随活动会话变化**（= 终端会话 id）：切标签会换到另一条助手会话上下文，
    与「一个终端标签对应一段对话」的意图一致，但用户侧暂无会话列表入口，历史靠 ai-agent 侧栏找回。
14. **`smart-terminal.live.spec.ts` 的版本口径（v2.0.x）与本卡 bump 后的 plugin.json 已脱钩**：
    该 spec 面向 51888 侧载实测的历史脚本，本卡只替换助手步，未动其版本断言，留待 live 走查卡统一收。
