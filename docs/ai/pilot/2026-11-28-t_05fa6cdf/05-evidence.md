# 05 · 证据 — t_05fa6cdf：e2e 全量基线实测 + e2e 段 v1

## 证据头（DoD4）
- **as-of commit**: `4a16726d`（worktree t_05fa6cdf HEAD；基 `ba386cc3` == main，并入 0号卡 t_4a95ae8f 分支后零代码改动即起跑）
- **全量跑日期**: 2026-11-28（深档全量，8.9m，workers=4，retries=0，channel=chrome，list reporter）
- **生成命令**（逐字）:
  ```
  cd ForgeSelf.Web && env -u CI NO_PROXY='localhost,127.0.0.1,::1' no_proxy='localhost,127.0.0.1,::1' \
    TEMP='<worktree>/.temp/tmp' TMP='<同左>' pnpm exec playwright test --config=playwright.config.ts \
    --reporter=list --workers=4 --retries=0 --output=../.temp/e2e-empty-output \
    > ../.temp/e2e-full-20261128-1.log 2>&1
  ```
- **判据**: 重定向日志正文（L199 铁律，exit code 仅辅助）；日志 `.temp/e2e-full-20261128-1.log`（编号错误区 + summary 尾段）

## 1. 环境预检（DoD1）——三项全过才起跑
| # | 项 | 结果 | 证据 |
|---|---|---|---|
| ① | NO_PROXY | ✓ | 规则值 `localhost,127.0.0.1,::1` → curl rc=7 真绕行（现值含 `127.*` 时 curl 502 假红，已规避） |
| ② | TEMP 目录 | ✓ | 可写；`.temp/tmp` 重定向位就绪 |
| ③ | fresh worktree 缺件 | ✓ | SQLite 双 DLL 在位；15/15 插件 dist（探针 `dist/index.js`）；node22/pnpm10.13.1/pwsh7.7/dotnet-SDK11；7102/7002 空闲 |

## 2. 全量实测读数（DoD2）
**254 total / 144 passed / 93 failed / 5 skipped / 12 did not run / 8.9m**；无 worker 崩溃信号。
计数闭合：skipped 5（api-gateway mock-upstream 条件 3 + update-live-apply 破坏性守卫 1 + design-system-agent serial 链 1）+ did-not-run 12（serial 文件级 `mode:'serial'` 首测失败中止：sems 4 + im-gateway 5 + design-system-agent 3）。

## 3. 归属方法论（DoD3）
主证据 = **93 份 error-context.md 失败瞬间 aria 快照**（与 93 红 1:1，`--output` 落盘）+ 编号错误区错误签名（Expected/Received/Locator/call log）。工具链：`parse-attrib.py`（93 块全解析→JSON）→ spec 族定向查 → 快照裁决。

### 归属七类（A-G，62/5/5/9/5/2/5 = 93）
- **A = 62 陈旧断言/选择器漂移**：页面健康渲染或路由已迁移，断言仍指旧 DOM/旧路由。铁证示例：app 首页快照渲染 `heading "傍晚好，锻造师"` + 常用功能网格，而 spec 找 `.hero-title`/`.quick-grid`/`.todo-panel`；update-panel 实际标题已是「检查更新与发布通道」；chat-records 表格 4 行数据在表而断言定位器不匹配；ai-agent 页完整渲染但 `.agent` 类不存在（7 红全簇）；chat.spec 28 红全部 `fill 30s` 超时于 `.input-textarea`/`.send-button` 旧选择器（旧聊天视图已被新首页取代）。
- **B = 5 live 变体误入默认配置**：quick-links.spec 自述对接 51888 宿主、属 playwright.live.config.ts，却被默认配置捞起；且 `/quicklinks` 路由已迁移（menu-route 门禁④断言全表清零，spec:177）。
- **C = 5 插件清单拉取失败→插件路由未注册**：home/im-gateway/agent-hub 页面渲染 fallback「这个页面没有加载出来……清单拉取失败时（常见是本页还没有访问密钥）」；**同跑内 sems/ai-agent 插件页正常渲染** → 非全局缺件，属密钥时序竞态。
- **D = 9 真实 LLM 链路必败**：e2e 宿主仅 mock provider——`toolCalls=[]`、`traces=[]`、`stopReason=null`；LM Studio(1234) 在跑但未配置为宿主 provider。
- **E = 5 真实行为差异/时序敏感**：api-gateway 缺 `messages`/未知 provider 前缀期望 400 **实收 200**（×3）；github-binding 无 ClientId 期望 400 实收 200；file-tools 取消→部分结果状态机瞬态 `state` 3 vs 4（spec 注释自证为旧 bug 补的断言，属时序窗口）。
- **F = 2 SSE 流被当 JSON 解析**：日志 `SyntaxError: Unexpected token 'e', "event: mes"` ×2（#73 design-system-agent:102 list_tools、#74 design-system-guidelines:551 G7）——端点回 SSE 流，spec 按响应 JSON 解析。
- **G = 5 e2e 夹具/种子与后端校验不匹配**：宿主无 default provider 卡（3 红）；夹具建 provider 未带 ApiKey 被 400 拒（`ApiKey 不能为空`，校验串经 `fa8b6681` 考古为存量，非本次收紧）（2 红）。

