# 智能体默认挂载 MCP 中心万能工具 · 测试计划

- 版本：v1.0.0
- 日期：2026-12-07（Asia/Shanghai）
- 对照需求：[01-requirements.md](./01-requirements.md) v1.0.0
- 对照提交：与需求一并收进 Team Leader 指定分支后填写 SHA
- 实现对照基线：`origin/main` `e97c2b36`
- 状态：计划已与需求 v1.0.0 对齐。先不锁门禁，不宣布完成，不自行合入 main。实现收进分支后再按本计划做宿主复验。

本计划覆盖 F01–F08。没有对应宿主证据不得记 pass。画廊、单测、e2e 只能记 precheck。

## 环境

在 Linux 宿主上复验。七个内置 Agent 都要抽到，至少完整走通「通用助手」和「程序员」。准备：一个当前档位允许的无害宿主工具；一个仅完全访问才允许的目标（如 `run_terminal_command`）；可选一台已连接的外部 MCP，用于 F02 的外部全名。MCP 中心未启用的降级用临时停用或隔离实例测，测完恢复。

## 用例

**F01 默认可见**  
步骤：分别打开通用助手、程序员，以及其余五个内置 Agent；再新建一个自定义 Agent。均不传 `toolScope`、不手工勾选工具，看工具面板和实际挂载。  
预期：都能看到 `universal_tool`、`list_tools`、`search_tools`。默认集合没有 `run_terminal_command`。  
截图：`F01-generalist-linux.png`、`F01-programmer-linux.png`、`F01-new-custom-linux.png`；其余内置 Agent 可附清单或合并截图。接口记录可附默认挂载列表。

**F02 能力包完整**  
步骤：标准档下，用 `search_tools` 或 `list_tools` 找到一个允许的宿主工具全名，再经 `universal_tool` 调用；若有已连接外部 MCP，再对 `mcp.<服务器id>.<工具名>` 调用一次。  
预期：发现和调用都成功，结果正确。  
截图：`F02-list-or-search-linux.png`、`F02-universal-host-linux.png`，有外部 MCP 时加 `F02-universal-mcp-linux.png`，并附接口记录。

**F03 不误挂命令执行**  
步骤：核对默认集合；在标准档用 `universal_tool` 指定 `run_terminal_command`。  
预期：默认列表无该工具。转发被拒绝，不启动进程，有可理解原因。  
截图：`F03-default-no-terminal-linux.png`、`F03-forward-denied-linux.png`，附拒绝响应。

**F04 不扩权**  
步骤：只读档经 `universal_tool` 调写文件或执行命令；标准档调一个仅完全访问才允许的工具；再对照三档下 `list_tools` / `search_tools` 的结果。  
预期：越权转发均拒绝且无副作用。列举和检索只出现当前档位允许的工具。  
截图：`F04-readonly-denied-linux.png`、`F04-standard-denied-linux.png`、`F04-list-by-mode-linux.png`。

**F05 可以收缩**  
步骤：取消勾选这三件，或由嵌入方传入不含它们的 `toolScope`，再尝试调用。  
预期：面板不再显示，调用不可用。  
截图：`F05-unchecked-linux.png`、`F05-narrow-scope-linux.png`。

**F06 升级已有内置 Agent**  
步骤：在已有库（七个内置已存在，程序员已有 `script_run` 等，另有一个用户自建 Agent）上执行升级。  
预期：七个内置 Id 都补齐三件；程序员原有工具仍在；用户改过的提示词等不变；自建 Agent 工具列表不被改写。  
证据：升级前后的工具列表对比（截图或导出记录）`F06-upgrade-before-after-linux.png` / `.json`。

**F07 降级**  
步骤：MCP 中心未启用时，打开任一内置 Agent，使用这三件。  
预期：中文说明可理解，页面可继续操作，不报未知工具，不出现不可恢复空白。  
截图：`F07-mcp-disabled-linux.png`。

**F08 Linux 宿主**  
步骤：以上用例均在 Linux 宿主执行。  
预期：不依赖 `cmd.exe` 或 WMI 才能走出默认路径。证据纳入上述各图的环境说明（SHA、实例、操作系统）。

## 回归

顺手确认：权限三档其它规则未回退；`toolScope` 只能收缩；程序员原有 `script_run` 等工具在升级后仍可用。不要求重跑与本需求无关的已通过项。
