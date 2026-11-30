# 数据库管理

## 功能是什么

连接数据库，浏览库表并执行查询。

## 如何进入

侧栏菜单「数据库管理」，路由是 /db-admin。

## 如何使用

页面标题是「数据库管理」。用「新建连接」添加数据库，用「筛选连接、库或表」缩小列表。

快捷键是 Ctrl+Enter。

## 选择器

selector-sources:
- Plugins/DbAdmin/plugin.json
- Plugins/DbAdmin/web/src/DbAdminView.vue

- `数据库管理`
- `/db-admin`
- `新建连接`
- `筛选连接、库或表`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/db-admin 下已有的冒烟规格。
