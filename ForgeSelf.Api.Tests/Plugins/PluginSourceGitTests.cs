using ForgeSelf.Abstractions;
using ForgeSelf.Api.Models.Plugins;
using ForgeSelf.Api.Plugins;
using ForgeSelf.Api.Plugins.Abstractions;
using ForgeSelf.Api.Plugins.Services;
using ForgeSelf.Api.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ForgeSelf.Api.Tests.Plugins;

public class PluginSourceGitTests
{
    [Fact]
    public void SaveSource_RejectsNonHttps_AndKeepsNothing()
    {
        using var fixture = new Fixture();
        var saved = fixture.Catalog.SaveSource("demo", "http://github.com/owner/repo");

        saved.Ok.Should().BeFalse();
        saved.Message.Should().Contain("https");
        fixture.Catalog.ReadSource("demo").Url.Should().BeEmpty();
        File.Exists(Path.Combine(fixture.PluginDir, ".forge", "source.json")).Should().BeFalse();
    }

    [Fact]
    public void SaveSource_RoundTripsHttps_AndClearRemovesIt()
    {
        using var fixture = new Fixture();
        var saved = fixture.Catalog.SaveSource("demo", "https://github.com/owner/repo");

        saved.Ok.Should().BeTrue();
        saved.Message.Should().Be("已保存仓库地址");
        fixture.Catalog.ReadSource("demo").Url.Should().Be("https://github.com/owner/repo");
        fixture.Catalog.ReadSource("demo").Cloned.Should().BeFalse();

        var cleared = fixture.Catalog.SaveSource("demo", "  ");
        cleared.Ok.Should().BeTrue();
        cleared.Message.Should().Be("已清除仓库地址");
        fixture.Catalog.ReadSource("demo").Url.Should().BeEmpty();
    }

    [Fact]
    public async Task Pull_WithoutSavedUrl_ExplainsTheNextStep()
    {
        using var fixture = new Fixture();
        var pulled = await fixture.Catalog.PullSourceAsync("demo", CancellationToken.None);

        pulled.Ok.Should().BeFalse();
        pulled.Message.Should().Be("请先保存仓库地址，再拉取代码");
    }

    [Fact]
    public async Task Pull_RefusesToOverwriteNonGitFiles()
    {
        using var fixture = new Fixture();
        fixture.Catalog.SaveSource("demo", "https://github.com/owner/repo");
        var src = Path.Combine(fixture.PluginDir, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "keep.txt"), "local");

        var pulled = await fixture.Catalog.PullSourceAsync("demo", CancellationToken.None);

        pulled.Ok.Should().BeFalse();
        pulled.Message.Should().Contain("已拒绝覆盖");
        pulled.Message.Should().NotContain("Bearer");
        File.ReadAllText(Path.Combine(src, "keep.txt")).Should().Be("local");
        fixture.Catalog.ReadSource("demo").Url.Should().Be("https://github.com/owner/repo");
    }

    private sealed class Fixture : IDisposable
    {
        public Fixture()
        {
            Root = Path.Combine(Path.GetTempPath(), "ofs-src-git-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            var data = new StubDataLocation(Root);
            var manager = new PluginManager(new ServiceCollection().BuildServiceProvider(), Mock.Of<IPermissionChecker>());
            var packager = new PluginPackagerService(manager);
            var jobs = new PluginJobStore();
            var settings = new PluginUpdateSettingsService(new PluginUpdateSettings(), Path.Combine(Root, "update-settings.json"));
            var versions = new PluginVersionService(manager, settings, packager, data, jobs);
            var installer = new PluginInstallerService(manager, packager, versions, data);
            using var http = new HttpClient();
            Catalog = new PluginHostToolCatalog(
                data,
                installer,
                versions,
                jobs,
                new PluginBuildService(data, jobs),
                new PluginSourceResolver(installer, versions, manager, new PluginGitHubProvider(http), new PluginNuGetProvider(http)));
        }

        public string Root { get; }

        public PluginHostToolCatalog Catalog { get; }

        public string PluginDir => Path.Combine(Root, "plugins", "demo");

        public void Dispose()
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }
    }

    private sealed class StubDataLocation : IDataLocationService
    {
        private readonly string _root;
        public StubDataLocation(string root) => _root = root;
        public string GetHostDataDirectory() => _root;
        public string GetPluginDataDirectory(string pluginId) => Path.Combine(_root, "plugins", pluginId);
    }
}
