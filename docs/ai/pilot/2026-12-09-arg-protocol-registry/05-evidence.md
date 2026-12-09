# Evidence（05）

来源等级：Verified（2026-12-09，工作区实现后实测；二次进程真实拉起见 Limitations）。

## AC1 二次进程带 SecureCRT 形态参数 → 常驻实例新开会话

- 代码：`TerminalLaunchBootstrap.TryForwardToRunningInstance` 在 Mutex 命中时调用 `TerminalInstanceForwarder.TryForward(args, out handled)`，转交原始 args 到 `POST /api/protocol/inbound`，命中返回 0（Program.cs 打印并退出 0）。
- 单测：`ArgProtocolRegistryTests.HasForwardableArgs` 验证 `/T /ssh2 host` 可转交；`SshArgProtocolHandlerTests.Parse_SecureCRT_全字段` 验证 host/user/port/password/extra 解析。
- 会话创建：`SshArgProtocolHandlerIntegrationTests.HandleAsync_建会话并入收件箱_口令不落日志与收件箱` 验证 `OpenSession` 被以 `source="arg-protocol"` 调用、`SessionId=s-abc123` 入收件箱。
- **实机（2026-12-09 10:35，dev-stack 隔离实例 7301/7399）**：PowerShell 原生启动二次进程带 SecureCRT 参数 → 退出 0 + 日志 `派发命中 smart-terminal.ssh-connect handled=True session=s-513b…`；Playwright 走查 `arg-protocol.live.spec.ts` AC1 用例 → 浏览器自动切智能终端页、`st-tab-*` 会话标签可见、收件箱被前端消费清空、地址栏无口令，截图 `screenshots/live-dev-stack/arg-protocol-ac1-securecrt.png`（像素确认 `root@127.0.0.1` 已连接提示符）。
- 等级：**Verified（实机 + 截图）**。

## AC2 SSH URL 形态（口令 `%22` / 引号）→ 连接成功且口令不泄漏

- 单测：`Parse_SSH_URL_转义引号口令_还原`（`%22p%3Aw%22` → `p:w`）、`Parse_SSH_URL_直引号口令_去外层引号`、`Parse_SSH_URL_端口非法_兜底22`。
- 集成单测：口令 `s3cret` 只出现在 `CreateSessionRequest.Password`；`TerminalOpenInbox.Drain()` 的 notice.Query 不含口令；`ArgProtocolController` 只记参数个数，registry 只记 handlerId/session，异常只记类型名。
- **实机（2026-12-09 10:35）**：Playwright 走查 AC2 用例 → 二次进程带 `-url ssh://root:%22s3cret%22@127.0.0.1:2222` 退出 0、会话标签可见、地址栏断言无 `s3cret`/`%22`/`password|passwd|pwd` 全过；截图 `arg-protocol-ac2-ssh-url.png`（像素确认无口令泄漏）。
- 等级：**Verified（实机 + 截图）**。

## AC3 冷启动带协议参数 → 宿主起来并打开会话，地址栏无口令

- 代码：`Program.cs` 的 `--console` 分支与"其他参数"分支在 `CreateWebApplication` 后调用 `ArgProtocolRegistry.DispatchColdStart(app.Services, args)`；命中后 `ProtocolUiOpener.OpenIfRequested()` 带 token 打开 `/smart-terminal`（query=null，不触发页面重复建标签）。
- 单测：`DispatchColdStart` 经 registry 派发命中后 `RequestOpen` 登记（源码路径）；`SshArgProtocolHandlerIntegrationTests` 验证 Query=null。
- **实机（2026-12-09 11:21，隔离实例）**：停 dev-stack 后端腾出 7301（无常驻实例）→ 冷启动 `dotnet ForgeSelf.dll --console '-url' 'ssh://root:%22s3cret%22@127.0.0.1:2222'`（`FORGESELF_DEV_MODE=1` + 隔离三件套，**不设** `FORGESELF_NO_TRAY`）→ 日志链：`已注册处理器 smart-terminal.ssh-connect(Order=100)` → `识别 SSH 连接：host=127.0.0.1;port=2222;passwordProvided=True` → `派发命中 … session=s-0d5f65a948164a75ba882804d3baf656` → `已打开浏览器页面（handler=smart-terminal.ssh-connect）`。会话 API `GET /api/smart-terminal/sessions` 返回该会话 `status=connected`、`title=AC3冷启动`、`source=arg-protocol`、`passwordProvided=false`（口令未落会话/地址栏）。**冷启动派发 + opener 弹窗 Verified（日志+API）**。
- **实机暴露并修复真实缺陷**：冷启动带宿主控制参数 `--plugins-dir <path>` 时，`SshArgProtocolHandler.ParseSecureCrt` 的"孤立 token 兜底主机"把 `--plugins-dir` 误认作主机（`host=--plugins-dir`）。修法：`ParseSecureCrt` 遇 `--` 前缀 token 跳过并跳过其值；补回归单测 `Parse_SecureCRT_宿主控制参数不误当主机`（断言 host=realhost）。修复后冷启动 host=127.0.0.1 正确。
- **冷启动像素截图未产出**：dev-stack 隔离环境后端 `wwwroot` 为空，opener 弹的 `http://127.0.0.1:7301/smart-terminal` 是空白页；前端 7399 无收件箱事件不会自动切到智能终端页。AC1/AC2 已有同类页面像素截图证明渲染正确。冷启动的"会话建成 + opener 弹窗"以日志 + 会话 API 为据。
- 等级：派发/会话/opener **Verified（实机日志+API）**；冷启动专属像素截图 Unverified（环境限制，非产品缺陷）。

