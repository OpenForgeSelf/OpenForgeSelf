---
id: PC-053
title: 测试含「不抛即过」隐式断言，机械守卫判为空断言
tags: [xunit, implicit-assertion, does-not-throw, check-gate]
invariant: 每个 [Fact]/[Theory] 测试必须含显式断言 token（Assert.* / Record.Exception 等）；「不抛即过」语义合法但机械不可判定——守卫无法区分有意的不抛测试与忘记写断言的空测试，一律按空断言论处
status: guarded
first_seen: 2026-11-28
recurrences: [2026-11-28-configunifier-implicit-assertion]
cases: [2026-11-28-configunifier-implicit-assertion]
allowlist: []
signature:
  - {id: S1, kind: test, path: "scripts/check-agents-md.sh"}
guards:
  - {level: G1, path: "scripts/check-agents-md.sh", status: active}
lens:
  - 测试「通过」是否真的验证了某个行为（断言可判定性）？
  - does-not-throw 类测试是否用 Record.Exception + Assert.Null 显式表达？
---

# PC-053 — 隐式断言测试（机械守卫不可判定）

## 不变量

每个 xUnit `[Fact]`/`[Theory]` 测试方法必须含显式断言 token（`Assert.*` 等）；禁止依赖「不抛即过」的隐式断言——测试是否验证了行为，必须可被机械判定。

## 特征签名

- 测试方法体内无 `Assert` / `Record.Exception` / `Verify` 等断言 token；
- 测试名义上是 does-not-throw 类（方法名含 `DoesNotThrow` / 注释写「不抛」）；
- 被守卫列出时测试作者往往认为「语义上没问题」——问题不在语义，在**机械不可判定**。

## canonical fix

xUnit 官方 `Record.Exception` 模式（语义与隐式「不抛」完全等价）：

```csharp
var exception = Record.Exception(() => Act());
Assert.Null(exception);
```

## 守卫

`scripts/check-agents-md.sh` ② 段（ADR-0001）：全仓扫描测试工程的 `[Fact]`/`[Theory]` 文件断言 token，空断言文件逐个列出 + exit 1；挂接到 pre-commit/CI 语义（qa 纪律 #1「禁止永远通过的空测试」的机械执行）。

## 首见

0号卡 t_4a95ae8f（2026-11-28）：`ForgeSelf.Api.Tests/Unit/ConfigUnifierTests.cs`（B9-5 门禁「配置目录不可写/不可建时降级 + 告警不炸启动」）用隐式「不抛」断言；check ② 段上线首跑全仓扫查仅此 1 例（变异探针除外），同日以 Record.Exception 模式显式化修复。case：`cases/2026-11-28-configunifier-implicit-assertion.md`。

## 案例

| 日期 | case | 处置 |
| --- | --- | --- |
| 2026-11-28 | [2026-11-28-configunifier-implicit-assertion](../cases/2026-11-28-configunifier-implicit-assertion.md) | Record.Exception + Assert.Null 显式化（同卡修复，语义等价）；守卫 = check ② 段 active |
