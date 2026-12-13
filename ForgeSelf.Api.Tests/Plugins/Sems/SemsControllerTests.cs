using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Entities;
using ForgeSelf.Api.Plugins.Sems.Controllers;
using ForgeSelf.Api.Plugins.Sems.Services;
using ForgeSelf.Api.Services;
using ForgeSelf.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;
using XCode;
using XCode.DataAccessLayer;
using Xunit;

namespace ForgeSelf.Api.Tests.Plugins.Sems;

/// <summary>
/// sems 控制器测试：新增三端点（POST/DELETE api/projects、GET api/projects/browse）的状态码矩阵，
/// 既有端点响应形状不变，以及<b>管理面鉴权铁律</b>（技能铁律 17）——
/// Plugins/Sems/Controllers 下每个控制器类必须带类级 <c>[Authorize("ApiKeyPolicy")]</c>（反射 Theory，仿 McpAdminAuthTests）。
/// 控制器直接实例化 + 真实 <see cref="HostProjectRegistry"/>（临时 SQLite），零 mock 数据层；测试目录只创建不删除。
/// </summary>
[Collection("XCode")]
public class SemsControllerTests
{
    private readonly string _dbDir;
    private readonly HostProjectRegistry _registry;
    private readonly Mock<IRunnerService> _runner = new();
    private readonly ProjectsController _projects;
    private readonly ProjectCommandsController _commands;
    private readonly RunsController _runs;

