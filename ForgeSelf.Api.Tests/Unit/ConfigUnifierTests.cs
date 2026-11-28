using ForgeSelf.Api;

namespace ForgeSelf.Api.Tests.Unit;

/// <summary>
/// B9-5 门禁：ConfigUnifier 启动期健壮化——配置目录不可写/不可建时<b>降级 + 告警</b>，
/// 不抛异常炸掉 WebApplicationFactory / 宿主启动（B7/B8 两次实证 UnauthorizedAccessException 全量爆）。
/// </summary>
/// <remarks>
/// 挂 SharedGlobalState 集合（PC-054 守卫不变量）：本用例传入文件路径在 Directory.CreateDirectory
/// 即抛、早于 Provider 改写提前 return（无泄漏面），但 UnifyAllConfigFiles 测试调用方一律入集合——
/// 防生产实现 future-refactor 后静默失去与 ForgeConfigTests 等的串行保护。
/// </remarks>
[Collection("SharedGlobalState")]
public class ConfigUnifierTests
{
    [Fact]
    public void UnifyAllConfigFiles_DirectoryPathIsExistingFile_DoesNotThrow()
    {
        // Arrange：configDirectory 传入一个已存在的「文件」路径——Directory.CreateDirectory 必失败，
        // 旧实现直接抛 IOException/UnauthorizedAccessException 炸启动；健壮化后降级为告警并返回。
        var filePath = Path.Combine(Path.GetTempPath(), $"configunifier-tests-{Guid.NewGuid():N}.config");
        try
        {
            File.WriteAllText(filePath, "i am a file, not a directory");

            // Act + Assert：不抛（显式化——xUnit 官方 Record.Exception 模式；
            // check-agents-md.sh ② 段要求断言 token 非空，隐式「不抛」机械不可判定）
            var exception = Record.Exception(() => ConfigUnifier.UnifyAllConfigFiles(filePath));
            Assert.Null(exception);
        }
        finally
        {
            File.Delete(filePath);
        }
    }
}
