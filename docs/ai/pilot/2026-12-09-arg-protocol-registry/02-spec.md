# 02 · Spec

## Functional Requirements

- FR-1 宿主新增 `IArgProtocolHandler` / `IArgProtocolRegistry` / 请求结果 DTO；registry 按 Order 排序，`CanHandle` 首个 true 短路，单 handler 异常隔离。
- FR-2 插件 `Apply` 经 `ctx.Get<IArgProtocolRegistry>()` 注册；宿主 Build 前 seed 同一实例并注册进宿主 DI。
- FR-3 `POST /api/protocol/inbound`（ApiKeyPolicy）收 `{args, source}`，返回 `{handled, sessionId, route, query}`。
- FR-4 二次进程互斥量命中时转交原始 args 后退出 0；转交失败退出 2；非转交请求仍退出 1。
- FR-5 冷启动 Build 后派发 args；命中由宿主通用 opener 带 token 打开 `route?query`。
- FR-6 智能终端插件注册 SSH 协议：SecureCRT 形态与 SSH URL 形态；口令还原+去引号、端口缺省 22、孤立 token 兜底主机；建会话拿 sessionId、入收件箱。

## Input / Output

- Input：启动参数数组（两套格式）或二次进程 HTTP POST。
- Output：常驻实例新开 SSH 会话标签 + 浏览器打开该会话；二次进程退出码 0。

## Business Rules

- 口令只在请求体与内存；不进 URL、query、日志、收件箱。
- 未命中任何协议：冷启动零副作用继续；二次进程按原「已有实例」错误退出 1。
- 既有 `forgeself:` / `--open-terminal` 保留，不替换。

## Boundary Conditions

- 无密钥 SSH 走交互式认证；口令缺失由插件既有 409 password_required 路径处理。
- `wsl-ssh` / `custom:` 不在本批协议范围。
- 非 Windows 不写注册表；既有协议登记约束不变。

## Error Handling

- 单 handler 抛异常：记日志并继续下一个 handler，不影响其它协议。
- registry 未 seed：启动日志断言失败可见，不静默。
- 转交失败：退出 2，不建会话。

## Interaction Design

无新增界面交互。浏览器打开沿用 `TerminalUiOpener` 的 `/smart-terminal` 页面与 `TerminalOpenInbox` 收件箱机制；本批只把路由与 query 改为协议结果驱动。

## Acceptance Criteria

- AC1 二次进程带 SecureCRT 形态参数 → 退出 0，常驻实例新开 SSH 会话，浏览器打开该会话。
- AC2 二次进程带 SSH URL 形态（口令含 `%22` 或引号）→ 连接成功，口令不进地址栏/日志/收件箱。
- AC3 冷启动带协议参数 → 宿主起来并打开会话，地址栏无口令。
- AC4 未命中协议的参数 → 二次进程按原错误退出 1，不误建会话。
- AC5 单 handler 异常不影响其它 handler；`CanHandle` 短路顺序正确。
- AC6 048 需求文档 + ADR-0003 + README 索引齐全；全仓无禁用字眼。
