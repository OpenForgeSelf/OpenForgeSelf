using System.IO;
using FluentAssertions;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.AIAgent.Models;
using ForgeSelf.Api.Plugins.AIAgent.Services;
using ForgeSelf.Core;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.AIAgentTests;

/// <summary>
/// 会话级项目绑定（右侧面板「项目目录」下拉）：
/// ① SetSessionProject 写入会话 Context.Cwd 并同步全局工作区（供文件工具/编辑），持久化会话；
/// ② 无效/不存在目录 → 返回 error，不破坏既有绑定；
/// ③ 项目面板（GetWorkspace project）附带项目清单（下拉选项）与已绑定 context。
/// </summary>
[Collection("XCode")]
public class AgentFacadeProjectBindingTests
{
    /// <summary>最小 IContext：字典注册表（宿主契约运行期解析，铁律 12c 同构）。</summary>
    private sealed class FakeContext : IContext
    {
        private readonly Dictionary<Type, object> _services = new();
        public FakeContext With<TService>(TService instance) where TService : class
        {
            _services[typeof(TService)] = instance;
            return this;
        }
        public T? Get<T>() where T : class => _services.TryGetValue(typeof(T), out var v) ? (T)v : null;
        public object? GetService(Type serviceType) => _services.TryGetValue(serviceType, out var v) ? v : null;
        public void Register<TService>(TService instance) where TService : class => _services[typeof(TService)] = instance;
        public void Register<TService, TImpl>() where TService : class where TImpl : class, TService, new() => _services[typeof(TService)] = new TImpl();
        public void RegisterLocal<TService>(TService instance) where TService : class { }
        public IDisposable Effect(Func<IDisposable> sideEffect) => sideEffect();
        public IEventBus Events => throw new NotSupportedException();
        public IContext Derive() => throw new NotSupportedException();
    }

    /// <summary>假工作区：仅验证「目录存在 + 设置根」语义，不做真实磁盘遍历。</summary>
    private sealed class FakeWorkspace : IProjectWorkspaceService
    {
        private string? _root;
        public bool IsProjectSet => _root != null;
        public string? ProjectRoot => _root;
        public string? DefaultRoot => null;

        public bool TrySetProjectRoot(string root, out string? error)
        {
            error = null;
            var full = root.TrimEnd('\\', '/');
            if (!Directory.Exists(full))
            {
                error = $"目录不存在：{full}";
                return false;
            }
            _root = full;
            return true;
        }

        public string ResolveSafePath(string relativePath) => relativePath;
        public List<ProjectFileEntry> ListEntries(string relativePath) => new();
        public string ReadFile(string relativePath) => string.Empty;
        public void WriteFile(string relativePath, string content) { }
        public void DeleteFile(string relativePath) { }
    }

    /// <summary>假项目登记：项目清单（下拉选项）。</summary>
    private sealed class FakeRegistry : IProjectRegistry
    {
        private readonly List<ProjectInfo> _items = new();
        public FakeRegistry With(ProjectInfo p)
        {
            _items.Add(p);
            return this;
        }
        public bool Register(string root, out string? error) => Register(root, null, out error);
        public bool Register(string root, string? source, out string? error)
        {
            error = null;
            _items.Add(new ProjectInfo { Id = _items.Count + 1, Root = root, Name = Path.GetFileName(root), Source = source ?? "ai-agent" });
            return true;
        }
        public List<ProjectInfo> GetAll() => _items;
        public ProjectInfo? Get(int id) => _items.FirstOrDefault(p => p.Id == id);
        public bool Update(int id, ProjectUpdate update) => true;
        public bool Remove(int id, out string? error) { error = null; return true; }
        public int AddCommand(int projectId, RunCommandInfo command) => 1;
        public bool UpdateCommand(int commandId, RunCommandUpdate update) => true;
        public bool DeleteCommand(int commandId) => true;
        public List<RunCommandInfo> GetCommands(int projectId) => new();
    }

    private static string MakeTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "forgeself-agent-proj-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static AgentFacadeService BuildFacade(out FakeWorkspace workspace, out FakeRegistry registry)
    {
        workspace = new FakeWorkspace();
        registry = new FakeRegistry();
        var ctx = new FakeContext().With<IProjectWorkspaceService>(workspace).With<IProjectRegistry>(registry);
        return new AgentFacadeService(executor: null, ctx: ctx);
    }

