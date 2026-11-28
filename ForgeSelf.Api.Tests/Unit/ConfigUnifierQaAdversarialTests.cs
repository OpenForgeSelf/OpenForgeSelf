using ForgeSelf.Api;
using NewLife.Configuration;
using XCode;
using Xunit;

namespace ForgeSelf.Api.Tests.Unit;

/// <summary>
/// B9-5 QA 对抗探针（严过关 QA，Edward）——与工程师 ConfigUnifierTests 互补：
/// 工程师只测「目录路径为文件」一层；本文件补三层降级的独立触发面：
/// 1. 超长路径（> MAX_PATH 248）→ CreateDirectory 抛 PathTooLong → 降级不炸；
/// 2. 幂等重入：同一目录连调两次不抛（配置已统一后二次启动路径）；
/// 3. 正常目录 smoke：真实创建 + 落盘全链路可用。
/// 另注：收官全量中全部 WAF 类测试绿本身就是「降级后宿主可启动」的大规模实证。
/// </summary>
/// <remarks>
/// 进程级全局状态铁律（PC-054，2026-11-28 0号卡正式 check 首跑实证）：目录可建的三层用例会经
/// UnifyAllConfigFiles 把 KnownConfigs 四个已知 Config Provider.FileName 永久改写为传入目录
/// （无 config 段；宿主启动语义，生产侧不还原）。本类曾游离于 SharedGlobalState 集合之外且
/// 不还原——类执行顺序先于 ForgeConfigTests 时，泄漏态命中其「config\ForgeSetting.config」尾断言
/// （全量偶红偶绿，曾被误判「并行污染 flaky」，实为类顺序耦合：程序集 DisableTestParallelization）。
/// 修复双件套：挂 SharedGlobalState 集合（XCodeCollection.cs 判据：改进程级全局单例必入本集合）
/// + 每用例 WithProvidersRestored save/restore 全量还原（canonical fix 同根 ConfigUnifierTests）。
/// </remarks>
[Collection("SharedGlobalState")]
public class ConfigUnifierQaAdversarialTests
{
    [Fact]
    public void Qa_UnifyAllConfigFiles_OverlongPath_DoesNotThrow()
    {
        // 300 字符嵌套路径：Windows MAX_PATH(248) 之上，CreateDirectory 必抛 PathTooLongException
        var deep = Path.Combine(Path.GetTempPath(), "qa-b9");
        var longDir = deep;
        while (longDir.Length < 300)
        {
            longDir = Path.Combine(longDir, "nested-level-overflow-directory-name");
        }

        // Act + Assert：不抛（降级告警路径；目录创建失败在改写 Provider 前提前 return）
        WithProvidersRestored(() => ConfigUnifier.UnifyAllConfigFiles(longDir));
    }

    [Fact]
    public void Qa_UnifyAllConfigFiles_IdempotentReentry_DoesNotThrow()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"qa-b9-idem-{Guid.NewGuid():N}");
        try
        {
            // 首次（真实创建/重定向/落盘）与二次（配置已统一）都不得抛
            WithProvidersRestored(() =>
            {
                ConfigUnifier.UnifyAllConfigFiles(dir);
                ConfigUnifier.UnifyAllConfigFiles(dir);
            });
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Qa_UnifyAllConfigFiles_NormalDirectory_Completes()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"qa-b9-normal-{Guid.NewGuid():N}");
        try
        {
            // 正路径 smoke：目录被创建且调用完整返回（不校验具体 config 文件——
            // NewLife Provider 形态依环境而异，此处只锁「可完成」这一契约）
            WithProvidersRestored(() => ConfigUnifier.UnifyAllConfigFiles(dir));
            Directory.Exists(dir).Should().BeTrue();
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>
    /// 进程级全局状态铁律（同根 ConfigUnifierTests 范式 / PC-054 canonical fix）：
    /// 先保存 KnownConfigs 全部 FileName，finally 全量还原——UnifyAllConfigFiles 是宿主启动
    /// 语义、不还原，泄漏会跨用例命中 ForgeConfigTests 等默认路径断言。
    /// </summary>
    private static void WithProvidersRestored(Action act)
    {
        var saved = new (IConfigProvider Provider, string? FileName)[]
        {
            (XCodeSetting.Provider, (XCodeSetting.Provider as FileConfigProvider)?.FileName),
            (NewLife.Setting.Provider, (NewLife.Setting.Provider as FileConfigProvider)?.FileName),
            (NewLife.Agent.Setting.Provider, (NewLife.Agent.Setting.Provider as FileConfigProvider)?.FileName),
            (Models.ForgeSetting.Provider, (Models.ForgeSetting.Provider as FileConfigProvider)?.FileName),
        };
        try
        {
            act();
        }
        finally
        {
            foreach (var (provider, fileName) in saved)
            {
                if (provider is FileConfigProvider fcp && fileName != null)
                {
                    fcp.FileName = fileName;
                }
            }
        }
    }
}
