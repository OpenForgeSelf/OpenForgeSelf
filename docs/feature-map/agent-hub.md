# Agent 中枢

## 功能是什么

查看已登记的外部智能体，探测本机环境，并把任务委派出去。

## 如何进入

侧栏菜单「Agent 中枢」，路由是 /agent-hub。

## 如何使用

页面提供「一键探测」，用来检查本机 agent 环境。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/AgentHub/plugin.json
- ForgeSelf.Web/e2e/plugins/agent-hub/agent-hub.spec.ts

- `Agent 中枢`
- `/agent-hub`
- `一键探测`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/agent-hub 下已有的冒烟规格。
