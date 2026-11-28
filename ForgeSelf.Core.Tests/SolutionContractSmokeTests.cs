using System;
using System.IO;
using Xunit;

namespace ForgeSelf.Core.Tests;

/// <summary>
/// 冒烟测试（Category=Smoke，bash 轨道以 exit code 为判据）：
/// 校验解决方案契约——AGENTS.md 分层规则引用的核心工程必须真实登记于仓库根 ForgeSelf.slnx，
/// 且底层 Abstractions 不得反向引用上层。断言对象是真实仓库文件（非 mock、非常量恒真）；
/// 分层结构变更时本测试先红，提醒同步 AGENTS.md 分层规则段。
/// </summary>
public class SolutionContractSmokeTests
{
    [Theory]
    [Trait("Category", "Smoke")]
    [InlineData("ForgeSelf.Abstractions/ForgeSelf.Abstractions.csproj")]
    [InlineData("ForgeSelf.Core/ForgeSelf.Core.csproj")]
    [InlineData("ForgeSelf.Api/ForgeSelf.Api.csproj")]
    [InlineData("ForgeSelf.Host/ForgeSelf.Host.csproj")]
    [InlineData("ForgeSelf.Bootstrapper/ForgeSelf.Bootstrapper.csproj")]
    [InlineData("ForgeSelf.Abstractions.Tests/ForgeSelf.Abstractions.Tests.csproj")]
    [InlineData("ForgeSelf.Core.Tests/ForgeSelf.Core.Tests.csproj")]
    [InlineData("ForgeSelf.Api.Tests/ForgeSelf.Api.Tests.csproj")]
    public void SolutionRegistersCoreLayerProjects(string projectPath)
    {
        var slnx = File.ReadAllText(Path.Combine(FindRepoRoot(), "ForgeSelf.slnx"));
        Assert.Contains(projectPath, slnx, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", "Smoke")]
    public void AbstractionsMustNotReferenceUpperLayers()
    {
        // 现状契约：Abstractions 只可引用 Core（AGENTS.md 分层规则段）。出现上层引用即红。
        var csproj = File.ReadAllText(
            Path.Combine(FindRepoRoot(), "ForgeSelf.Abstractions", "ForgeSelf.Abstractions.csproj"));
        Assert.Contains("ForgeSelf.Core.csproj", csproj, StringComparison.Ordinal);
        Assert.DoesNotContain("ForgeSelf.Api.csproj", csproj, StringComparison.Ordinal);
        Assert.DoesNotContain("ForgeSelf.Host.csproj", csproj, StringComparison.Ordinal);
        Assert.DoesNotContain("ForgeSelf.Tray.csproj", csproj, StringComparison.Ordinal);
    }

    /// <summary>从测试输出目录向上探测仓库根（以 ForgeSelf.slnx 为锚）。</summary>
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ForgeSelf.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
