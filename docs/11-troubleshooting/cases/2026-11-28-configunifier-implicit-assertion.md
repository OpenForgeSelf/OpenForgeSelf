---
id: 2026-11-28-configunifier-implicit-assertion
title: ConfigUnifierTests 隐式断言被 check 门禁判空断言
pc: PC-053
severity: P2
evidence: Verified
---

# 2026-11-28 — ConfigUnifierTests 隐式断言（check 门禁上线首跑发现）

## 现象

0号卡 t_4a95ae8f 落地 `scripts/check-agents-md.sh`（ADR-0001 机械门禁）当日，② 段（空断言扫描）首跑即红：

```
    ./ForgeSelf.Api.Tests/Unit/ConfigUnifierTests.cs
[FAIL] ② 空断言测试文件 1 个（列出如上，即永远通过的空测试）
```

（当时同列出的 `ForgeSelf.Core.Tests/SanityMutationProbe.cs` 为三变异验证的临时探针，跑完即删；存量真实违规仅 ConfigUnifierTests 1 例。）

## 根因

`ConfigUnifierTests.UnifyAllConfigFiles_DirectoryPathIsExistingFile_DoesNotThrow`（B9-5 门禁：配置目录不可写/不可建时降级 + 告警不炸启动）用**隐式「不抛即过」**断言——方法体内直接 Act 调用，无任何 `Assert.*` token。测试语义合法（不抛即通过），但机械不可判定：守卫无法区分「有意的不抛测试」与「忘记写断言的空测试」。

## 处置

1. 显式化修复（语义完全等价，xUnit 官方 Record.Exception 模式）：

```csharp
var exception = Record.Exception(() => ConfigUnifier.UnifyAllConfigFiles(filePath));
Assert.Null(exception);
```

2. 同类扫查：check ② 段本身即全仓扫描，首跑仅此 1 例。
3. 守卫沉淀：② 段永久在门禁内（pre-commit/CI 语义）；变异验证确认其对空断言测试逐个列出 + exit 1。

→ [PC-053](../problem-classes/PC-053-implicit-assertion-test.md)
