# 文件工具

## 功能是什么

扫描目录、查看体积排行，并保存目录快照。

## 如何进入

侧栏菜单「文件工具」，路由是 /file-tools。

## 如何使用

打开「目录排行」页签后，用「扫描」统计目录，用「钻取」进入下一层。

出处文件没有快捷键。

## 选择器

selector-sources:
- Plugins/FileTools/plugin.json
- ForgeSelf.Web/e2e/plugins/file-tools/file-tools.spec.ts

- `文件工具`
- `/file-tools`
- `目录排行`
- `扫描`
- `钻取`

## 前置条件

开发栈用仓库根的 pnpm dev 启动。页面地址以当时的运行状态为准。自动校验要先注入 API 令牌。真实 OAuth 会跳到系统浏览器，不能算自动路径。进入功能前侧栏应可见，且没有未关闭的确认框。流式输出用结束状态轮询，不用固定长等待当作完成。

## 校验

改动后运行 ForgeSelf.Web/e2e/plugins/file-tools 下已有的冒烟规格。
