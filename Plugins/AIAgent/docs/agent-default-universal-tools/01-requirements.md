# 智能体默认挂载 MCP 中心万能工具

- 版本：v1.0.0
- 日期：2026-12-07（Asia/Shanghai）
- 对照基线：`origin/main` [`e97c2b36`](https://github.com/OpenForgeSelf/OpenForgeSelf/commit/e97c2b360632b27058cd735fb3e4068f120998e5)
- 对照文档：`docs/02-features/021-ai-agent.md`（工具清单与万能工具说明）、`docs/02-features/034-mcp-center.md`、`docs/02-features/041-ai-agent-composer-context-bar.md`（权限三档）。上述文档作对照，本目录是本轮唯一有效需求。
- 状态：产品已拍板。测试按本文与测试计划编写并复验；前后端按本文核对并改实现。门禁锁定前不得宣布完成，也不得自行合入 main。

## 1. 要解决的问题

当前智能体默认看不见 MCP 中心的万能工具。未传 `toolScope` 时，会话默认只挂本插件、记忆、设计系统、智能终端，以及 `ai-agent` 的 `list_files` / `write_file`。七个内置 Agent（协调者、研究员、写作者、程序员、分析师、评论家、通用助手）的默认工具里也没有 `universal_tool`。聊天页演示白名单同样只有文件两件套。

结果是：程序员、通用助手等 Agent 不能按名发现并调用宿主或其他已连接工具，除非用户手工改工具范围或把权限开到「完全访问」。这和万能工具的设计目标相反——它本来就是为了只挂少量定义、再按名转发，避免把全部工具塞进模型上下文。

## 2. 产品决定

1. **「MCP 中心的万能工具」指这三件**，作为一个默认能力包一起挂上，缺一不可：
   - `universal_tool`：按名转发到宿主或已连接的外部工具（`mcp.<服务器id>.<工具名>`）
   - `list_tools`：列举当前允许使用的工具
   - `search_tools`：按关键词检索工具全名
2. **不把 MCP 中心整插件默认挂上。** `run_terminal_command` 是高风险命令执行，不是万能工具，不得因本需求变成所有 Agent 的默认工具。`get_current_time`、`calculate` 不强制默认挂载，需要时经 `universal_tool` 按名调用即可。不挂 MCP 服务器管理类能力。
3. **范围是「所有 Agent」**：七个内置 Agent，以及新建的自定义 Agent，默认都带上这三件。用户仍可在工具勾选里去掉它们（只能收缩，不能靠本需求绕过白名单再放宽）。
4. **已有数据要补，但不能覆盖用户选择**：
   - 内置 Agent 按固定 Id 识别：`agent.coordinator`、`agent.researcher`、`agent.writer`、`agent.programmer`、`agent.analyst`、`agent.critic`、`agent.generalist`。已安装环境升级后，只给这七个 Id **追加**缺失的三件，已有工具（例如程序员现有的 `script_run` 等）和用户改过的提示词、人格等一律不动。
   - 用户自己建的 Agent：已有记录不改工具列表；之后新建的才带默认三件。
5. **会话默认范围必须同步改。** 只改 Agent 定义、不改 `AgentDefaultToolScope` 和聊天页默认 `toolScope`，运行时仍然看不到。未传 `toolScope` / 未传 `EnabledToolNames` 时，默认可见集合必须包含这三件。`toolScope` 仍然只能收缩。
6. **万能工具不扩权。** 它是网关，不是提权。当前权限档位或会话白名单不允许的目标工具，经 `universal_tool` 转发也必须拒绝，且零副作用。因此：
   - `list_tools`、`search_tools` 在只读、标准、完全访问三档都可见，结果只列出当前档位允许的工具。
   - `universal_tool` 三档都可挂载；只读档只能转发只读档允许的目标，标准档不能转发「完全访问才放开」的目标（例如 `run_terminal_command`、破坏性删除），完全访问档可转发当前会话未禁止的目标。
   - 现有把 `universal_tool` 整项划进「仅完全访问」的做法必须改掉，否则默认挂上在标准档等于没挂。
7. MCP 中心未启用或网关不可用时，调用这三件须给出可理解的中文说明，不得把页面打成空白，也不得误报成「未知工具」。
8. 对外工具契约、MCP 网关对外只暴露一个 `universal_tool` 的既有约定，本轮不改。

## 3. 验收标准

**F01 默认可见**  
未传 `toolScope`、也未手工勾选工具时，七个内置 Agent 以及新建自定义 Agent 的会话里，模型侧和工具面板都能看到 `universal_tool`、`list_tools`、`search_tools`。

**F02 能力包完整**  
能先 `search_tools` 或 `list_tools` 得到全名，再按全名经 `universal_tool` 调通一个当前档位允许的宿主工具。已连接外部 MCP 时，同样可用 `mcp.<服务器id>.<工具名>` 调通。

**F03 不误挂命令执行**  
默认集合里没有 `run_terminal_command`。标准档下，即使用 `universal_tool` 指定该名称，也必须拒绝且不启动进程。

**F04 不扩权**  
只读档经 `universal_tool` 调用写文件或执行命令，必须拒绝且无副作用。标准档不能经它调用仅完全访问才允许的工具。`list_tools` / `search_tools` 在对应档位下不列出当前不允许的工具。

**F05 可以收缩**  
用户取消勾选这三件，或嵌入方传入更窄的 `toolScope` 后，它们不再出现，也不能再被调用。

**F06 升级已有内置 Agent**  
对已有数据库做一次升级后，七个内置 Id 都补齐这三件；程序员原有的 `script_run`、`workflow_list`、`aiagent_plan_workflow` 仍在；用户改过的提示词等字段不变。用户自建 Agent 的工具列表不被改写。

**F07 降级**  
MCP 中心未启用时，使用这三件会得到中文说明，页面可继续操作，不报成未知工具，也不出现不可恢复空白。

**F08 Linux 宿主**  
上述路径在 Linux 宿主上可复验，不得只依赖 Windows 专用实现。

## 4. 影响范围

- **后端**：`AgentDefaultToolScope`（按工具名加入三件，不要整插件纳入 `mcp-center`）；内置 Agent 定义与已有库的追加升级；未传白名单时的默认可见集合；`universal_tool` 转发时按当前档位/白名单校验目标工具；`list_tools` / `search_tools` 的列举范围与档位对齐。涉及 `Plugins/AIAgent`，必要时改 `Plugins/McpCenter` 的转发校验。
- **前端**：聊天页默认 `PAGE_TOOL_SCOPE` / 默认工具勾选；权限三档里 `universal_tool` 不再整项锁在「完全访问」；Agent 管理里新建 Agent 的默认工具；内置 Agent 展示与保存不得把升级补上的三件写丢。
- **测试**：按本文第 3 节编写或修订用例，在 Linux 宿主为 F01–F08 留下截图或接口记录。权限与「不扩权」必须实测，不能只看默认列表里有没有名字。
- **不改**：对外 MCP 网关契约；内置插件的 `ProjectReference`；用户自建 Agent 的已有工具列表；把 `run_terminal_command` 做成全员默认。

## 5. 非目标

不重做聊天页，不重开智能终端或其它插件的默认工具策略，不把全部宿主工具直接挂进模型上下文，不在本轮做 MCP 服务器的自动连接。
