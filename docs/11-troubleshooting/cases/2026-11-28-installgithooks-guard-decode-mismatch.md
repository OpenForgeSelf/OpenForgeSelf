---
id: 2026-11-28-installgithooks-guard-decode-mismatch
title: InstallGitHooksGuardTests 捕获 pwsh 输出按宿主码页解码，撞上脚本 UTF-8 强设（PC-011 测试面新实例）
pc: PC-011
severity: P2
evidence: Verified
---

# Case：2026-11-28 InstallGitHooksGuardTests 解码失配（PC-011 测试面新实例）

> Case 只讲「这一次发生了什么」；规则/修法/扫描方法一律引用 PC-011，不复述。

## 1 现象

0号卡 t_4a95ae8f 的 check-agents-md.sh ③ 段预演（AGENTS_MD=draft 副本）全量 `dotnet test` 中，`InstallGitHooksGuardTests.InstallGitHooks_OnWindows_InstallsBothHooksWithoutUnixFileModeThrow` 红：`Contain("已安装 commit-msg")` 失败，错误消息里 expected 中文串呈现为 `宸插畨瑁?` 型乱码（UTF-8 字节被 GBK 解码的特征形态）。单独复跑（无并行）**同样红**——确定性红，非并行污染 flaky（同轮 ForgeConfigTests 一例单独复跑即绿，属并行 flaky）。而 2026-11-27 基线与 2026-11-28 复跑中本测试均绿——红在 11-28 当天工作树内新出现。

## 2 复现红灯

`dotnet test ForgeSelf.Api.Tests --filter "FullyQualifiedName~InstallGitHooksGuardTests"` → rc=1（修复前，逐次稳定）；修复后 rc=0（1/1 绿）。

## 3 根因

`RunInstall` 用 `ReadToEndAsync()`（StreamReader 按宿主码页 GBK 解码）捕获 `scripts/install-git-hooks.ps1` 输出，而该脚本 L16 `try { [Console]::OutputEncoding = UTF8 }` 成功时按 UTF-8 字节写出中文——读端按 GBK 解 UTF-8 字节流 → 乱码 → 中文子串断言失败。PC-011 不变量原文命中形态：**「不设置（.NET 默认跟随宿主码页）」+ 子进程协议性 UTF-8 = 必坏一侧**。本例特殊点：缺陷在**测试工程**（PC-011 守卫 G2/G3 均豁免测试目录），无既有守卫覆盖；且「11-27 绿 / 11-28 红」的时变来自捕获环境句柄结构差异（交互 pty 后台 vs 嵌套脚本管道）改变脚本 L16 try 的成败，解码端无裁决能力即随环境翻转。

## 4 处置

`RunInstall` 弃 `ReadToEndAsync`，照 PC-011 唯一裁决范式重写：`Task.Run(() => ProcessOutputText.Capture(process.StandardOutput/StandardError.BaseStream))` + `ProcessOutputText.Decode(...).Text`（真源裁决，任何码页组合下同判）。修复后定向 rc=0（1/1 绿）。守卫面评估：测试目录不在 G2/G3 扫描根内，本例属守卫豁免面的已知局限（PC-011 §测试面豁免决策不变——测试起桩非 shipped 缺陷面）；同类暴露面（CommitHygieneGuardTests / EngineeringRulesGuardTests / PilotWritebackGuardTests 等 9 处测试侧 `RedirectStandardOutput` 未走真源）当前全绿（其脚本未设 UTF-8 输出），已记 TODO 防雷注记不随本卡修（无红灯不修绿，修了也无法验证）。