### 环境红裁定
本轮**无环境红剔除项**：预检三项全过；LM Studio(1234) 与用户实例(51888) 存活经 netstat 实证——「外部服务缺席」剔除理由不成立，仅影响 D 簇归属措辞（宿主未配置该 provider，而非服务不存在）。

## 4. 基线落盘与机械验证（DoD3/4）
- **单一来源**：`scripts/test-baseline.txt` 46 行 → **162 行**：后端段 45 行（含头注与 38 FQN）**逐字节未动**；`# [e2e] v0 = Unknown` 行替换为 v1 段 117 行（头注 17 + 分组线 7 + 93 行；头注含重锚裁决注记——落 main 后是否需重锚 → 留 qa/合并时判定）。
- **段式**：与后端段一致（`#` 注释头 + 裸行）；行格式 `e2e/<spec>.ts:行:列 › 套件 › 用例`（= 日志 recap 逐字，行:列 = 测试声明位置）；归属按文件族映射在头注，逐红明细见 §6。
- **机械验证（qa 可复跑）**：日志编号错误区 93 条（剥尾部 `───` 装饰线与 `(时长)`）↔ 基线 e2e 行 93 条，**双向零差异（MATCH=93）**。
- **check-agents-md.sh 兼容性**：③ 段基线对表为 dotnet 日志→基线单向 `grep -F`，基线中 e2e 行不参与后端判责（无幽灵条目）；**playwright 方向对表接线未做**——属门禁脚本行为变更（公共契约），须 ADR + 独立卡，本卡不触碰脚本。

## 5. 与旧数字「e2e 82 failed」的差异裁决（DoD4）
旧数字（TODO/旧 AGENTS 条款，2026-09）：~102 passed / 82 failed，套件规模 ~184。彼时 v0=Unknown **无落盘名单，集合 diff 不可行** → 本次全量重立为 v1 起点。差异主因：① 套件增长 254（+70，新用例入红）；② UI 重构后断言未同步（A 簇 62）。93 中 B5 + G5 为配置/夹具缺口，非产品缺陷。**旧数字不再作判责依据（对表只认基线文件）**。

## 6. 逐红归属表（93）

