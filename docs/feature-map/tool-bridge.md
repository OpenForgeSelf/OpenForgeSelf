# 工具桥

## 功能是什么

把粘贴进来的工具调用解析后，在沙箱里执行。

## 如何进入

侧栏菜单「工具桥」，路由是 /tool-bridge。

## 如何使用

页面标题是「工具桥」。提示出现时点「知道了」。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/ToolBridge/plugin.json
- Plugins/ToolBridge/web/src/ToolBridgeView.vue
- ForgeSelf.Web/e2e/plugins/tool-bridge/tool-bridge.spec.ts

- `工具桥`
- `/tool-bridge`
- `知道了`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/tool-bridge 下已有的冒烟规格。
