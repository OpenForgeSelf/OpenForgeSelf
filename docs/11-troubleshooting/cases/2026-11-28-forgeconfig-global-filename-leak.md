---
id: 2026-11-28-forgeconfig-global-filename-leak
title: QA 对抗探针泄漏进程级 FileName 命中 ForgeConfigTests（假 flaky，实为类顺序耦合）
pc: PC-054
severity: P2
evidence: Verified
---

# 2026-11-28 — ForgeConfigTests 被 QA 对抗探针的全局 FileName 泄漏打红

## 现象

0号卡 t_4a95ae8f 正式 check-agents-md.sh 绿路径首跑（2026-11-28 attempt-3）：

- ③ 段全量 `dotnet test` 新增红 1 项（基线命中 37 项）：
  `ForgeSelf.Api.Tests.ForgeConfigTests.ForgeSetting_配置文件归一到数据根config目录`
- 失败断言：ForgeSetting 配置路径实际为
  `...\Temp\qa-b9\nested-level-overflow-directory-name\...`，未以 `config\ForgeSetting.config` 结尾。
- 同日预演 2 同款一例曾被判「单独复跑即绿 = 并行污染 flaky」；正式跑复发——flaky 定性不成立。

## 根因

`Unit/ConfigUnifierQaAdversarialTests` 三条用例调 `ConfigUnifier.UnifyAllConfigFiles(dir)`——生产语义是
宿主启动期把四个已知 Config Provider.FileName 永久改写为传入目录（**无 config 段**、**不还原**）。
该测试类既未挂 `SharedGlobalState` 集合（违反 XCodeCollection.cs「改进程级全局单例必入本集合」判据），
也不做 save/restore；程序集 DisableTestParallelization 下它按类序先于 ForgeConfigTests 执行时，
泄漏态恰好命中 ForgeConfigTests 的尾断言。偶红偶绿 = xUnit 类序漂移，非随机并行。

## 处置

1. 对抗类挂 `[Collection("SharedGlobalState")]`（与 ConfigUnifierTests/ForgeConfigTests 串行）；
2. 每用例 `WithProvidersRestored` save/restore 四个 FileName 全量还原（canonical fix 同根
   ConfigUnifierTests 既有铁律）；
3. 同类扫查：`Unit/ConfigUnifierTests`（文件路径用例在 Provider 改写前提前 return，无泄漏面）同挂
   集合满足守卫不变量；其余 `FileName =` 命中均为 ProcessStartInfo/局部 provider，非全局单例；
   基础设施 `TestDataRootIsolation`（ModuleInitializer）程序集加载期一次性重定向，在串行域之外（豁免）；
4. 守卫沉淀：`SharedGlobalStateCollectionGuardTests`（G1 源码扫描：测试文件内 UnifyAllConfigFiles
   调用方必须挂集合，违规逐文件列出）。

定向复测：ConfigUnifier*/ForgeConfig/Guard/Registry 12 用例 11 绿 1 红——唯一红为 PC-004 存量基线红
（test-baseline.txt L43，归 tl），与本修复无关。

→ [PC-054](../problem-classes/PC-054-test-global-singleton-state-leak.md)
