# 软件工程管理

## 功能是什么

按软件工程流程查看和推进工作项。

## 如何进入

侧栏菜单「软件工程管理」，路由是 /sems。

## 如何使用

打开后看到标题「项目工作台」。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/Sems/plugin.json
- Plugins/Sems/web/src/workbench/WorkbenchView.vue
- ForgeSelf.Web/e2e/plugins/sems/sems.spec.ts

- `软件工程管理`
- `/sems`
- `项目工作台`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/sems 下已有的冒烟规格。
