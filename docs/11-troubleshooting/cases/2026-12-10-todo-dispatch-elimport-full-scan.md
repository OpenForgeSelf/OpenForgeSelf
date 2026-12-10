---
id: 2026-12-10-todo-dispatch-elimport-full-scan
title: 049 待办深链批：el-button 漏 import 二次翻车与守卫全量扩面
pc: PC-045
severity: P2
evidence: Verified
---
# Case：2026-12-10 el-button 漏 import 二次翻车（PC-045 复发）

## 1 现象

049 待办深链批 e2e：todo-tracker 视图切换按钮、agent-hub 操作按钮、ai-agent 经典视图按钮渲染成未知自定义元素——无 button ARIA 角色、无样式，vitest/lint 全绿，仅 e2e（真实渲染）暴露。距上次同类修复（2026-11-23 ElDialog×4）不足一个月，同类两犯。

## 2 复现红灯

e2e `getByRole('button')` 扑空 / 断言按钮不可见；扫 dist 发现运行时 `resolveComponent("el-button")`（先找 `resolveComponent as X` 再搜 `X("el-…")` 的 alias 扫描法）。既有 S1 守卫只锁 el-dialog，ElButton/ElSelect/ElOption 全部漏网。

## 3 根因（5 Whys + 第 6 问）

1. 按钮/选择器渲染失败 → SFC 模板用 `<el-button>` 未显式 import。
2. → 合并 8a626cb6 时三处视图同时改按钮为 `<el-button>`，均漏 import。
3. → 宿主语境规范（unplugin 自动导入禁显式 import）再次被平移进插件语境；且**旧 dist 掩盖**（合并前产物正常，版本 bump 重建后缺陷才暴露）。
4. → 守卫 S1 只锁 el-dialog（2026-11-23 迁移批范围），未随「同类两犯」扩面——增量纳入策略留了敞口。
5. 不变量（PC-045）：插件 SFC 用任何 EP 组件必显式 import，与组件名气无关。
- 第 6 问：为什么连犯？——守卫范围与不变量范围不一致：不变量是「全量 el-*」，守卫只查「el-dialog」。**守卫范围必须等于不变量范围**，增量纳入 = 留敞口。

## 4 处置

- 修三处漏 import + 三插件 version bump（1.2.4/1.0.15/1.4.4）重建 dist。
- 守卫 S1 扩面：全量 el-* 扫描（EP 导出名运行时抓取）+ 检测函数抽纯函数 + **反模式单测**（检测器自身缺陷首版即被拦：kebab→Pascal 转换漏 El 前缀致全量假阴性）。
- 全仓扫描确认修复后无存量漏网。

## 5 教训

1. 守卫范围 ≠ 不变量范围 = 必然复发；扩面时机不是「下次翻车后」而是「写守卫时」。
2. dist 产物是最终真相：源码级扫查（S1）+ 产物级 alias 扫描双保险；e2e 是第三道网（真实渲染）。
3. 检测器也要有反模式验收——否则检测器自身假阴性比没有守卫更危险（虚假绿灯）。
