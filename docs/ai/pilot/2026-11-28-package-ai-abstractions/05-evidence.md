# 05 Evidence（来源等级：Verified = 本机实测原始输出）

## 传感器 1：根因日志（Verified，修复前）
- 宿主日志 15:48:37：`[McpCenter] MCP 网关已停止: http://127.0.0.1:18890` → `[McpCenter] MCP 网关启动失败（http://127.0.0.1:18890），网关降级为不可用: Could not load file or assembly 'Microsoft.Extensions.AI.Abstractions, Version=10.8.0…'`
- 宿主安装目录 DLL 清单核对：`Microsoft.Extensions.*.dll` 数量为 0（grep 空）——宿主确实不提供。
- 插件 deps 引用：`"Microsoft.Extensions.AI.Abstractions/10.8.3"`（新版 McpCenter.deps.json）。

## 传感器 2：修复后打包产物（Verified，AC1）
- 新包 zip 内容清单含 `Microsoft.Extensions.AI.Abstractions.dll`（package-plugin.ps1 输出，exit=0，版本 2.9.1.2611281558，SHA256 41462604…）。
- 已装版本目录 `plugins/McpCenter/versions/2.9.1.2611281558/McpCenter.dll` 与 zip 内哈希一致（ef8a3bc6…）；交付目录 zip 在位。

## 传感器 3：更新后宿主行为（Verified，AC2）
- 浏览器页签更新 1546→1558 成功，`/api/plugin` 版本 1558、state=5、enabled；`/api/plugin/updates` 返回 `data:[]`。
- 宿主日志 15:58:59.633：`[McpCenter] MCP 网关已启动: http://127.0.0.1:18890（官方 SDK 2.2.0 · 会话模式：无状态 · 工具数 1）`，无降级行。
- `netstat -ano`：`TCP 127.0.0.1:18890 LISTENING`（PID 50068，宿主进程）。

## 传感器 4：网关功能探针（Verified，AC3，直接 tools/call 无状态模式）
| # | keyword | total | 判定 |
|---|---|---|---|
| 1 | `database` | 4 | 基线保持 |
| 2 | `数据库` | 3 | 中文命中（matchedIn 含 description 面） |
| 3 | `文件` | 8 | 中文命中 |
| 4 | `zzz_no_hit_xxx` | 0 | 守卫语不回归 |

## AC 覆盖映射
AC1→传感器 2；AC2→传感器 3；AC3→传感器 4。

## 遗留（如实声明）
- 多词组合探针（`database sql` / tab 分隔 / 中文组合）在该实例返回 0，表现同旧版单串匹配；判别探针与 20/20 单测结论矛盾，疑执行路径取旧程序集，按用户指示不再深挖，留观察。单词检索（含中文）实测达标。
