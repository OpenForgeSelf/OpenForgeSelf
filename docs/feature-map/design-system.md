# 设计系统

## 功能是什么

查看和维护设计规范、令牌与相关资产。

## 如何进入

侧栏菜单「设计系统」，路由是 /design-system。

## 如何使用

打开「工作台」页签，用「创建项目」建立项目。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/DesignSystem/plugin.json
- ForgeSelf.Web/e2e/plugins/design-system/design-system.spec.ts

- `设计系统`
- `/design-system`
- `工作台`
- `创建项目`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/design-system 下已有的冒烟规格。
