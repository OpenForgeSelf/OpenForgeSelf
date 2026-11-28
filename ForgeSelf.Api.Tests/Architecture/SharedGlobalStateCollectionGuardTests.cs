namespace ForgeSelf.Api.Tests.Architecture;

/// <summary>
/// PC-054 守卫（G1，源码扫描，范式同 ProcessOutputEncodingGuardTests）：
/// ConfigUnifier.UnifyAllConfigFiles 会把 NewLife 四个已知 Config&lt;T&gt;.Provider.FileName
/// 改写为传入目录（宿主启动语义，生产侧不还原）。<b>测试文件</b>（含 [Fact]/[Theory]）调用方
/// 一律必须挂 [Collection("SharedGlobalState")] 与同状态消费者（ForgeConfigTests 等）串行，
/// 并在用例内 save/restore（见 Unit/ConfigUnifierQaAdversarialTests.WithProvidersRestored）。
/// 豁免：测试基础设施（如 TestDataRootIsolation 的 [ModuleInitializer]）——它在程序集加载期、
/// 任何用例执行前一次性重定向，本身就是隔离机制的一部分，不在测试串行域内。
/// </summary>
public class SharedGlobalStateCollectionGuardTests
{
    [Fact]
    public void 测试源码_UnifyAllConfigFiles调用文件_必须挂SharedGlobalState集合()
    {
        var testRoot = FindTestProjectRoot();
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(testRoot, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (!text.Contains("ConfigUnifier.UnifyAllConfigFiles("))
            {
                continue;
            }

            // 只约束测试文件；基础设施文件（ModuleInitializer 钩子等）在测试串行域之外
            var isTestFile = text.Contains("[Fact]") || text.Contains("[Theory]");
            if (!isTestFile)
            {
                continue;
            }

            if (!text.Contains("[Collection(\"SharedGlobalState\")]"))
            {
                offenders.Add(Path.GetRelativePath(testRoot, file));
            }
        }

        offenders.Should().BeEmpty(
            "UnifyAllConfigFiles 改写进程级全局 Config Provider.FileName（PC-054，宿主启动语义不还原）；" +
            "测试调用方必须挂 [Collection(\"SharedGlobalState\")] 串行 + 用例内 save/restore 全量还原，违规文件：");
    }

    private static string FindTestProjectRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ForgeSelf.Api.Tests.csproj")))
        {
            dir = dir.Parent;
        }

        dir.Should().NotBeNull("必须能从测试输出目录回溯到 ForgeSelf.Api.Tests 工程根");
        return dir!.FullName;
    }
}
