# 记忆

## 功能是什么

查看长期事实与工作脉络（内置第二大脑）：事实 CRUD、脉络开/片段/收束。

## 如何进入

侧栏菜单「记忆」，路由是 /memory。

## 如何使用

从侧栏打开「记忆」。主包 `ForgeSelf.Web/src/views/MemoryView.vue`：页签「长期事实」「工作脉络」并列；脉络支持打开、追加片段、收束并沉淀为事实。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/MemorySystem/plugin.json
- ForgeSelf.Web/src/views/MemoryView.vue

- `记忆`
- `/memory`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

阶段 0 脉络页签暂无 Playwright 冒烟；改 `MemoryView` / `MemoryThreadsPanel` 时应补 e2e 并更新本页步骤。需求与 REST 见 [`02-features/014-second-brain-handoff.md`](../02-features/014-second-brain-handoff.md)。
