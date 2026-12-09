# 02 · Spec — sems 工具计数断言修复

## 需求

`ForgeSelf.Api.Tests/Plugins/Sems/EngineeringPluginsControllerTests.cs` 中
`Apply_Registers_EngineeringPluginService_Without_Changing_Tool_Count`：

1. `plugin.ToolExtensions.Should().HaveCount(23)` → `HaveCount(24)`，并加一行中文注释说明 46b16c5f 归属。
2. 其余断言（`sems_` 前缀守卫、服务注册断言）不动；该文件其余测试不动；任何业务代码不动。

## 验收标准（AC）

- **AC1**：断言值为 24，且带中文归属注释（46b16c5f）。
- **AC2**：该测试单跑通过（`dotnet test --filter FullyQualifiedName~Apply_Registers_EngineeringPluginService`）。
- **AC3**：diff 仅 1 文件 1 处断言 + 注释；无其它文件混入。

## 非目标

- 不改 `ToolExtensions.cs` / 插件清单 / 任何业务代码；不动 `scripts/test-baseline.txt`；不推送。

## 影响面

- 仅测试进程内断言；生产产物、API 形状、前端零影响。工具数再变时该守卫会再次红（设计如此），届时按同流程判责。

## Interaction Design

纯测试断言修复，无 UI / API / 用户交互面；无需交互设计。
