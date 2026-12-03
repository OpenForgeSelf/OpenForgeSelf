# Agent 中枢

## 功能是什么

查看本机 OAR Agent 的安装状态与模型，登记名称和策略，委派任务，并在任务台或会话中阅读结果。

## 如何进入

侧栏菜单「Agent 中枢」，路由是 /agent-hub。默认打开「本机 Agent」页签。

## 如何使用

1. 点「一键探测」复查本机安装状态；会话页的「刷新」只重拉列表。
2. 已安装卡点「模型」，等名单加载后点一条模型；未安装卡点「安装」查看计划或手动安装说明。
3. 点「发起委派」，选择已安装 Runtime、填写提示词并提交；新会话使用刚选的模型。
4. 在「任务台」阅读可读回复，在「会话」查看 Records 或继续发送；当前 OAR 续接会新建 Worker 回合，不声称恢复原 Worker 会话。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/AgentHub/plugin.json
- Plugins/AgentHub/web/src/AgentHubView.vue
- ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts

- `Agent 中枢`
- `/agent-hub`
- `本机 Agent`
- `一键探测`
- `模型`
- `安装`
- `发起委派`
- `任务台`
- `会话`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/agent-hub 下已有的冒烟规格。