## AC4 未命中协议的参数 → 按原错误退出 1，不误建会话

- 代码：`TryForwardToRunningInstance` 未命中返回 -1，Program.cs 落到原「另一个实例已在运行」错误退出 1。
- 单测：`HasForwardableArgs` 对 `--console` / `--instance-id=` / `install` / 空参数返回 false；`DispatchAsync_未命中_返回Unhandled` 返回 Handled=false。
- 等级：Verified。

## AC5 单处理器异常隔离 + 短路

- 单测：`DispatchAsync_首个命中即短路`（second.Calls=0）、`DispatchAsync_单处理器异常_继续下一个`（good.Calls=1，结果由 good 返回）、`Register_同Id重复注册_幂等`、`Handlers_按Order排序`。
- 等级：Verified（13 例）。

## AC6 文档齐全 + 无禁用字眼

- `docs/02-features/048-arg-protocol-registry.md`、`docs/adr/0003-arg-protocol-registry.md`、`docs/README.md` 索引、pilot 00–04 齐全。
- 检索：新增工件与代码零命中禁用字眼（既有历史文档 `Plugins/SmartTerminal/docs/ui-design-brief.md` 等不在本批范围、未改动）。
- 等级：Verified。

## 回归命令与结果

| 命令 | 结果 |
|------|------|
| `dotnet build ForgeSelf.slnx --nologo` | exit 0 / 0 错误（2026-12-09） |
| `dotnet test ... --filter "FullyQualifiedName~ArgProtocol\|FullyQualifiedName~SshArgProtocol"` | 21 + 8 = 29 通过 / 0 失败 |
| `dotnet test ... --filter "Category=Smoke"` | 9 通过 / 0 失败 |
| `node ForgeSelf.Web/scripts/check-features.mjs` | 通过（25 项，代码与清单一致）；ArgProtocol 控制器入基础设施 deny |
| `dotnet test ForgeSelf.slnx --nologo`（全量） | 46 红 / 4258 例；对表 backend 38 基线：32 命中、12 不在基线（归属见 07 Limitations 与 TODO） |
| `pnpm -C ForgeSelf.Web lint` | 本卡验证时为 exit 1（`pluginApi.ts:345` 存量 error，本卡零改动）；该 error 已由后续在途批清零，当前 lint 0 error / 32 warning |
| `E2E_FRONTEND_URL=…7399 E2E_API_TOKEN=<dev-stack> pnpm exec playwright test --config=playwright.evidence.config.ts e2e/plugins/smart-terminal/arg-protocol.live.spec.ts` | 2 passed / 0 failed（AC1+AC2 实机 + 截图，2026-12-09 10:35） |

## Limitations

- AC3 冷启动派发 + opener 弹窗已实机 Verified（日志+会话 API）；冷启动专属像素截图未产出——dev-stack 后端 wwwroot 空、前端无收件箱事件自动切页，属隔离环境限制，AC1/AC2 同类截图已证明页面渲染。
- 多实例并存（`FORGESELF_INSTANCE_ID`）时 `TerminalInstanceForwarder` 读全局 `ForgeSetting.PortNumber`，可能转交到错误实例——沿用既有实现，非本批新增，记 TODO 观察。
- 冷启动"其他参数"分支未命中协议时 app 已建未 Run，有插件初始化副作用（资源浪费）——可接受，后续若频繁出现再优化。
