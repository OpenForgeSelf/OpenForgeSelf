---
id: PC-054
title: 测试改写进程级全局单例（Config Provider.FileName）不还原不隔离，跨用例泄漏成顺序耦合假 flaky
tags: [xunit, test-isolation, global-state, newlife-config, configunifier]
invariant: 改写进程级全局单例的测试（ConfigUnifier.UnifyAllConfigFiles → 四个已知 Config Provider.FileName 宿主启动语义不还原）必须双件套：挂 [Collection("SharedGlobalState")] 与同状态消费者串行 + 用例内 save/restore 全量还原；缺任一件，泄漏态按类执行顺序命中默认路径断言（全量偶红偶绿被误判「并行污染 flaky」，实为类顺序耦合）
status: guarded-partial
first_seen: 2026-11-28
recurrences: [2026-11-28-forgeconfig-global-filename-leak]
cases: [2026-11-28-forgeconfig-global-filename-leak]
signature:
  - {id: S1, kind: test, path: "ForgeSelf.Api.Tests/Architecture/SharedGlobalStateCollectionGuardTests.cs"}
allowlist: []
guards:
  - {level: G1, path: "ForgeSelf.Api.Tests/Architecture/SharedGlobalStateCollectionGuardTests.cs", status: active}
lens:
  - 该测试改写了哪个进程级全局单例？还原语义归谁（测试 finally vs 生产无还原）？
  - 全量「偶红偶绿」是否被草率判 flaky？程序集禁并行下先查类执行顺序耦合（对照基线名单集合 diff，单跑复绿不算豁免证据）
  - 全局态改写方是测试文件（须入串行域）还是基础设施 ModuleInitializer（串行域之外）？
---

# PC-054 — 测试改写进程级全局单例不还原（顺序耦合假 flaky）

## 不变量

改写进程级全局单例（NewLife `Config<T>.Provider.FileName` 等）的测试文件，必须双件套：
①挂 `[Collection("SharedGlobalState")]`（XCodeCollection.cs 判据：改进程级全局单例必入本集合，
与 ForgeConfigTests 等同状态消费者串行）；②用例内 save/restore 全量还原。缺任一件，泄漏态按
类执行顺序命中默认路径断言——程序集 DisableTestParallelization 下这不是并行污染，是顺序耦合。

## 特征签名

- 测试调用生产「启动期一次性改写全局态」API（`UnifyAllConfigFiles` / `DAL.AddConnStr` 类）；
- 测试类未挂 SharedGlobalState，或挂了但无 finally 还原；
- 全量偶红偶绿、单独复跑恒绿——被误判「并行污染 flaky」；失败断言里的路径/状态来自**别的测试
  制造的临时根**（如 `Temp\qa-b9\nested-level-overflow-...`），非本测试创建。

## canonical fix

双件套（同根 `ForgeSelf.Api.Tests/ConfigUnifierTests.cs` 既有铁律范式）：

```csharp
[Collection("SharedGlobalState")]
public class XxxTests
{
    [Fact]
    public void Case_DoesNotThrow()
    {
        WithProvidersRestored(() => ConfigUnifier.UnifyAllConfigFiles(dir));
    }

    private static void WithProvidersRestored(Action act)
    {
        var saved = new (IConfigProvider Provider, string? FileName)[]
        {
            (XCodeSetting.Provider, (XCodeSetting.Provider as FileConfigProvider)?.FileName),
            (NewLife.Setting.Provider, (NewLife.Setting.Provider as FileConfigProvider)?.FileName),
            (NewLife.Agent.Setting.Provider, (NewLife.Agent.Setting.Provider as FileConfigProvider)?.FileName),
            (Models.ForgeSetting.Provider, (Models.ForgeSetting.Provider as FileConfigProvider)?.FileName),
        };
        try { act(); }
        finally
        {
            foreach (var (provider, fileName) in saved)
                if (provider is FileConfigProvider fcp && fileName != null)
                    fcp.FileName = fileName;
        }
    }
}
```

只挂集合不还原不够：集合内类序仍可能让改写方先跑，泄漏态对集合外后续类仍是确定性红。

## 守卫

`SharedGlobalStateCollectionGuardTests`（G1，源码扫描）：ForgeSelf.Api.Tests 内凡调用
`ConfigUnifier.UnifyAllConfigFiles(` 且含 `[Fact]`/`[Theory]` 的 .cs，必须含
`[Collection("SharedGlobalState")]`，违规逐文件列出。**guarded-partial 语义**：守卫机械覆盖
UnifyAllConfigFiles 调用面；测试基础设施（`TestDataRootIsolation` 的 ModuleInitializer，
程序集加载期一次性重定向）在串行域之外属豁免；其余任意单例改写面（如 XCode 连接串，PC-014）
无本守卫覆盖，靠 XCodeCollection.cs 头注约定 + review 对照。

## 首见

0号卡 t_4a95ae8f 正式 check 首跑（2026-11-28）：`ConfigUnifierQaAdversarialTests` 泄漏命中
`ForgeConfigTests`；同日双件套修复。前驱同根实证：B9 收官全量（根 ConfigUnifierTests 的
save/restore 铁律注释）、测试进程禁并行化改造（XCodeCollection）——同一类的两个历史单例面。

## 案例

| 日期 | case | 处置 |
| --- | --- | --- |
| 2026-11-28 | [2026-11-28-forgeconfig-global-filename-leak](../cases/2026-11-28-forgeconfig-global-filename-leak.md) | 集合 + save/restore 双件套修复；Unit/ConfigUnifierTests 同挂集合；G1 守卫上线 |
