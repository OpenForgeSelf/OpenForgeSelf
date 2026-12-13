using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.Sems.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ForgeSelf.Api.Plugins.Sems.Controllers;

/// <summary>
/// sems 项目控制器：项目列表 / 计数 / 档案编辑 / **插件内部登记** / **移除** / 目录浏览 / **Git 状态（只读）** / **Git 远端同步**。
/// 数据源为宿主级 <see cref="IProjectRegistry"/> 接缝（L1 契约），但本控制器**不直连接缝**——
/// 一律经 <see cref="IProjectService"/>（sems 业务唯一落点），与对外 MCP 工具共用同一实现。
/// 全部管理端点挂 ApiKeyPolicy 鉴权（count 公开供首页统计）。
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize("ApiKeyPolicy")]
public class ProjectsController : ControllerBase
{
    private readonly IProjectService _projects;
    private readonly IGitStatusService _git;
    private readonly IGitBranchService _branches;
    private readonly IGitRemoteService _remote;

    public ProjectsController(
        IProjectService projects, IGitStatusService git, IGitBranchService branches, IGitRemoteService remote)
    {
        _projects = projects;
        _git = git;
        _branches = branches;
        _remote = remote;
    }

    /// <summary>项目列表（按最近活动倒序，含每项目命令概要）。</summary>
    [HttpGet]
    public ActionResult<object> GetAll()
    {
        var list = _projects.GetProjects();
        return Ok(new { success = true, total = list.Count, projects = list });
    }

    /// <summary>项目总数（首页统计卡，公开）。</summary>
    [HttpGet("count")]
    [AllowAnonymous]
    public ActionResult<object> GetCount()
    {
        return Ok(new { success = true, total = _projects.Count });
    }

    /// <summary>
    /// 在 sems 内部登记一个项目（来源 manual）：给定已存在的目录绝对路径即可，
    /// 不依赖任何其他插件的动作。Root 已存在时只刷新活跃时间，不覆写用户已编辑的档案。
    /// </summary>
    [HttpPost]
    public ActionResult<object> Register([FromBody] ProjectRegisterRequest request)
    {
        if (request == null)
            return BadRequest(new { success = false, message = "请求体不能为空" });

        var result = _projects.Register(request.Root, request.Name);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        return Ok(new { success = true, project = result.Data });
    }

    /// <summary>档案编辑（Name/Type/Description/Tags）。</summary>
    [HttpPut("{id:int}")]
    public ActionResult<object> Update(int id, [FromBody] ProjectUpdate update)
    {
        var result = _projects.UpdateProject(id, update);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        return Ok(new { success = true });
    }

    /// <summary>
    /// 移除项目档案（级联删除其运行命令）。<b>只删档案，不触碰磁盘目录与文件</b>；
    /// 项目仍有存活运行会话时返回 409 且不做任何数据变更。
    /// </summary>
    [HttpDelete("{id:int}")]
    public ActionResult<object> Remove(int id)
    {
        var result = _projects.RemoveProject(id);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        return Ok(new { success = true });
    }

    /// <summary>
    /// 目录浏览（供「添加项目」选目录）：省略 path 列举本机驱动器，否则列该目录的直接子目录。
    /// 只读、不列文件、不递归。
    /// </summary>
    [HttpGet("browse")]
    public ActionResult<object> Browse([FromQuery] string? path)
    {
        var result = _projects.Browse(path);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        var listing = result.Data!;
        return Ok(new
        {
            success = true,
            path = listing.Path,
            parent = listing.Parent,
            directories = listing.Directories
        });
    }

    /// <summary>
    /// 项目 Git 工作区状态（只读，需求 03-git-panel）：恰两组（更改/暂存的更改）+ 各自目录树，上限 500 条。
    /// 非 git 仓库 / 未装 git / 超时是设计内结果：HTTP 200 + success=false + 可读原因（G-AC1.2 / G-AC9.x）。
    /// </summary>
    [HttpGet("{id:int}/git/status")]
    public ActionResult<object> GetGitStatus(int id)
    {
        var result = _git.GetStatus(id);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        return Ok(new { success = true, data = result.Data });
    }

    /// <summary>
    /// 本地分支列表（需求 04-git-branches）：标识当前分支；空仓库返回空列表。
    /// 非 git 仓库 / 未装 git / 超时仍是设计内不可用：HTTP 200 + success=false + 可读原因。
    /// </summary>
    [HttpGet("{id:int}/git/branches")]
    public ActionResult<object> GetGitBranches(int id)
    {
        return BranchResult(_branches.ListBranches(id));
    }

    /// <summary>
    /// 创建本地分支（可选 checkout=true 创建后立即切换）。成功返回刷新后的分支列表。
    /// 写成功但列表回读失败时仍返回 200 + success=true，并带 refreshFailed / refreshMessage（S4 写与读解耦）。
    /// </summary>
    [HttpPost("{id:int}/git/branches")]
    public ActionResult<object> CreateGitBranch(int id, [FromBody] GitBranchCreateRequest? request)
    {
        return BranchResult(_branches.CreateBranch(id, request?.Name ?? string.Empty, request?.Checkout ?? false, Actor()));
    }

    /// <summary>切换分支（git switch）。成功返回刷新后的分支列表。</summary>
    [HttpPost("{id:int}/git/branches/switch")]
    public ActionResult<object> SwitchGitBranch(int id, [FromBody] GitBranchSwitchRequest? request)
    {
        return BranchResult(_branches.SwitchBranch(id, request?.Name ?? string.Empty, Actor()));
    }

