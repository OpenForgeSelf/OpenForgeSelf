# ADR-0004 · 安全红线精确化：区分用户实例与隔离实例

- Status: Accepted
- Date: 2026-12-09
- Context: AGENTS.md §5 与 4 个技能反复写「禁止停/启/杀宿主进程」，但没有任何一处写正向许可。agent 把「禁碰用户运行中的实例」泛化成「禁起任何宿主实例」，在 2026-12-09 启动参数协议实机走查中停下来问用户「要不要启动本地实例」，而 `scripts/dev-stack.ps1` 本就是为隔离验证设计（独立 InstanceId + DataRoot + 端口，teardown 只杀本次进程）。

## Context

1. 保护对象是**用户正在使用的那个实例**（如 `:51888` 发布实例、用户手动起的控制台实例），不是「宿主进程」这个类别。
2. `dev-stack.ps1` 起的隔离实例具备三重隔离：`FORGESelf_INSTANCE_ID`（绕开全局 Mutex）、`FORGESELF_PORT`（顺延端口）、`FORGESELF_DATA_ROOT`（隔离数据根）；二次进程继承同一 shell 的三件套即命中隔离实例，不碰用户实例。
3. e2e 技能自身已写明：globalSetup 每天自动起隔离宿主、teardown 只杀本次进程——隔离实例的起停本就是既有常规模式。
4. 禁令散落 6 处（AGENTS §5、e2e-testing、plugin-development ×2、plugin-compliance-audit、plugin-publish-verify ×2），部分措辞绝对化（如「禁止停/启/杀宿主」无限定），但无一处补正向许可，导致语义漂移。

## Decision

1. 安全红线统一精确化为：**禁止停/启/杀「用户运行中的」宿主实例**；保护对象是具体实例，不是进程类别。
2. 新增正向许可：**agent 可为本地验证自由起停 `dev-stack.ps1` 隔离实例（独立 InstanceId + DataRoot + 端口），无需询问用户**；本地验证直接走隔离实例，不再因「宿主不能动」停下。
3. 同步改写 AGENTS.md §5 危险命令条，以及 e2e-testing / plugin-development / plugin-compliance-audit / plugin-publish-verify 四处绝对化措辞，全部补上正向许可。
4. 仍属红线、不变：停/启/杀用户运行实例、不可逆写（删库、清目录、覆盖用户数据）、测试删库文件/目录、在运行实例侧载插件（须用户同意）。
5. 例外边界：协议 opener / 浏览器弹标签等**可见外部动作**仍按 SOUL.md 先问；本 ADR 只放开「隔离实例起停」这一动作，不扩展为其它外部动作免问许可。

## Consequences

- 正向：下次本地验证（含二次进程、协议、e2e）直接用 dev-stack 隔离实例，不再误停等用户确认；禁令保护对象与既有 e2e 模式一致。
- 代价：agent 起停实例前须确认是隔离实例（InstanceId/DataRoot/端口非用户实例），多一次自检；措辞改动涉及安全红线（AGENTS 五段），需 `check-agents-md.sh` 守护。
- 风险：若误把用户实例当隔离实例起停，仍属红线——以「三件套环境变量 + 独立端口」作为判定依据，不用进程名猜测。
- 被放弃的备选：① 只改技能不动 AGENTS.md —— 下次读 AGENTS.md 仍会被绝对化措辞带偏，治标不治本；② 只写进用户级全局记忆 —— 项目内其它 agent / 协作者读不到，不生效。
