using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.MemorySystem;
using ForgeSelf.Api.Plugins.MemorySystem.Services;
using ForgeSelf.Core;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.MemorySystem;

/// <summary>第二大脑阶段 0：脉络开/片段脱敏/收束写事实/开场上下文组装。</summary>
[Collection("XCode")]
public class MemoryThreadMvpTests
{
    public MemoryThreadMvpTests() => _ = new XCodeTestFixture();

    [Fact]
    public async Task Open_AddClip_SanitizesSecrets_AndSettle_WritesMemoryWithSource()
    {
        var svc = new MemoryServiceXCode();
        var thread = await svc.OpenThreadAsync(new OpenMemoryThreadRequest
        {
            Title = "MVP-脉络-验收",
            Hypothesis = "验证收束写库",
            WorkspacePath = "/tmp/demo/repo"
        });
        thread.Id.Should().BeGreaterThan(0);
        thread.Status.Should().Be(MemoryThreadStatus.Open);

        var clip = await svc.AddThreadClipAsync(new AddMemoryThreadClipRequest
        {
            ThreadId = thread.Id,
            SourceKind = MemoryThreadClipKinds.Terminal,
            Excerpt = "api_key=super-secret-token deployment ok"
        });
        clip.Excerpt.Should().Contain("****");
        clip.Excerpt.Should().NotContain("super-secret");

        var settled = await svc.SettleThreadAsync(new SettleMemoryThreadRequest
        {
            ThreadId = thread.Id,
            Conclusion = "根因是配置漂移，已修复并验证。",
            WriteToMemory = true
        });
        settled.Status.Should().Be(MemoryThreadStatus.Settled);
        settled.MemoryId.Should().NotBeNull();

        var memory = await svc.GetByIdAsync(settled.MemoryId!.Value);
        memory.Should().NotBeNull();
        memory!.Source.Should().Be($"memory:thread:{thread.Id}");
        memory.Content.Should().Contain("配置漂移");
    }

    [Fact]
    public async Task BuildContextPromptAsync_MergesFactsAndThreadBriefs()
    {
        var svc = new MemoryServiceXCode();
        await svc.CreateAsync(new CreateMemoryRequest
        {
            Title = "铸己匣偏好",
            Content = "用户喜欢用 worktree 做功能分支开发",
            Type = MemoryType.Preference
        });

        var thread = await svc.OpenThreadAsync(new OpenMemoryThreadRequest
        {
            Title = "worktree 开发习惯",
            Hypothesis = "不在 main 上直接改功能"
        });
        await svc.AddThreadClipAsync(new AddMemoryThreadClipRequest
        {
            ThreadId = thread.Id,
            SourceKind = MemoryThreadClipKinds.Note,
            Excerpt = "见 second-brain 文档"
        });

        var prompt = await svc.BuildContextPromptAsync("worktree 开发", threadLimit: 3, memoryLimit: 5);
        prompt.FactsBlock.Should().NotBeNullOrWhiteSpace();
        prompt.FactsBlock.Should().Contain("铸己匣偏好");
        prompt.ThreadsBlock.Should().NotBeNullOrWhiteSpace();
        prompt.ThreadsBlock.Should().Contain("worktree 开发习惯");
    }

    [Fact]
    public void MemorySystemPlugin_Registers_Six_Thread_Tools()
    {
        var names = new[]
        {
            "memory_thread_open", "memory_thread_search", "memory_thread_get",
            "memory_thread_add_clip", "memory_thread_settle", "memory_thread_link"
        };

        var plugin = new MemorySystemPlugin();
        var ctx = MemoryPluginTestContext.Create();
        plugin.Apply(ctx);

        foreach (var name in names)
            plugin.ToolExtensions.Should().Contain(t => t.Name == name);

        plugin.ToolExtensions.Select(t => t.Name).Where(n => n.StartsWith("memory_thread_")).Should().HaveCount(6);
    }

    private sealed class MemoryPluginTestContext : IContext
    {
        private readonly Dictionary<Type, object> _local = new();

        public static MemoryPluginTestContext Create()
        {
            var dataDir = Path.Combine(Path.GetTempPath(), $"mem-plugin-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dataDir);

            var dls = new Mock<IDataLocationService>();
            dls.Setup(d => d.EnsurePluginDataDirectory("memory-system")).Returns(dataDir);
            dls.Setup(d => d.GetPluginDataDirectory("memory-system")).Returns(dataDir);

            var services = new ServiceCollection();
            services.AddScoped<IMemoryService, MemoryServiceXCode>();
            var root = services.BuildServiceProvider();

            var ctx = new MemoryPluginTestContext();
            ctx.RegisterLocal(new PluginMetadata { Id = "memory-system" });
            ctx.RegisterLocal<IServiceCollection>(services);
            ctx.RegisterLocal(dls.Object);
            ctx.RegisterLocal<IServiceProvider>(root);
            return ctx;
        }

        public void Register<TService>(TService instance) where TService : class { }
        public void Register<TService, TImpl>() where TService : class where TImpl : class, TService, new() { }
        public void RegisterLocal<TService>(TService instance) where TService : class
            => _local[typeof(TService)] = instance;
        public TService? Get<TService>() where TService : class => GetService(typeof(TService)) as TService;
        public object? GetService(Type serviceType) => _local.TryGetValue(serviceType, out var o) ? o : null;
        public IDisposable Effect(Func<IDisposable> sideEffect) => sideEffect();
        public IEventBus Events => throw new NotSupportedException();
        public IContext Derive() => throw new NotSupportedException();
    }
}