# Mini-Task：发布链子脚本成败判据修复（$LASTEXITCODE → $?）

- **卡**：无看板卡；源自 12-01 R1 打包失败诊断，用户 2026-12-02 指令「提交打包脚本修改」
- **授权**：用户 2026-12-02「1、提交打包脚本修改」（修复本身 12-01 已完成并实测，本卡收口提交）
- **Interaction Design**：无界面交互（纯发布脚本工程：release-local.ps1 六处子脚本成败判据，不涉 UI）

## 背景与缺口
【缺陷】release-local.ps1 六处子脚本调用点用 `$LASTEXITCODE` 判成败。该变量由**原生命令惰性创建**——
build-frontend.ps1 全 [skip]（纯 PowerShell 早退、本轮无原生命令）时从未被创建，StrictMode
（release-lib.ps1 设 Latest）下引用即抛「无法处理参数 '$LASTEXITCODE'，因为未设置该变量」。
12-01 R1 打包实证：EXIT=1、artifacts 无本轮 zip，发布被迫用 wrapper 预置变量绕过（止血未治本）。
附带隐患：子脚本 throw 不更新 `$LASTEXITCODE`，陈旧值可能假绿放行半成品。

## 现状衔接（开工前必读执行记录）
12-01 已按 plugin-publish-verify 技能出包 R2-R4（wrapper 绕过，包已验证）；12-02 早 R5 用用户原样
命令（修复后）端到端复验通过。本卡只收口脚本修复本身；wrapper（.temp/run-release-wrapper.ps1）
已无用，不随本卡提交。

## 改动
- scripts/release/release-local.ps1：六处子脚本成败判据 `$LASTEXITCODE` → `if (-not $?)`，
  逐处附说明注释（`$?` 恒已定义，覆盖 exit N≠0 / 子脚本 throw / 原生命令非零退出三类失败）。
- 六个子脚本（build-frontend / publish-host / publish-bootstrapper / package-release /
  make-release-notes / 签名段）一律未动；参数与行为面不变。

## 验收对照
- AC1 全 [skip] + StrictMode 路径下裸跑不再抛「无法处理参数 '$LASTEXITCODE'」 → 见 05（门禁 CHILD-OK）
- AC2 用户原样命令端到端出包成功（-Sign 签名 ok、UpdateDir SHA256 复核 PASS） → 见 05（R5 实测）
- AC3 子脚本失败时发布链立即失败，不因陈旧 $LASTEXITCODE 假绿放行 → 代码层语义覆盖（`$?` 三类失败
  全捕获）；未构造失败注入实测，属代码层验证，见 05 明示