    /// <summary>
    /// 删除本地分支（git branch -d，安全删除；当前分支与未合并分支会被拒绝并给中文原因）。
    /// 分支名可含 <c>/</c>（如 feature/x），故走 query 参数而非路由段。
    /// </summary>
    [HttpDelete("{id:int}/git/branches")]
    public ActionResult<object> DeleteGitBranch(int id, [FromQuery] string? name)
    {
        return BranchResult(_branches.DeleteBranch(id, name ?? string.Empty, Actor()));
    }

    /// <summary>
    /// 某分支的提交分页（需求 04-git-branches 追加）：从新到旧，默认每批 50 条；
    /// hasMore=true 时界面显示「更多」，下一次请求带 skip += 已加载条数。
    /// 分支不存在 → 404 + 中文原因；非 git 仓库等设计内不可用 → 200 + success=false。
    /// </summary>
    [HttpGet("{id:int}/git/branches/commits")]
    public ActionResult<object> GetGitBranchCommits(
        int id, [FromQuery] string? name, [FromQuery] int skip = 0, [FromQuery] int take = GitCommits.DefaultPageSize)
    {
        var result = _branches.ListCommits(id, name ?? string.Empty, skip, take);
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        return Ok(new { success = true, data = result.Data });
    }

    /// <summary>
    /// Git 远端获取（需求 05-git-remote）：git fetch 刷新远端认知，不改本地分支与工作区；
    /// 成功返回刷新后的状态（ahead/behind 即为新鲜值）。
    /// 非 git 仓库 / 未装 git / 无远端 / 网络失败是设计内结果：200 + success=false + 可读原因。
    /// </summary>
    [HttpPost("{id:int}/git/fetch")]
    public ActionResult<object> FetchGit(int id)
    {
        return GitOpResult(_remote.Fetch(id, Actor()));
    }

    /// <summary>
    /// Git 推送（需求 05-git-remote）：推送当前分支；未设置上游时自动 push -u origin HEAD（对标 VS Code publish）。
    /// 远端领先被拒 → 409 + 中文引导先拉取；认证失败/无远端 → 200 + success=false + 可读原因。
    /// </summary>
    [HttpPost("{id:int}/git/push")]
    public ActionResult<object> PushGit(int id)
    {
        return GitOpResult(_remote.Push(id, Actor()));
    }

    /// <summary>
    /// Git 拉取（需求 05-git-remote）：git pull --ff-only 仅快进合并；
    /// 本地远端分叉被拒 → 409 + 中文引导，本面板不产生合并提交。
    /// </summary>
    [HttpPost("{id:int}/git/pull")]
    public ActionResult<object> PullGit(int id)
    {
        return GitOpResult(_remote.Pull(id, Actor()));
    }

    /// <summary>远端操作统一出口：成功返回刷新后的 Git 状态（与 GET status 同契约）。</summary>
    private ActionResult<object> GitOpResult(SemsResult<GitStatusData> result)
    {
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        // S4 写与读解耦：写成功但状态回读失败 → 仍 200 + success=true，
        // 附 refreshFailed / refreshMessage（前端据此单独刷新一次面板；旧字段形状不变，向后兼容）。
        return Ok(new
        {
            success = true,
            data = result.Data,
            refreshFailed = result.RefreshFailed,
            refreshMessage = result.RefreshMessage,
        });
    }

    /// <summary>分支操作统一出口（形状同 <see cref="GitOpResult"/>）。</summary>
    private ActionResult<object> BranchResult(SemsResult<GitBranchListData> result)
    {
        if (!result.Success)
            return StatusCode(result.StatusCode, new { success = false, message = result.Error });

        // S4 写与读解耦：写成功但列表回读失败 → 仍 200 + success=true，附 refreshFailed / refreshMessage。
        return Ok(new
        {
            success = true,
            data = result.Data,
            refreshFailed = result.RefreshFailed,
            refreshMessage = result.RefreshMessage,
        });
    }

    /// <summary>
    /// 操作人标识（写操作审计留痕用）：宿主当前只有 API 密钥身份体系，
    /// 取鉴权票据里的密钥名（KeyName）；无票据时返回 null（服务层记「未提供调用方身份」）。
    /// </summary>
    private string? Actor()
    {
        var principal = HttpContext?.User;
        if (principal == null) return null;
        return principal.FindFirst("KeyName")?.Value ?? principal.Identity?.Name;
    }
}

/// <summary>分支创建请求（需求 04-git-branches）。</summary>
public class GitBranchCreateRequest
{
    /// <summary>新分支名（服务端做 check-ref-format 子集校验）。</summary>
    public string? Name { get; set; }

    /// <summary>true = 创建后立即切换到该分支。</summary>
    public bool? Checkout { get; set; }
}

/// <summary>分支切换请求。</summary>
public class GitBranchSwitchRequest
{
    /// <summary>目标分支名（必须已存在）。</summary>
    public string? Name { get; set; }
}

/// <summary>项目登记请求（sems 内部添加项目）。</summary>
public class ProjectRegisterRequest
{
    /// <summary>项目根目录绝对路径（必须已存在）。</summary>
    public string Root { get; set; } = string.Empty;

    /// <summary>显示名（可选；留空取目录名）。</summary>
    public string? Name { get; set; }
}
