# Evidence（05）

> tl 代录（2026-12-01 合并执行前）。证据源：看板 t_a05f81a9 卡评（be 交付自评 + review 独立复核），非本目录作者亲测。

## be 交付证据（卡评，2026-12-01）
1. 聚焦套件独立复跑：`dotnet test ForgeSelf.slnx --filter "FullyQualifiedName~SearchToolsToolFunction|FullyQualifiedName~McpCenter"` → **245/245 绿，exit 0**（含新增 McpCenterObservabilityGatewayTests 网关真启测试）。
2. 全量对基线：ForgeSelf.Api.Tests 4115 例，38 红对基线 v1（红名单集合 diff：进 1 出 1 均 flaky；`CallerCancel_KillsProcess` 复跑单跑绿；符合「非本卡 flaky 登记观察，二次复现再立卡」流程）。
3. AC5 隔离网关实测（实例 18891，发布实例 51888 未触碰）：unknown tool 相近名提示、错误信封统一、参数告警、熔断打开、快照 5/5 通过（live-evidence.txt 附件随卡）。
4. 18890 之谜终结：18890 端口被生产宿主（PID 30560）占用，runner 顺延配置至 18891——t_aa85c7be 卡上「Kestrel ~7s 存活窗口」误诊正式作废；生产宿主全程未动。

## review 独立复核（approved round 1 · artifact lens，2026-12-01）
1. 聚焦套件独立复跑 245/245 绿 exit 0。
2. 隔离网关 18891 从零复跑 5/5（信封+相近名+参数告警+熔断打开+快照，用后清理无僵尸、生产宿主 18890 全程未动）。
3. 17 文件无夹带、ToolSearchScorer 零触碰、兄弟卡（t_aa85c7be）内容保真。
4. 评审重点 6 项（tl #109）全核：夹带面/生产宿主红线/熔断补口行为变更（+2 单测锁定）/信封迁移完整性/plugin.json 版本口径/实测可复跑。

## 结论等级
- **Verified**（双独立复跑：be 自证 + review 从零复跑，exit code 与日志双重留痕于卡）。
