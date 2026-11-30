# IM 网关

## 功能是什么

查看即时消息入口，以及由消息派发出去的任务。

## 如何进入

侧栏菜单「IM 网关」，路由是 /im-gateway。

## 如何使用

页面标题是「IM 网关」。任务相关设置在「任务网关」。通道表单里有「默认 Agent」。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/ImGateway/plugin.json
- Plugins/ImGateway/web/src/ImGatewayView.vue

- `IM 网关`
- `/im-gateway`
- `任务网关`
- `默认 Agent`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/im-gateway 下已有的冒烟规格。