    [Fact]
    public void SetSessionProject_WritesSessionContext_AndSyncsWorkspace()
    {
        var facade = BuildFacade(out var workspace, out _);
        var session = facade.CreateSession(new CreateAgentSessionRequest
        {
            Title = "proj-bind",
            Embed = new AgentEmbedOptions { PluginId = "AIAgent" }
        });
        var dir = MakeTempDir();
        try
        {
            var result = facade.SetSessionProject(session.Id, dir, out var error);
            error.Should().BeNull("有效目录应绑定成功");
            result.Should().NotBeNull();

            // 会话 Context 写入（优先于全局兜底）：经项目面板 context.cwd 读取
            var panel = facade.GetWorkspace(session.Id, "project")!;
            var ctx = panel.GetType().GetProperty("context")?.GetValue(panel) as AgentEmbedContext;
            ctx.Should().NotBeNull("项目面板应带会话 context");
            ctx!.Cwd.Should().NotBeNullOrWhiteSpace("会话应绑定项目根");
            // 全局工作区同步（供文件工具/编辑）
            workspace.ProjectRoot.Should().NotBeNullOrWhiteSpace("全局工作区应同步项目根");
        }
        finally
        {
            // 测试目录只建不删（铁律 10：禁止自动化删除数据目录）
        }
    }

    [Fact]
    public void SetSessionProject_InvalidDir_ReturnsError_KeepsPreviousBinding()
    {
        var facade = BuildFacade(out var workspace, out _);
        var session = facade.CreateSession(new CreateAgentSessionRequest
        {
            Title = "proj-bind-invalid",
            Embed = new AgentEmbedOptions { PluginId = "AIAgent" }
        });
        var dir = MakeTempDir();
        try
        {
            facade.SetSessionProject(session.Id, dir, out _);
            var before = workspace.ProjectRoot;

            var bad = Path.Combine(dir, "no-such-subdir");
            var result = facade.SetSessionProject(session.Id, bad, out var error);
            result.Should().BeNull("不存在的目录应绑定失败");
            error.Should().NotBeNullOrWhiteSpace("应给出可读错误");
            workspace.ProjectRoot.Should().Be(before, "失败不应覆盖既有绑定");
        }
        finally
        {
            // 只建不删
        }
    }

    [Fact]
    public void ProjectPanel_ReturnsProjectList_AndBoundContext()
    {
        var facade = BuildFacade(out _, out var registry);
        var session = facade.CreateSession(new CreateAgentSessionRequest
        {
            Title = "proj-panel",
            Embed = new AgentEmbedOptions { PluginId = "AIAgent" }
        });
        var dir = MakeTempDir();
        try
        {
            registry.With(new ProjectInfo { Id = 1, Root = dir, Name = "demo" });
            facade.SetSessionProject(session.Id, dir, out _);

            var panel = facade.GetWorkspace(session.Id, "project");
            panel.Should().NotBeNull();
            var obj = panel!.GetType();
            var projects = obj.GetProperty("projects")?.GetValue(panel) as System.Collections.IEnumerable;
            projects.Should().NotBeNull("项目面板应附带项目清单（下拉选项）");
        }
        finally
        {
            // 只建不删
        }
    }

    [Fact]
    public void SetSessionProject_RegistersUntrackedProject_IntoSharedRegistry()
    {
        // 一个目录即一个项目：绑定会话时未登记的目录应回流宿主共享清单（来源 ai-agent），
        // 否则 sems 面板与其它插件看不到这个项目（清单不同源）。
        var facade = BuildFacade(out _, out var registry);
        var session = facade.CreateSession(new CreateAgentSessionRequest
        {
            Title = "proj-register-backflow",
            Embed = new AgentEmbedOptions { PluginId = "AIAgent" }
        });
        var dir = MakeTempDir();
        try
        {
            registry.GetAll().Should().NotContain(p => p.Root.Equals(dir, StringComparison.OrdinalIgnoreCase),
                "前置：该目录尚未登记");

            facade.SetSessionProject(session.Id, dir, out _);

            var registered = registry.GetAll().FirstOrDefault(p => p.Root.Equals(dir, StringComparison.OrdinalIgnoreCase));
            registered.Should().NotBeNull("绑定未登记目录应回流登记到共享清单");
            registered!.Source.Should().Be("ai-agent", "登记来源应标记为 ai-agent");
        }
        finally
        {
            // 只建不删
        }
    }
}
