# 048 · 启动参数协议注册

> 状态：2026-12-09 实现（pilot `2026-12-09-arg-protocol-registry`，ADR-0003）。

外部调用方拉起本工具并携带连接参数。入口只处理自身认识的控制参数；不认识的参数不再直接报错，而是遍历插件注册的协议，命中后交由该插件处理。

## 功能点

- FR-1 宿主提供协议契约：`IArgProtocolHandler`（Id / Order / `CanHandle` / `HandleAsync`）、`IArgProtocolRegistry`（按 Order 排序、遍历短路、单个处理器异常隔离）、请求与结果 DTO。
- FR-2 插件在 `Apply` 内经 `ctx.Get<IArgProtocolRegistry>()` 注册处理器；宿主在 Build 前把同一 registry 实例 seed 进插件根上下文，并注册进宿主 DI。
- FR-3 通用入站端点 `POST /api/protocol/inbound`（ApiKeyPolicy）：只接收原始 args 与来源，返回 `{handled, sessionId, route}`；口令不进 URL、不进 query、不进日志。
- FR-4 二次进程：全局互斥量命中时不识别、不建会话，只把原始 args 经通用端点转交常驻实例后退出 0；转交失败退出 2；非打开请求仍按原逻辑退出 1。
- FR-5 冷启动：宿主建好 WebApplication 后，在启动 Web 前用同一 registry 派发原始 args；命中结果中的 `FrontendRoute/Query` 由宿主通用 opener 带 token 打开浏览器。
- FR-6 智能终端插件注册 SSH 连接协议：识别 SecureCRT 形态（`/T /ssh2`、`/L`、`/PASSWORD`、`/ARG`、`/p`）与 SSH URL 形态（`-url ssh://…`）；解析后建 SSH 会话拿 sessionId、入收件箱、返回前端路由。

## 关键决策

| 决策 | 选择 | 理由 |
|------|------|------|
| 多处理器注册载体 | 注册表 `IArgProtocolRegistry` | `IContext` 共享表按类型单值（`ConcurrentDictionary<Type, object>`），直接多次注册同类型会互相覆盖 |
| 识别与处理落点 | 常驻实例 | 二次进程短命，识别放这里会随退出销毁会话；注册表与插件只在常驻进程就绪 |
| 冷启动派发时机 | `CreateWebApplication` 返回后直接派发 | 此时插件 `Apply` 已完成；同步可见失败，不引入 HostedService 时序 |
| 浏览器触发 | 结果带 `FrontendRoute/Query`，宿主通用 opener 打开 | 宿主不认识具体插件页面，保持框架与插件解耦 |
| 契约记录 | ADR-0003（Accepted） | 宿主 HTTP API 形状与 Abstractions 公共类型均为公共契约 |

## 数据边界

- 口令只在 HTTP 请求体与进程内存出现；日志只记 `handlerId + passwordProvided + sessionId`，不记原文。
- SSH 连接走插件既有 `OpenSession` / `StartSshShell`，不启动 `ssh` / `wsl` 等外部进程。
- 参数还原规则：`Uri.UnescapeDataString` 还原 `%22` 等转义，再去外层成对的单双引号；端口缺失取 22；孤立的非开关 token 兜底为主机。
- 未命中任何协议时，冷启动零副作用继续；二次进程按原「已有实例在运行」错误退出。

## 兼容性

- 既有 `forgeself:` 协议登记与 `--open-terminal` 深链保留，仍由 `TerminalLaunchBootstrap` 处理；本框架是新增路径，不替换旧路径。
- `plugin.json` 冻结字段（`Id / EntryAssembly / EntryType / Permissions / frontend.entry`）不改，协议注册走运行时 `Apply`，不新增清单字段。

## 用户验证清单

- [ ] 常驻实例已运行时，用外部调用方传 SecureCRT 形态参数拉起工具：新进程退出，常驻实例新增 SSH 会话标签，浏览器自动打开该会话。
- [ ] 同上，用 SSH URL 形态（口令含 `%22` 或引号）验证：连接成功，口令不出现在地址栏、日志、收件箱。
- [ ] 冷启动（无常驻实例）带协议参数：宿主正常起来并打开会话，地址栏无口令。
- [ ] 传一个无人认领的参数组合：二次进程按原错误退出，不误建会话。
- [ ] 宿主日志核对：只有 `handlerId + passwordProvided + sessionId`，无口令原文。