| # | 用例 | 归属 | 错误签名（节选） |
|---|---|---|---|
| 1 | e2e/ai-agent.spec.ts › 页面加载：聊天主区与输入框可见 | A | Error: expect(locator).toBeVisible() failed |
| 2 | e2e/ai-agent.spec.ts › 输入消息后发送按钮可用 | A | Error: expect(locator).toBeVisible() failed |
| 3 | e2e/ai-agent.spec.ts › 发送消息：真实 POST /chat/message 请求发出 | A | Error: expect(locator).toBeVisible() failed |
| 4 | e2e/ai-provider-chat.spec.ts › 添加 AI 提供者：模型列表能看到提供者提供的模型（fetch-models 真实拉取） | G | Error: 创建测试 provider 失败: 400 {"success":false,"message":"ApiKey 不能为空"} |
| 5 | e2e/ai-provider-chat.spec.ts › 通过 API 服务展示的接口：用新加模型的 chatModelId 真实请求聊天并得到回复 | G | Error: 创建测试 provider 失败: 400 {"success":false,"message":"ApiKey 不能为空"} |
| 6 | e2e/ai-providers.spec.ts › 真实后端列表加载：默认 provider 卡片可见 | G | Error: expect(locator).toBeVisible() failed |
| 7 | e2e/ai-providers.spec.ts › T019: Provider 卡片展开/折叠展示模型列表 | G | Error: locator.click: Test timeout of 30000ms exceeded. |
| 8 | e2e/ai-providers.spec.ts › T021: 编辑 Provider 回填真实信息 | G | Error: locator.click: Test timeout of 30000ms exceeded. |
| 9 | e2e/api-gateway.spec.ts › POST /v1/chat/completions 缺 messages 返回 400 | E | Error: expect(received).toBe(expected) // Object.is equality |
| 10 | e2e/api-gateway.spec.ts › POST /v1/chat/completions 空 messages 数组返回 400 | E | Error: expect(received).toBe(expected) // Object.is equality |
| 11 | e2e/api-gateway.spec.ts › 未知 provider 前缀返回错误响应（provider 路由失败） | E | Error: expect(received).toBeGreaterThanOrEqual(expected) |
| 12 | e2e/app.spec.ts › Hero 区显示问候语与快速提问条 | A | Error: expect(locator).toContainText(expected) failed |
| 13 | e2e/app.spec.ts › 推荐动作点击后跳转到对应路由 | A | Error: expect(page).toHaveURL(expected) failed |
| 14 | e2e/app.spec.ts › 常用功能网格渲染核心入口 | A | Error: expect(locator).toBeVisible() failed |
| 15 | e2e/app.spec.ts › 核心看板渲染各 Widget | A | Error: expect(locator).toBeVisible() failed |
| 16 | e2e/app.spec.ts › 右侧待办面板渲染 | A | Error: expect(locator).toBeVisible() failed |
| 17 | e2e/app.spec.ts › 首页加载无 JS 运行时错误 | A | Error: expect(locator).toBeVisible() failed |
| 18 | e2e/chat-records.spec.ts › 记录表格渲染（有数据时含行，无数据时含空态） | A | Error: expect(received).toBeTruthy() |
| 19 | e2e/chat-records.spec.ts › 点击「查看详情」打开详情并渲染响应区 | A | Error: expect(locator).toBeVisible() failed |
| 20 | e2e/chat-records.spec.ts › 关闭按钮可收起详情面板 | A | Error: expect(locator).toBeVisible() failed |
| 21 | e2e/chat.spec.ts › should load the chat page | A | Error: expect(locator).toContainText(expected) failed |
| 22 | e2e/chat.spec.ts › should display connection status | A | Error: expect(locator).toBeVisible() failed |
| 23 | e2e/chat.spec.ts › should display empty state when no messages | A | Error: expect(locator).toBeVisible() failed |
| 24 | e2e/chat.spec.ts › should have message input visible | A | Error: expect(locator).toBeVisible() failed |
| 25 | e2e/chat.spec.ts › should have menu button for sidebar | A | Error: expect(locator).toBeVisible() failed |
| 26 | e2e/chat.spec.ts › should toggle sidebar when clicking menu button | A | Error: page.click: Test timeout of 30000ms exceeded. |
| 27 | e2e/chat.spec.ts › should close sidebar when clicking overlay | A | Error: page.click: Test timeout of 30000ms exceeded. |
| 28 | e2e/chat.spec.ts › should have new chat button in sidebar | A | Error: page.click: Test timeout of 30000ms exceeded. |
| 29 | e2e/chat.spec.ts › should display empty conversations message | A | Error: page.click: Test timeout of 30000ms exceeded. |
| 30 | e2e/chat.spec.ts › should have correct placeholder in textarea | A | Error: expect(locator).toHaveAttribute(expected) failed |
| 31 | e2e/chat.spec.ts › should have disabled send button when input is empty | A | Error: expect(locator).toBeDisabled() failed |
| 32 | e2e/chat.spec.ts › should enable send button when input has content | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 33 | e2e/chat.spec.ts › should clear input after clicking send button | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 34 | e2e/chat.spec.ts › should show user message after sending | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 35 | e2e/chat.spec.ts › should show loading indicator after sending | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 36 | e2e/chat.spec.ts › should show hint text when input is enabled | A | Error: expect(locator).toContainText(expected) failed |
| 37 | e2e/chat.spec.ts › should send message with Enter key | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 38 | e2e/chat.spec.ts › should not send message with Shift+Enter | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 39 | e2e/chat.spec.ts › should display user avatar correctly | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 40 | e2e/chat.spec.ts › should display role label correctly | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 41 | e2e/chat.spec.ts › should display timestamp on message | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 42 | e2e/chat.spec.ts › should handle multiple messages | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 43 | e2e/chat.spec.ts › should show assistant response placeholder | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 44 | e2e/chat.spec.ts › should disable input while loading | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 45 | e2e/chat.spec.ts › should handle whitespace-only input | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 46 | e2e/chat.spec.ts › should trim whitespace from input | A | Error: locator.fill: Test timeout of 30000ms exceeded. |
| 47 | e2e/chat.spec.ts › should have proper accessibility structure | A | Error: expect(locator).toBeVisible() failed |
| 48 | e2e/chat.spec.ts › should maintain input focus behavior | A | Error: locator.focus: Test timeout of 30000ms exceeded. |
| 49 | e2e/github-binding.spec.ts › 绑定入口点击：设备码申请因未配置 ClientId 而失败，错误文案透传给用户 | E | Error: expect(received).toBe(expected) // Object.is equality |
| 50 | e2e/plugin-remote-view.spec.ts › 远程插件界面渲染 + 资源 200 + 版本徽标 + 响应式可用 | A | Error: expect(locator).toBeVisible() failed |
| 51 | e2e/plugin-store.spec.ts › 插件卡片提供「打开页面」入口（直达插件自身页面） | A | Error: expect(locator).toBeVisible() failed |
| 52 | e2e/plugins/agent-hub/agent-hub.spec.ts › 远程插件界面渲染 + 入口 JS 200 + 核心接口可用 | C | Error: expect(locator).toBeVisible() failed |
| 53 | e2e/plugins/agent-hub/agent-hub.spec.ts › Session 页签主链路冒烟（会话独立页签 + API + 空态） | C | Error: expect(locator).toBeVisible() failed |
| 54 | e2e/plugins/agent-hub/agent-hub.spec.ts › Runtime 一键探测：点击后发起 probe，刷新不发起 probe（#78） | C | Error: expect(locator).toBeVisible() failed |
| 55 | e2e/plugins/ai-agent/agent-execute.spec.ts › 设定项目目录 → 建贪吃蛇任务 → agent 调 write_file → index.html 真实落盘且为可玩 | D | Error: agent 未调用任何工具，toolCalls=[]；最终内容="" |
| 56 | e2e/plugins/ai-agent/agent-execute.spec.ts › 方案A（031）：聊天落库后 history 含工具轨迹，刷新可复盘 | D | Error: agent 未调用工具，toolCalls=[]；content= |
| 57 | e2e/plugins/ai-agent/agent-loop-autonomous.spec.ts › maxTurns=1 → 传统单次问答：stopReason=completed，不自动续跑 | D | Error: maxTurns=1 结束原因应为 completed |
| 58 | e2e/plugins/ai-agent/agent-loop-autonomous.spec.ts › maxTurns=3 且首答只给文本 → 不熔断，自动续跑至 finish 或 max_turns | D | Error: 自治模式结束原因应 ∈ {finish, max_turns}，实际 null |
| 59 | e2e/plugins/ai-agent/agent-loop-autonomous.spec.ts › maxTurns=2 简单任务 → finish 主动收口，轮次不超过上限 | D | Error: 自治模式结束原因应 ∈ {finish, max_turns}，实际 null |
| 60 | e2e/plugins/ai-agent/agent-loop-autonomous.spec.ts › maxTurns=2 且任务明确无法完成 → 跑满上限，stopReason=max_turns 且如实回报轮次 | D | Error: 自治模式结束原因应 ∈ {finish, max_turns}，实际 null |
| 61 | e2e/plugins/ai-agent/ai-agent.spec.ts › 远程插件界面渲染 + 入口 JS 200 + 三栏 + 版本徽标 + 左上角诊断 | A | Error: expect(locator).toBeVisible() failed |
| 62 | e2e/plugins/ai-agent/ai-agent.spec.ts › 流式聊天端点返回结构化 SSE（前端已接通插件自带后端 /api/ai-agent/chat/stream） | A | Error: expect(locator).toBeVisible() failed |
| 63 | e2e/plugins/ai-agent/ai-agent.spec.ts › 聊天主链路冒烟（v1.8.0 agent-core 组件）：输入 → 发送 → 用户气泡 + 回复态 + 无致命报错 | A | Error: expect(locator).toBeVisible() failed |
| 64 | e2e/plugins/ai-agent/ai-agent.spec.ts › Agent 增删改闭环（建 → 编辑 → 删除，持久化 + 列表刷新回归） | A | Error: expect(locator).toBeVisible() failed |
| 65 | e2e/plugins/ai-agent/ai-agent.spec.ts › 执行模式开关（029）：创建 PlanDriven Agent → executionMode 持久化 plan（G | A | Error: expect(locator).toBeVisible() failed |
| 66 | e2e/plugins/ai-agent/ai-agent.spec.ts › 计划驱动执行（029）：PlanDriven Agent 发送 → runs SSE + 步骤进度卡 + 执行记录面 | A | Error: expect(locator).toBeVisible() failed |
| 67 | e2e/plugins/ai-agent/ai-agent.spec.ts › Agent 关联工作流区块渲染（编辑弹窗「关联工作流」多选 + 空态降级 + 无 5xx） | A | Error: expect(locator).toBeVisible() failed |
| 68 | e2e/plugins/ai-agent/session-management.spec.ts › 默认收起 → 展开 → 悬浮显归档图标 → 切换加载历史 → 归档后从列表消失且消息仍在 | A | Error: expect(locator).toBeVisible() failed |
| 69 | e2e/plugins/ai-agent/tool-gateway-031.spec.ts › 场景2：universal_tool 透传 calculate 算 1+2*3 → 结果含 7 | D | Error: 未找到 universal_tool 轨迹，traces=[] |
| 70 | e2e/plugins/ai-agent/tool-gateway-031.spec.ts › 场景3：universal_tool 透传 list_files 列项目目录 | D | Error: 未找到 universal_tool 轨迹，traces=[] |
| 71 | e2e/plugins/ai-agent/tool-gateway-031.spec.ts › 场景4：run_terminal_command 执行 git status → 白名单放行 + 真实输出 | D | Error: agent 未调用 run_terminal_command，toolCalls=[]；内容= |
| 72 | e2e/plugins/db-admin/db-admin.spec.ts › 建连→建表（批准）→schema→SELECT→INSERT（拒绝） | A | Error: expect(locator).toContainText(expected) failed |
| 73 | e2e/plugins/design-system/design-system-agent.spec.ts › MCP 网关 list_tools 枚举 8 个 design_* 工具 | F | Error Context: ..\.temp\e2e-empty-output\plugins-design-system-desi-baec8-list-tools-枚举-8- |
| 74 | e2e/plugins/design-system/design-system-guidelines.spec.ts › G7 外部 MCP 客户端这条链走得通：universal_tool 枚举到全部 design_*，并真调到 des | F | Error Context: ..\.temp\e2e-empty-output\plugins-design-system-desi-ab9c2-部-design-，并真调到-d |
| 75 | e2e/plugins/file-tools/file-tools.spec.ts › 二次确认两条路：取消 ⇒ 不发 cancel 请求；确认 ⇒ 任务转 Cancelled | E | Error: expect(received).toBe(expected) // Object.is equality |
| 76 | e2e/plugins/home/home.spec.ts › 重定向 /home，设计稿四区块渲染 + 导航桥 /todo + 截图无溢出 | C | Error: expect(locator).toBeVisible() failed |
| 77 | e2e/plugins/im-gateway/im-gateway.spec.ts › 远程插件界面渲染 + 入口 JS 200 + 配置/状态接口可用 + 表单可交互 | C | Error: expect(locator).toBeVisible() failed |
| 78 | e2e/plugins/quick-links/quick-links.spec.ts › 桌面端侧栏与分类筛选可用（回归 #2） | B | Error: expect(locator).toBeVisible() failed |
| 79 | e2e/plugins/quick-links/quick-links.spec.ts › 搜索无描述链接不崩溃（回归 #1） | B | Error: expect(locator).toBeVisible() failed |
| 80 | e2e/plugins/quick-links/quick-links.spec.ts › 添加 / 编辑 / 删除 CRUD 走查 + 截图读图 | B | Error: expect(locator).toBeVisible() failed |
| 81 | e2e/plugins/quick-links/quick-links.spec.ts › 新增链接时可在弹窗内动态新增分类（回归 #3） | B | Error: expect(locator).toBeVisible() failed |
| 82 | e2e/plugins/quick-links/quick-links.spec.ts › 删除分类确认框级联提示其下链接数量（回归 #4） | B | Error: expect(locator).toBeVisible() failed |
| 83 | e2e/plugins/sems/sems.spec.ts › 远程插件界面渲染 + 入口 JS 200 + 标题 + 版本徽标 + 自洽入口 + 无致命报错 | A | Error: expect(locator).toBeVisible() failed |
| 84 | e2e/prompts-skills.spec.ts › 切换提示词：点击列表项后编辑器标题随之更新 | A | Error: expect(received).toBeGreaterThan(expected) |
| 85 | e2e/todo.spec.ts › H1: 首页展示最近待处理待办，不展示已完成项 | A | Error: expect(locator).toBeVisible() failed |
| 86 | e2e/todo.spec.ts › H2: 点击「新建待办」打开快捷添加对话框并创建 | A | Error: expect(locator).toBeVisible() failed |
| 87 | e2e/todo.spec.ts › H3: 点击「查看全部」跳转到 /todo | A | Error: expect(locator).toBeVisible() failed |
| 88 | e2e/todo.spec.ts › H4: 勾选首页待办 → 调用 complete 接口并消失 | A | Error: 面板没有这条待办；浏览器实际响应：（无 todos 请求；首页共发了 8 个 /api/ 请求） |
| 89 | e2e/todo.spec.ts › H5: 首页截图与控制台无报错 | A | Error: expect(locator).toBeVisible() failed |
| 90 | e2e/token-init.spec.ts › 注入真实 token 后 status 返回 200，页面正常展示 API 服务地址 | A | Error: expect(locator).toBeVisible() failed |
| 91 | e2e/update-panel.spec.ts › 面板渲染：当前版本与检查按钮可见 | A | Error: expect(locator).toBeVisible() failed |
| 92 | e2e/update-panel.spec.ts › status 接口回填当前版本号 | A | Error: expect(locator).toBeVisible() failed |
| 93 | e2e/update-panel.spec.ts › 点击检查更新：出现结果提示且页面不崩溃 | A | Error: expect(locator).toBeVisible() failed |

