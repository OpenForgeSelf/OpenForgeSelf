# 成本观测

## 功能是什么

查看模型调用的成本、预算和调用链路。

## 如何进入

侧栏菜单「成本观测」，路由是 /cost-scope。

## 如何使用

页面标题是「成本观测」。在链路页用「查询」读取记录。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/CostScope/plugin.json
- Plugins/CostScope/web/src/CostScopeView.vue
- Plugins/CostScope/web/src/components/TracePanel.vue

- `成本观测`
- `/cost-scope`
- `查询`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

当前没有该插件的冒烟规格。改界面时补规格，不要写一份未运行的通过记录。
