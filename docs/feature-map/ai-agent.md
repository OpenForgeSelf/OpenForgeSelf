# 智能体

## 功能是什么

和本机智能体对话、管理会话，并把要做的事发给它。

## 如何进入

侧栏菜单「智能体」，路由是 /ai-agent。

## 如何使用

用「新会话」开始一次对话，写完后用「发送」。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/AIAgent/plugin.json
- Plugins/AIAgent/web/src/components/SessionPanel.vue
- Plugins/AIAgent/web/src/assistant/AgentComposer.vue

- `智能体`
- `/ai-agent`
- `新会话`
- `发送`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/ai-agent 下已有的冒烟规格。