## 7. 遗留与建议（不阻塞本卡，建议后续卡）
1. **e2e 对表机械接线**（check-agents-md.sh 或独立 playwright 段门禁；公共契约 → ADR）
2. A 簇 62 红断言修复（chat/app/todo/update-panel/ai-agent 选择器与路由迁移对齐；chat-records 定位器）
3. C 簇插件清单拉取竞态修复（密钥注入时序）
4. F 簇 SSE 解析修复（2 处 response.json() → SSE 解析）
5. G 簇夹具补 ApiKey / default provider 种子
6. E 簇 400→200 行为复核（后端校验回归 or spec 适配，与后端基线 `PlanWorkflow_EmptyRequest_ShouldReturnBadRequest` 同族排查）
7. quick-links live 变体从默认配置摘除（或加 `test.skip` 环境守卫）

## 8. 证据文件索引
- 日志：`.temp/e2e-full-20261128-1.log`（编号错误区 + summary 尾段）
- 结构化归因：`.temp/e2e-reds-attrib.json`（93 块）；原始 recap `.temp/e2e-reds-raw.txt` / skipped `.temp/e2e-skipped-raw.txt`
- 快照：`.temp/e2e-empty-output/`（93 失败目录 × error-context.md，1:1）
- 对账脚本：`.temp/build-baseline-e2e-v3.py`（生成+归类）、`.temp/verify-final2.py`（双向零差异）
- 段文本：`.temp/e2e-baseline-section.txt`（= 基线文件 e2e 段逐字）


## 9. 证据来源等级（Verified 标定）与 AC 映射

| AC | 证据 | 来源等级 |
|----|------|---------|
| AC1 预检三项 | 05 §1 表：探针命令 + 实测读数（rc=7 / TEMP 可写 / 15/15 dist） | Verified |
| AC2 深档全量 | 05 §2：日志正文读数 254/144/93/5/12（`.temp/e2e-full-20261128-1.log`） | Verified |
| AC3 基线追加 | 05 §4：文件手术 46→162 行，后端段逐字节未动；93/93 归属（§6 表 + 快照 1:1） | Verified |
| AC4 证据头+裁决 | 基线 v1 头注 + 05 证据头 + §5 差异裁决 | Verified |
| AC5 对账零差异 | verify-final2.py：日志 recap ↔ 基线双向 MATCH=93 | Verified（数据面）；机械接线=Pending（后续 ADR 卡） |

环境红裁定（零剔除项）与 serial 传导（did-not-run 不入基线）同为 Verified 级事实，见 §2/§3。