    public SemsControllerTests()
    {
        _dbDir = Path.Combine(Path.GetTempPath(), $"ForgeSelfSemsCtl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dbDir);
        var hostDataDir = Path.Combine(_dbDir, "hostdata");
        Directory.CreateDirectory(hostDataDir);

        DAL.AddConnStr("ForgeSelf", $"Data Source={Path.Combine(_dbDir, "ForgeSelf.db")}", null, "SQLite");
        EntityFactory.InitConnection("ForgeSelf");
        Project.Meta.Cache.Clear("test reset");
        RunCommand.Meta.Cache.Clear("test reset");
        Project.Meta.Cache.Expire = 0;
        RunCommand.Meta.Cache.Expire = 0;

        _registry = new HostProjectRegistry(hostDataDir);
        var ctx = new Mock<IContext>();
        ctx.Setup(c => c.Get<IProjectRegistry>()).Returns(_registry);
        _runner.Setup(r => r.Current()).Returns(new List<RunSession>());

        var service = new ProjectService(ctx.Object, _runner.Object);
        _projects = new ProjectsController(service, new Mock<IGitStatusService>().Object, new Mock<IGitBranchService>().Object, new Mock<IGitRemoteService>().Object);
        _commands = new ProjectCommandsController(service, _runner.Object);
        _runs = new RunsController(_runner.Object);
    }

    private string CreateProjectDir(string name)
    {
        var path = Path.Combine(_dbDir, "projects", name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>把 ActionResult&lt;object&gt; 解成 (状态码, JSON 体)。</summary>
    private static (int Status, JsonElement Body) Decode(IActionResult result)
    {
        var (status, value) = result switch
        {
            OkObjectResult ok => (ok.StatusCode ?? 200, ok.Value),
            ObjectResult obj => (obj.StatusCode ?? 500, obj.Value),
            _ => throw new InvalidOperationException($"未预期的结果类型：{result.GetType().Name}")
        };
        var body = JsonSerializer.SerializeToElement(value ?? new { }, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        return (status, body);
    }

    private static int StatusOf(ActionResult<object> action) => Decode(action.Result!).Status;

    /// <summary>经接口登记一个项目，返回其 id（断言 200）。</summary>
    private int CreateProject(string name)
    {
        var dir = CreateProjectDir(name);
        StatusOf(_projects.Register(new ProjectRegisterRequest { Root = dir })).Should().Be(200);
        return _registry.GetAll().Single().Id;
    }

    /// <summary>经接口新增一条命令，返回其 id（断言 200）。</summary>
    private int CreateCommand(int projectId, string name = "dev", string script = "echo")
    {
        var added = Decode(_commands.AddCommand(projectId, new RunCommandInfo { Name = name, Script = script }).Result!);
        added.Status.Should().Be(200);
        return added.Body.GetProperty("id").GetInt32();
    }

    [Fact]
    public void Every_Sems_Controller_Class_Carries_ApiKeyPolicy_Authorization()
    {
        var controllers = typeof(ProjectsController).Assembly
            .GetTypes()
            .Where(t => t.Namespace == "ForgeSelf.Api.Plugins.Sems.Controllers"
                        && t.IsClass && !t.IsAbstract
                        && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();

        controllers.Should().NotBeEmpty();
        foreach (var controller in controllers)
        {
            var auth = controller.GetCustomAttribute<AuthorizeAttribute>();
            auth.Should().NotBeNull($"{controller.Name} 必须带类级 [Authorize]");
            auth!.Policy.Should().Be("ApiKeyPolicy", $"{controller.Name} 必须挂 ApiKeyPolicy");
        }

        var anonymous = controllers
            .SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null)
            .ToList();
        anonymous.Should().ContainSingle("匿名端点只允许项目计数");
        anonymous[0].DeclaringType.Should().Be(typeof(ProjectsController));
        anonymous[0].Name.Should().Be(nameof(ProjectsController.GetCount));
        anonymous[0].GetCustomAttribute<HttpGetAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void Redundant_RunnerController_Type_Is_Gone()
    {
        // api/runner/* 与 api/runs + api/commands 完全重复且零引用，已收敛（028 已知问题 #1）
        typeof(ProjectsController).Assembly
            .GetType("ForgeSelf.Api.Plugins.Sems.Controllers.RunnerController")
            .Should().BeNull("RunnerController 应已移出插件源码");
    }

    [Fact]
    public void Register_Endpoint_Creates_Manual_Project_And_Returns_It()
    {
        var dir = CreateProjectDir("ctl-add");

        var action = _projects.Register(new ProjectRegisterRequest { Root = dir });

        action.Result.Should().BeOfType<OkObjectResult>();
        var (status, body) = Decode(action.Result!);
        status.Should().Be(200);
        body.GetProperty("success").GetBoolean().Should().BeTrue();
        body.GetProperty("project").GetProperty("source").GetString().Should().Be("manual");
        body.GetProperty("project").GetProperty("root").GetString().Should().Be(dir);
    }

    [Fact]
    public void Register_Endpoint_Missing_Directory_Returns_400_With_Message()
    {
        var action = _projects.Register(new ProjectRegisterRequest { Root = Path.Combine(_dbDir, "ghost") });

        var (status, body) = Decode(action.Result!);
        status.Should().Be(400);
        body.GetProperty("success").GetBoolean().Should().BeFalse();
        body.GetProperty("message").GetString().Should().Contain("目录不存在");
    }

    [Fact]
    public void Register_Endpoint_Null_Body_Returns_400()
    {
        var action = _projects.Register(null!);
        Decode(action.Result!).Status.Should().Be(400);
    }

    [Fact]
    public void Remove_Endpoint_Deletes_Project_Then_List_Drops_It()
    {
        var dir = CreateProjectDir("ctl-del");
        StatusOf(_projects.Register(new ProjectRegisterRequest { Root = dir })).Should().Be(200);
        var id = _registry.GetAll().Single().Id;

        StatusOf(_projects.Remove(id)).Should().Be(200);

        Assert.Empty(_registry.GetAll());
        // 只删档案：磁盘目录必须原样存在（技能铁律 10）
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public void Remove_Endpoint_Unknown_Id_Returns_404()
    {
        var (status, body) = Decode(_projects.Remove(424242).Result!);

        status.Should().Be(404);
        body.GetProperty("message").GetString().Should().Contain("项目不存在");
    }

    [Fact]
    public void Remove_Endpoint_With_Live_Session_Returns_409_And_Keeps_Data()
    {
        var dir = CreateProjectDir("ctl-busy");
        _projects.Register(new ProjectRegisterRequest { Root = dir });
        var projectId = _registry.GetAll().Single().Id;
        _runner.Setup(r => r.Current()).Returns(new List<RunSession>
        {
            new() { CommandId = 1, ProjectId = projectId, Pid = 7777, Origin = "Launched" }
        });

        var (status, body) = Decode(_projects.Remove(projectId).Result!);

        status.Should().Be(409);
        body.GetProperty("message").GetString().Should().Contain("请先停止");
        Assert.NotNull(_registry.Get(projectId));
    }

    [Fact]
    public void Browse_Endpoint_Lists_Child_Directories_Only()
    {
        var dir = CreateProjectDir("ctl-browse");
        Directory.CreateDirectory(Path.Combine(dir, "sub-one"));
        File.WriteAllText(Path.Combine(dir, "note.txt"), "x");

        var action = _projects.Browse(dir);

        var (status, body) = Decode(action.Result!);
        status.Should().Be(200);
        body.GetProperty("success").GetBoolean().Should().BeTrue();
        body.GetProperty("path").GetString().Should().Be(dir);
        var names = body.GetProperty("directories").EnumerateArray()
            .Select(d => d.GetProperty("name").GetString()).ToList();
        names.Should().Contain("sub-one");
        names.Should().NotContain("note.txt");
    }

    [Fact]
    public void Browse_Endpoint_Without_Path_Lists_Drives()
    {
        var (status, body) = Decode(_projects.Browse(null).Result!);

        status.Should().Be(200);
        body.GetProperty("path").ValueKind.Should().Be(JsonValueKind.Null);
        body.GetProperty("directories").GetArrayLength().Should().BeGreaterThan(0);
    }

    [Fact]
    public void Browse_Endpoint_Missing_Directory_Returns_400()
    {
        var (status, body) = Decode(_projects.Browse(Path.Combine(_dbDir, "nope")).Result!);

        status.Should().Be(400);
        body.GetProperty("message").GetString().Should().Contain("目录不存在");
    }

    [Fact]
    public void Get_List_Includes_Commands_Per_Project()
    {
        // 回归守卫：文档口径「列表含每项目命令概要」必须成立（曾恒为空 → 统计/快捷访问/启动全部静默失效）
        var dir = CreateProjectDir("ctl-list");
        _projects.Register(new ProjectRegisterRequest { Root = dir });
        var projectId = _registry.GetAll().Single().Id;
        _commands.AddCommand(projectId, new RunCommandInfo { Name = "dev", Script = "echo dev" });

        var (status, body) = Decode(_projects.GetAll().Result!);

        status.Should().Be(200);
        body.GetProperty("total").GetInt32().Should().Be(1);
        var project = body.GetProperty("projects")[0];
        project.GetProperty("commands").GetArrayLength().Should().Be(1);
        project.GetProperty("commands")[0].GetProperty("name").GetString().Should().Be("dev");

        var countBody = Decode(_projects.GetCount().Result!).Body;
        countBody.GetProperty("total").GetInt32().Should().Be(1);
    }

    [Fact]
    public void Commands_Endpoints_Keep_Existing_Response_Shapes()
    {
        var dir = CreateProjectDir("ctl-cmds");
        _projects.Register(new ProjectRegisterRequest { Root = dir });
        var projectId = _registry.GetAll().Single().Id;

        var added = Decode(_commands.AddCommand(projectId, new RunCommandInfo { Name = "dev", Script = "echo" }).Result!);
        added.Status.Should().Be(200);
        added.Body.GetProperty("id").GetInt32().Should().BeGreaterThan(0);
        var commandId = added.Body.GetProperty("id").GetInt32();

        var listed = Decode(_commands.GetCommands(projectId).Result!);
        listed.Status.Should().Be(200);
        listed.Body.GetProperty("commands").GetArrayLength().Should().Be(1);

        var updated = Decode(_commands.UpdateCommand(commandId, new RunCommandUpdate { Name = "dev2" }).Result!);
        updated.Status.Should().Be(200);

        var deleted = Decode(_commands.DeleteCommand(commandId).Result!);
        deleted.Status.Should().Be(200);

        // 既有校验语义保持：空名/空脚本 → 400；项目不存在 → 404
        Decode(_commands.AddCommand(projectId, new RunCommandInfo { Name = " ", Script = "echo" }).Result!)
            .Status.Should().Be(400);
        Decode(_commands.AddCommand(987654, new RunCommandInfo { Name = "x", Script = "echo" }).Result!)
            .Status.Should().Be(404);
        Decode(_commands.GetCommands(987654).Result!).Status.Should().Be(404);
    }

    [Fact]
    public void Run_Endpoint_Conflicts_When_Launch_Returns_Null()
    {
        _runner.Setup(r => r.Launch(9)).Returns((RunSession?)null);

        var (status, body) = Decode(_commands.Run(9).Result!);

        status.Should().Be(409);
        body.GetProperty("success").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void Run_And_Stop_Endpoints_On_Launched_Session()
    {
        var projectId = CreateProject("ctl-run");
        var commandId = CreateCommand(projectId, "dev");

        _runner.Setup(r => r.Launch(commandId)).Returns(new RunSession
        {
            CommandId = commandId, ProjectId = projectId, CommandName = "dev", Pid = 5150, Origin = "Launched"
        });
        var ran = Decode(_commands.Run(commandId).Result!);
        ran.Status.Should().Be(200);
        ran.Body.GetProperty("session").GetProperty("pid").GetInt32().Should().Be(5150);

        // PILOT-087：停止三态契约——stopped→200、already-stopped→200（成功体，不算失败）、failed→409
        _runner.Setup(r => r.Stop(commandId)).Returns(StopResult.Stopped(5150));
        var stopped = Decode(_commands.Stop(commandId).Result!);
        stopped.Status.Should().Be(200);
        stopped.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        stopped.Body.GetProperty("outcome").GetString().Should().Be("stopped");

        _runner.Setup(r => r.Stop(commandId)).Returns(StopResult.AlreadyStopped(0, "该命令没有存活的会话"));
        var again = Decode(_commands.Stop(commandId).Result!);
        again.Status.Should().Be(200);
        again.Body.GetProperty("outcome").GetString().Should().Be("already-stopped");
        again.Body.GetProperty("success").GetBoolean().Should().BeTrue();

        _runner.Setup(r => r.Stop(commandId)).Returns(StopResult.Failed(5150, "拒绝访问"));
        var failedStop = Decode(_commands.Stop(commandId).Result!);
        failedStop.Status.Should().Be(409);
        failedStop.Body.GetProperty("success").GetBoolean().Should().BeFalse();
        failedStop.Body.GetProperty("outcome").GetString().Should().Be("failed");
        failedStop.Body.GetProperty("message").GetString().Should().Contain("拒绝访问");

        _runner.Setup(r => r.Current()).Returns(new List<RunSession>());
        StatusOf(_runs.ListRuns()).Should().Be(200);

        _runner.Setup(r => r.CheckAndMerge()).Returns(new List<RunSession>());
        var checkedRuns = Decode(_runs.Check().Result!);
        checkedRuns.Status.Should().Be(200);
        checkedRuns.Body.GetProperty("total").GetInt32().Should().Be(0);

        // PILOT-087：外部进程停止同样三态
        _runner.Setup(r => r.StopExternal(4321)).Returns(StopResult.Stopped(4321));
        var extStopped = Decode(_runs.StopExternal(4321).Result!);
        extStopped.Status.Should().Be(200);
        extStopped.Body.GetProperty("outcome").GetString().Should().Be("stopped");

        _runner.Setup(r => r.StopExternal(4321)).Returns(StopResult.AlreadyStopped(4321, "进程已不在运行"));
        var extAgain = Decode(_runs.StopExternal(4321).Result!);
        extAgain.Status.Should().Be(200);
        extAgain.Body.GetProperty("outcome").GetString().Should().Be("already-stopped");

        _runner.Setup(r => r.StopExternal(4321)).Returns(StopResult.Failed(4321, "拒绝访问"));
        StatusOf(_runs.StopExternal(4321)).Should().Be(409);
    }

    [Fact]
    public void GitBranch_Endpoints_Map_Service_Results()
    {
        // 需求 04-git-branches 端点矩阵：成功 200+data；Conflict 409；Invalid 400；
        // GitUnavailable 设计内不可用 → 200 + success=false（同状态栏口径）
        var branches = new Mock<IGitBranchService>();
        var controller = new ProjectsController(
            new Mock<IProjectService>().Object, new Mock<IGitStatusService>().Object, branches.Object, new Mock<IGitRemoteService>().Object);

        branches.Setup(b => b.ListBranches(1)).Returns(SemsResult<GitBranchListData>.Ok(
            new GitBranchListData
            {
                Branches = [new GitBranchInfo { Name = "main", Current = true, Head = "abc1234" }],
            }));
        var list = Decode(controller.GetGitBranches(1).Result);
        list.Status.Should().Be(200);
        list.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        list.Body.GetProperty("data").GetProperty("branches")[0].GetProperty("name").GetString().Should().Be("main");

        branches.Setup(b => b.CreateBranch(1, "dup", It.IsAny<bool>()))
            .Returns(SemsResult<GitBranchListData>.Fail(SemsOpStatus.Conflict, "分支已存在：创建分支失败，目标分支名已被占用。"));
        Decode(controller.CreateGitBranch(1, new GitBranchCreateRequest { Name = "dup" }).Result)
            .Status.Should().Be(409);

        branches.Setup(b => b.DeleteBranch(1, ""))
            .Returns(SemsResult<GitBranchListData>.Fail(SemsOpStatus.Invalid, "分支名不能为空"));
        Decode(controller.DeleteGitBranch(1, "").Result).Status.Should().Be(400);

        branches.Setup(b => b.SwitchBranch(1, "x"))
            .Returns(SemsResult<GitBranchListData>.Fail(SemsOpStatus.GitUnavailable, "该目录不是 Git 仓库，无法查看变更。"));
        var unavail = Decode(controller.SwitchGitBranch(1, new GitBranchSwitchRequest { Name = "x" }).Result);
        unavail.Status.Should().Be(200);
        unavail.Body.GetProperty("success").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void GitBranchCommits_Endpoint_Maps_Service_Results()
    {
        // 需求 04 追加：GET /git/branches/commits 端点矩阵 ——
        // 成功 200+data(commits/hasMore)；分支不存在 404；非法名 400；设计内不可用 200+success=false
        var branches = new Mock<IGitBranchService>();
        var controller = new ProjectsController(
            new Mock<IProjectService>().Object, new Mock<IGitStatusService>().Object, branches.Object, new Mock<IGitRemoteService>().Object);

        branches.Setup(b => b.ListCommits(1, "main", 0, 50)).Returns(SemsResult<GitCommitListData>.Ok(
            new GitCommitListData
            {
                Commits =
                [
                    new GitCommitInfo
                    {
                        Sha = "a1b2c3d", Author = "t",
                        Date = "2026-12-02T10:00:00+08:00", Subject = "feat: 页签化",
                    },
                ],
                HasMore = true,
            }));
        var page = Decode(controller.GetGitBranchCommits(1, "main", 0, 50).Result);
        page.Status.Should().Be(200);
        page.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        var data = page.Body.GetProperty("data");
        data.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        var first = data.GetProperty("commits")[0];
        first.GetProperty("sha").GetString().Should().Be("a1b2c3d");
        first.GetProperty("subject").GetString().Should().Be("feat: 页签化");

        branches.Setup(b => b.ListCommits(1, "nope", 0, 50))
            .Returns(SemsResult<GitCommitListData>.Fail(SemsOpStatus.NotFound, "分支不存在：读取提交历史失败（nope）。"));
        Decode(controller.GetGitBranchCommits(1, "nope", 0, 50).Result).Status.Should().Be(404);

        branches.Setup(b => b.ListCommits(1, "bad name", 0, 50))
            .Returns(SemsResult<GitCommitListData>.Fail(SemsOpStatus.Invalid, "分支名包含非法字符"));
        Decode(controller.GetGitBranchCommits(1, "bad name", 0, 50).Result).Status.Should().Be(400);

        branches.Setup(b => b.ListCommits(1, "main", 50, 50))
            .Returns(SemsResult<GitCommitListData>.Fail(SemsOpStatus.GitUnavailable, "该目录不是 Git 仓库，无法查看变更。"));
        var unavail = Decode(controller.GetGitBranchCommits(1, "main", 50, 50).Result);
        unavail.Status.Should().Be(200);
        unavail.Body.GetProperty("success").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public void GitRemote_Endpoints_Map_Service_Results()
    {
        // 需求 05-git-remote 三端点矩阵（前端 gitApi.ts:172-182 完全依赖该形状）：
        // 成功 200 + { success:true, data }；设计内不可用 200 + { success:false, message }（无 data）；
        // 项目不存在 404；远端领先 / 本地远端分叉被拒 409。
        var remote = new Mock<IGitRemoteService>();
        var controller = new ProjectsController(
            new Mock<IProjectService>().Object, new Mock<IGitStatusService>().Object,
            new Mock<IGitBranchService>().Object, remote.Object);

        var fresh = new GitStatusData
        {
            IsGitRepo = true, Branch = "main", Head = "1234567",
            Upstream = "origin/main", Ahead = 0, Behind = 0,
        };
        remote.Setup(r => r.Fetch(1)).Returns(SemsResult<GitStatusData>.Ok(fresh));
        remote.Setup(r => r.Push(1)).Returns(SemsResult<GitStatusData>.Ok(fresh));
        remote.Setup(r => r.Pull(1)).Returns(SemsResult<GitStatusData>.Ok(fresh));

        var fetch = Decode(controller.FetchGit(1).Result);
        fetch.Status.Should().Be(200);
        fetch.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        fetch.Body.GetProperty("data").GetProperty("branch").GetString().Should().Be("main");

        var push = Decode(controller.PushGit(1).Result);
        push.Status.Should().Be(200);
        push.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        push.Body.GetProperty("data").GetProperty("upstream").GetString().Should().Be("origin/main");

        var pull = Decode(controller.PullGit(1).Result);
        pull.Status.Should().Be(200);
        pull.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        pull.Body.GetProperty("data").GetProperty("branch").GetString().Should().Be("main");

        // 设计内不可用（非 git 仓库 / 未装 git / 无远端 / 网络失败）→ 200 + success=false + 可读原因，且**不带 data**
        remote.Setup(r => r.Fetch(2))
            .Returns(SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable, "该目录不是 Git 仓库，无法获取远端状态。"));
        var unavailable = Decode(controller.FetchGit(2).Result);
        unavailable.Status.Should().Be(200);
        unavailable.Body.GetProperty("success").GetBoolean().Should().BeFalse();
        unavailable.Body.GetProperty("message").GetString().Should().Contain("不是 Git 仓库");
        unavailable.Body.TryGetProperty("data", out _).Should().BeFalse();

        // 项目不存在 → 404
        remote.Setup(r => r.Push(3))
            .Returns(SemsResult<GitStatusData>.Fail(SemsOpStatus.NotFound, "项目不存在：推送失败（3）。"));
        var notFound = Decode(controller.PushGit(3).Result);
        notFound.Status.Should().Be(404);
        notFound.Body.GetProperty("success").GetBoolean().Should().BeFalse();
        notFound.Body.GetProperty("message").GetString().Should().Contain("项目不存在");

        // 远端领先 → 推送被拒 409（前端据此引导先拉取）
        remote.Setup(r => r.Push(4)).Returns(SemsResult<GitStatusData>.Fail(
            SemsOpStatus.Conflict, "推送被拒绝：远端有本地没有的新提交。请先拉取（Pull）合并后再推送。"));
        var conflict = Decode(controller.PushGit(4).Result);
        conflict.Status.Should().Be(409);
        conflict.Body.GetProperty("success").GetBoolean().Should().BeFalse();
        conflict.Body.GetProperty("message").GetString().Should().Contain("推送被拒绝");

        // 本地与远端分叉 → 拉取被拒 409（本面板不产生合并提交）
        remote.Setup(r => r.Pull(5)).Returns(SemsResult<GitStatusData>.Fail(
            SemsOpStatus.Conflict, "拉取被拒绝：本地与远端已分叉，本面板不做合并提交。"));
        var pullConflict = Decode(controller.PullGit(5).Result);
        pullConflict.Status.Should().Be(409);
        pullConflict.Body.GetProperty("success").GetBoolean().Should().BeFalse();
        pullConflict.Body.GetProperty("message").GetString().Should().Contain("分叉");
    }

    [Fact]
    public void GitRemote_Endpoints_Keep_Route_Prefix_And_Method()
    {
        // 前端 gitApi.ts 的 fetch/push/pull 完全依赖「POST /api/projects/{id}/git/{fetch|push|pull}」这一形状：
        // 路由前缀、参数约束或 HTTP 方法任一改动，前端立刻 404 且无提示 → 这里把路由形状钉死。
        typeof(ProjectsController).GetCustomAttribute<RouteAttribute>()!.Template
            .Should().Be("api/[controller]", "控制器级路由前缀不得改动");

        var cases = new[]
        {
            (Method: nameof(ProjectsController.FetchGit), Op: "fetch"),
            (Method: nameof(ProjectsController.PushGit), Op: "push"),
            (Method: nameof(ProjectsController.PullGit), Op: "pull"),
        };

        foreach (var (method, op) in cases)
        {
            var mi = typeof(ProjectsController).GetMethod(method);
            mi.Should().NotBeNull($"{method} 端点应存在");
            var post = mi!.GetCustomAttribute<HttpPostAttribute>();
            post.Should().NotBeNull($"{method} 必须是 POST（前端用 apiPost）");
            post!.Template.Should().Be("{id:int}/git/" + op, $"{method} 的路由模板不得改动");

            // 控制器前缀 + 方法模板拼出的实际路径 = 前端硬编码的路径
            var composed = "api/projects/" + post.Template.Replace("{id:int}", "{id}");
            composed.Should().Be("api/projects/{id}/git/" + op);
        }
    }

    [Fact]
    public void Git_Endpoints_Carry_RefreshFailed_Flag_And_Keep_Old_Shape()
    {
        // S4 写与读解耦：写成功但状态回读失败 → 仍 200 + success=true，附 refreshFailed / refreshMessage；
        // 旧字段（success / data）形状不变——前端 gitApi.ts 现有解析（解封 data）不受影响。
        var branches = new Mock<IGitBranchService>();
        branches.Setup(b => b.CreateBranch(1, "dev", It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(SemsResult<GitBranchListData>.OkWithRefreshFailure(
                new GitBranchListData
                {
                    Branches = [],
                    RefreshFailed = true,
                    RefreshMessage = "已创建分支，但状态刷新失败：git 列表回读失败。",
                },
                "已创建分支，但状态刷新失败：git 列表回读失败。"));
        var controller = new ProjectsController(
            new Mock<IProjectService>().Object, new Mock<IGitStatusService>().Object,
            branches.Object, new Mock<IGitRemoteService>().Object);

        var body = Decode(controller.CreateGitBranch(1, new GitBranchCreateRequest { Name = "dev" }).Result);

        body.Status.Should().Be(200);
        body.Body.GetProperty("success").GetBoolean().Should().BeTrue();
        body.Body.GetProperty("refreshFailed").GetBoolean().Should().BeTrue();
        body.Body.GetProperty("refreshMessage").GetString().Should().Contain("状态刷新失败");
        // data 仍在且形状合法（旧前端解析路径不受影响）
        body.Body.GetProperty("data").GetProperty("branches").GetArrayLength().Should().Be(0);
        body.Body.GetProperty("data").GetProperty("refreshFailed").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public void All_Endpoints_Return_503_When_Seam_Unavailable()
    {
        var emptyCtx = new Mock<IContext>();
        var service = new ProjectService(emptyCtx.Object, _runner.Object);
        var controller = new ProjectsController(service, new Mock<IGitStatusService>().Object, new Mock<IGitBranchService>().Object, new Mock<IGitRemoteService>().Object);
        var commandController = new ProjectCommandsController(service, _runner.Object);

        Decode(controller.Register(new ProjectRegisterRequest { Root = CreateProjectDir("deg") }).Result!)
            .Status.Should().Be(503);
        Decode(controller.Update(1, new ProjectUpdate { Name = "x" }).Result!).Status.Should().Be(503);
        Decode(controller.Remove(1).Result!).Status.Should().Be(503);
        Decode(commandController.GetCommands(1).Result!).Status.Should().Be(503);
        Decode(commandController.AddCommand(1, new RunCommandInfo { Name = "n", Script = "s" }).Result!)
            .Status.Should().Be(503);
        Decode(commandController.UpdateCommand(1, new RunCommandUpdate { Name = "n" }).Result!).Status.Should().Be(503);
        Decode(commandController.DeleteCommand(1).Result!).Status.Should().Be(503);

        // 列表与计数走降级（空数据 200），browse 不依赖接缝仍 200
        var list = Decode(controller.GetAll().Result!);
        list.Status.Should().Be(200);
        list.Body.GetProperty("total").GetInt32().Should().Be(0);
        Decode(controller.Browse(null).Result!).Status.Should().Be(200);
    }
}
