# MCP 中心

## 功能是什么

管理已连接的 MCP 服务及其工具。

## 如何进入

侧栏菜单「MCP 中心」，路由是 /mcp-center。

## 如何使用

打开后看到标题「MCP 中心」。默认在「网关配置」页签，用「新增服务器」登记外部服务。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/McpCenter/plugin.json
- ForgeSelf.Web/e2e/plugins/mcp-center/mcp-center.spec.ts

- `MCP 中心`
- `/mcp-center`
- `网关配置`
- `新增服务器`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/mcp-center 下已有的冒烟规格。
