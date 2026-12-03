# Review（06）

## Final Decision: APPROVED（实现者自核 + 证据复跑；e2e 与四命令契约均在 HEAD 工作区实跑）

## 验收过程与判断

1. **不采信「页面能打开」式自报**：真实交互验收全部走 e2e 断言链（connected 状态机、bufferText 回显+输出计数、服务端/客户端尺寸逐值对照、exit 帧、pageerror 空），非截图目测。首轮 e2e 即抓出 spec 自身的信封解包错误——修 spec 而非改后端契约（裸数组是 controller 既有形状，前端 api 层一致）。
2. **安全闸语义核对**：PTY 通道字节直达 shell、天然绕过命令权限闸，本卡选择「隔离」而非「穿透」——助手注入/单字符快捷键/历史代写对 PTY 标签全部早退并 toast 说明；WS 走一次性 ticket（60s）而非放宽宿主鉴权；controller 全端点经宿主令牌中间件（ws 端点 [AllowAnonymous] + ticket 自校验）。已逐条过目 diff 确认无绕过路径。
3. **范围核对**：新增集中于 SmartTerminal 插件前后端 + 一个 e2e spec + 一个后端测试文件；宿主侧仅三处必要基建（vite ws 代理、xterm 依赖、e2e 目录）。插件 dist 为 gitignore 产物不入库。无对既有命令闸/会话模型语义的改动。
4. **依赖红线核对**：后端零新 NuGet（ConPTY 全 P/Invoke 自包含）；前端仅 @xterm 两包（MIT），且自检确认打进插件 bundle、宿主 import map 未扩——不触发双实例面。
5. **存量断裂修复归因**：check 路径 bug 与 tsconfig 类型断裂均为依赖统一批（9faa8a40）遗留，非本卡引入；修复限定在 SmartTerminal web 配置，未触碰其他插件。

## 风险与剩余

- :51888 运行实例未侧载，发布与真实走查按 plugin-publish-verify 流程另行执行。
- PTY 会话跨宿主重启不恢复（进程即失），UI 以 exited/disconnected 态呈现，属 ConPTY 语义限制。
- 全量 `dotnet test` 基线对表结果以最终提交前复跑为准，任何新增红归本卡修。
