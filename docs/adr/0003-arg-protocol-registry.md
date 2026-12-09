# ADR-0003 · 启动参数协议在常驻实例处理

- Status: Accepted
- Date: 2026-12-09
- Context: 外部调用方拉起工具并携带连接参数；入口自身处理不了的参数需遍历插件注册的协议，命中交插件处理。仓库已有 `forgeself:` 登记与二次进程转交，但解析硬编码、端点写死单一插件，不具备通用注册能力。

## Context

1. 二次进程由外部调用方拉起，短命。若在其中识别协议并创建终端会话，会话会随进程退出销毁。
2. `IContext` 的共享表按服务类型单值存储（`ConcurrentDictionary<Type, object>`），同一类型多次 `Register` 会互相覆盖，不能用「多注册 `IArgProtocolHandler`」表达多协议。
3. 插件 `Apply` 在宿主 `Build()` 之前执行，宿主 DI 此时不可用；已有 `ProvideHostService` 范式可提前 seed 同一实例。
4. 宿主 HTTP API 形状与 `Abstractions` 公共类型属公共契约，新增需留决策依据。

## Decision

1. 新增宿主契约 `IArgProtocolHandler` / `IArgProtocolRegistry` / 请求与结果 DTO（`ForgeSelf.Abstractions`）。
2. 插件在 `Apply` 内经 `ctx.Get<IArgProtocolRegistry>()` 注册处理器；宿主在 Build 前用 `ProvideHostService` 把同一 registry 实例 seed 进根上下文，并注册进宿主 DI。
3. 二次进程互斥量命中时不识别、不建会话，只把原始 args 经通用端点 `POST /api/protocol/inbound` 转交常驻实例后退出 0。
4. 冷启动在 `CreateWebApplication` 返回后直接派发原始 args；命中结果带 `FrontendRoute/Query`，由宿主通用 opener 带 token 打开浏览器。
5. 识别与处理全部在常驻实例；二次进程只做传输。
6. 既有 `forgeself:` 与 `--open-terminal` 路径保留，不替换。

## Consequences

- 正向：协议逻辑只写一份在插件；短命进程不加载插件、不建会话；宿主不认识具体插件页面。
- 代价：新增一条宿主 HTTP 端点与一组公共契约类型（兼容新增，非破坏）；二次进程会转发非宿主控制参数，未命中时多一次空转 POST。
- 风险：registry 未在 `Apply` 前 seed 会导致注册静默丢失 —— 以启动日志断言覆盖。
- 安全：口令只在请求体与内存，不进 URL / query / 日志 / 收件箱。
