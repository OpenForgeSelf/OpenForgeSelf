# 智能终端

## 功能是什么

在需要确认的终端会话里执行命令。

## 如何进入

侧栏菜单「智能终端」，路由是 /smart-terminal。

## 如何使用

页面标题是「智能终端」。用「新建会话」打开会话，写完后点「发送」。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/SmartTerminal/plugin.json
- Plugins/SmartTerminal/web/src/SmartTerminalView.vue

- `智能终端`
- `/smart-terminal`
- `新建会话`
- `发送`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/smart-terminal 下已有的冒烟规格。
