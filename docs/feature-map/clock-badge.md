# 时钟徽标

## 功能是什么

查看时钟徽标这一演示页。

## 如何进入

侧栏菜单「时钟徽标」，路由是 /clock-badge。

## 如何使用

页面标题是「时钟徽标」。时间尚未返回时显示加载骨架屏 `cb-skel`，返回后在 `cb-clock__time` 显示时间文本。

（2026-12-08 组件统一到 Element Plus 后，加载态从文字提示改成骨架屏，本页随之对齐。）

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/ClockBadge/plugin.json
- Plugins/ClockBadge/web/src/ClockBadgeView.vue

- `时钟徽标`
- `/clock-badge`
- `cb-skel`
- `cb-clock__time`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

当前没有该插件的冒烟规格。改界面时补规格，不要写一份未运行的通过记录。
