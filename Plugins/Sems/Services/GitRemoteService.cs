using System.Diagnostics;
using ForgeSelf.Abstractions;
using Microsoft.Extensions.Logging;

namespace ForgeSelf.Api.Plugins.Sems.Services;

/// <summary>
/// push 首推两步逻辑的纯函数出口（需求 05-git-remote）：先裸 push；
/// 仅当失败原因是「分支未设置上游」时，才用 <c>push -u origin HEAD</c> 重试
/// （对标 VS Code 的 publish branch；HEAD 解析为当前分支名，不盲改已配置的其它上游）。
/// 抽成纯函数便于单测直锁这条决策边界。
/// </summary>
public static class GitRemoteOps
{
    /// <summary>应重试设置上游时返回重试参数数组；否则返回 null（按普通失败分类）。</summary>
    public static string[]? NextPushArgs(string? stderr) =>
        stderr != null && stderr.Contains("has no upstream branch", StringComparison.OrdinalIgnoreCase)
            ? new[] { "push", "-u", "origin", "HEAD" }
            : null;
}

/// <summary>远端操作（fetch/push/pull）错误分类：git stderr → (状态, 中文说明)。HTTP 消费面共用，单测可直测。</summary>
public static class GitRemoteErrors
{
    /// <summary>
    /// 网络不可达类文案（S10）：<c>unable to access</c> / <c>could not read from remote repository</c> 归此类。
    /// 该类**不携带原始 stderr**——远端 URL 常内嵌凭据（<c>https://user:token@host/x.git</c>），
    /// git 的原文含整条 URL，原样回显等于把凭据送进响应体与浏览器 DevTools。
    /// </summary>
    public const string NetworkUnreachableMessage =
        "远端不可达或凭据被拒：请确认网络连通、仓库地址正确，并在终端对该仓库完成一次 git fetch/push（缓存凭据）后重试。";

    /// <summary>
    /// 把 git stderr 分类为 (status, 中文说明)；未识别的错误兜底为 GitUnavailable +
    /// <c>git {op} 执行失败（退出码 {exit}）：{脱敏首行}</c>（脱敏见 <see cref="GitErrorSanitizer"/>）。
    /// </summary>
    public static (SemsOpStatus Status, string Message) Classify(string operation, string? stderr, int? exitCode = null)
    {
        var detail = (stderr ?? string.Empty).Trim();

        if (detail.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable, GitStatusText.Describe("not-a-repo", null));
        // Execute 超时给的可读文案已含上限秒数，直接透传（脱敏仅兜底，不改可读文案）
        if (detail.Contains("git 执行超时", StringComparison.Ordinal))
            return (SemsOpStatus.GitUnavailable, GitErrorSanitizer.Sanitize(detail));
        if (detail.Contains("Not possible to fast-forward", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("divergent branches", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "本地与远端历史分叉，无法快进合并。请在终端处理（git pull 或 rebase）后再试，本面板不会产生合并提交。");
        if (detail.Contains("rejected", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("non-fast-forward", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "推送被拒绝：远端有本地没有的新提交。请先拉取（Pull）合并后再推送。");
        if (detail.Contains("would be overwritten", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("Your local changes", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "工作区有未提交改动会被覆盖，请先提交或暂存（可在「改动」页签查看）后再试。");
        if (detail.Contains("has no upstream branch", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("no tracking information", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "当前分支未设置上游分支：推送会自动以 origin 为上游；拉取请先推送一次，或在终端执行 git branch --set-upstream-to。");
        if (detail.Contains("No configured push destination", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("No remote repository specified", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("does not appear to be a git repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.NotFound,
                "未配置远端仓库或远端不可达：请确认已 git remote add origin <仓库地址>，且当前网络可达。");
        if (detail.Contains("could not read Username", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("terminal prompts disabled", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("Permission denied", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable,
                "远端认证失败：请在终端对该仓库完成一次 git fetch/push（缓存凭据）后重试。");
        // 网络不可达：git 原文含整条远端 URL（可能内嵌凭据）→ 只回分类文案，不回显原文
        if (detail.Contains("unable to access", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("could not read from remote repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable, NetworkUnreachableMessage);
        if (detail.Contains("Couldn't find remote ref", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.NotFound, "远端上找不到对应分支，可能尚未推送过。");
        return (SemsOpStatus.GitUnavailable, GitErrorSanitizer.FallbackMessage(operation, exitCode, stderr));
    }
}

/// <summary>
/// Git 远端同步服务（需求 05-git-remote）：fetch / push / pull --ff-only。
/// 全部经 git CLI 参数列表传递（不经 shell 拼接，沿用 03-git-panel G-AC8.3 口径）；
/// 操作成功后回读项目 Git 状态（ahead/behind 即为新鲜值），前端一次拿全（与分支服务「操作后回读列表」同型）。
/// 网络类子进程注入 GIT_TERMINAL_PROMPT=0 防凭据终端提示挂起（凭据管理器弹窗不受影响）；
/// git 级不可用与状态栏同型：GitUnavailable → HTTP 200 + success=false + 可读原因。
/// </summary>
public interface IGitRemoteService
{
    /// <summary>fetch：刷新远端认知（不改动本地分支与工作区）。</summary>
    SemsResult<GitStatusData> Fetch(int projectId, string? actor = null, CancellationToken cancellationToken = default);

    /// <summary>push：推送当前分支；未设置上游时自动 push -u origin HEAD（对标 VS Code publish）。</summary>
    SemsResult<GitStatusData> Push(int projectId, string? actor = null, CancellationToken cancellationToken = default);

    /// <summary>pull --ff-only：仅快进合并；本地远端分叉时被拒并给中文引导，不产生合并提交。</summary>
    SemsResult<GitStatusData> Pull(int projectId, string? actor = null, CancellationToken cancellationToken = default);
}

public class GitRemoteService : IGitRemoteService
{
    /// <summary>fetch/pull 默认超时（秒）：网络操作放宽（大仓 / 慢网）。</summary>
    public const int DefaultNetworkTimeoutSeconds = 60;

    /// <summary>push 默认超时（秒）：大仓推送 + 凭据管理器可能的人工输密码窗口。</summary>
    public const int DefaultPushTimeoutSeconds = 120;

    private readonly IProjectService _projects;
    private readonly IGitStatusService _status;
    private readonly TimeSpan _networkTimeout;
    private readonly TimeSpan _pushTimeout;
    private readonly IGitCommandRunner _runner;
    private readonly ILogger<GitRemoteService>? _logger;

    public GitRemoteService(
        IProjectService projects,
        IGitStatusService status,
        TimeSpan? networkTimeout = null,
        TimeSpan? pushTimeout = null,
        ILogger<GitRemoteService>? logger = null,
        IGitCommandRunner? runner = null)
    {
        _projects = projects;
        _status = status;
        _networkTimeout = networkTimeout ?? TimeSpan.FromSeconds(DefaultNetworkTimeoutSeconds);
        _pushTimeout = pushTimeout ?? TimeSpan.FromSeconds(DefaultPushTimeoutSeconds);
        _logger = logger;
        _runner = runner ?? new GitCommandRunner();
    }

    /// <inheritdoc />
    public SemsResult<GitStatusData> Fetch(int projectId, string? actor = null, CancellationToken cancellationToken = default) =>
        Guard(() => WithRoot(projectId, root => RunGit(root, projectId, new[] { "fetch" }, "fetch", _networkTimeout, actor, cancellationToken)), projectId);

    /// <inheritdoc />
    public SemsResult<GitStatusData> Push(int projectId, string? actor = null, CancellationToken cancellationToken = default) =>
        Guard(() => WithRoot(projectId, root => RunPush(root, projectId, actor, cancellationToken)), projectId);

    /// <inheritdoc />
    public SemsResult<GitStatusData> Pull(int projectId, string? actor = null, CancellationToken cancellationToken = default) =>
        Guard(() => WithRoot(projectId, root => RunGit(root, projectId, new[] { "pull", "--ff-only" }, "pull", _networkTimeout, actor, cancellationToken)), projectId);

    /// <summary>
    /// 服务层统一兜底（S8 异常逃逸）：任何未预期异常都转成「HTTP 200 + success=false + 中文原因」，
    /// 绝不逃出服务层——宿主无全局异常中间件，逃出去就是生产 500 空响应体。
    /// </summary>
    private SemsResult<T> Guard<T>(Func<SemsResult<T>> action, int projectId)
    {
        try
        {
            return action();
        }
        catch (OperationCanceledException)
        {
            _logger?.LogWarning("Sems Git 远端操作被取消：项目 {ProjectId}", projectId);
            return SemsResult<T>.Fail(SemsOpStatus.GitUnavailable, GitBranchService.CancelledMessage);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Sems Git 远端操作异常：项目 {ProjectId}", projectId);
            return SemsResult<T>.Fail(SemsOpStatus.GitUnavailable,
                $"服务内部异常（{ex.GetType().Name}）：{GitErrorSanitizer.Sanitize(ex.Message)}。请稍后重试或查看宿主日志。");
        }
    }

    /// <summary>项目 id → 根目录；项目不存在 / 目录不可达不尝试执行 git（与分支服务同型）。</summary>
    private SemsResult<GitStatusData> WithRoot(int projectId, Func<string, SemsResult<GitStatusData>> action)
    {
        // N+1 修复（S8）：按 id 直取项目（单条查询），不再走 GetProjects 全表 + 每项目一次 GetCommands
        var project = _projects.GetProject(projectId);
        if (project == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.NotFound,
                $"项目 id={projectId} 不存在，请先在 sems 登记项目");
        if (!Directory.Exists(project.Root))
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable,
                $"项目目录不可达：{GitErrorSanitizer.Sanitize(project.Root)}");
        return action(project.Root);
    }

    /// <summary>
    /// 执行 git 操作；成功后回读状态；失败按 GitRemoteErrors 分类（不抛）。
    /// <b>写与读解耦（S4）</b>：远端已更新 / 本地已快进后，状态回读失败<b>不改变</b>成败语义——
    /// 改为「成功 + refreshFailed 提示」，面板刷新交给前端单独触发。
    /// </summary>
    private SemsResult<GitStatusData> RunGit(
        string root, int projectId, string[] args, string operation, TimeSpan timeout,
        string? actor, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var exec = _runner.Run(root, args, timeout, cancellationToken);
        if (exec.Status != GitExecStatus.Completed)
        {
            var (status, message) = DescribeExecFailure(operation, exec);
            Audit(actor, operation, projectId, false, sw.ElapsedMilliseconds, message);
            return SemsResult<GitStatusData>.Fail(status, message);
        }
        if (exec.ExitCode != 0)
        {
            var (status, message) = GitRemoteErrors.Classify(operation, exec.Stderr, exec.ExitCode);
            Audit(actor, operation, projectId, false, sw.ElapsedMilliseconds, message);
            return SemsResult<GitStatusData>.Fail(status, message);
        }

        // 写已落地：状态回读失败不改写成败语义（只附提示）
        var refreshed = _status.GetStatus(projectId);
        if (!refreshed.Success)
        {
            var hint = $"已{operation}，但状态刷新失败：{refreshed.Error}。请手动刷新 Git 状态后确认。";
            Audit(actor, operation, projectId, true, sw.ElapsedMilliseconds, $"回读失败（写已落地）：{refreshed.Error}");
            return SemsResult<GitStatusData>.OkWithRefreshFailure(UnknownStatus(), hint);
        }

        Audit(actor, operation, projectId, true, sw.ElapsedMilliseconds, null);
        return refreshed;
    }

    /// <summary>push 两步：先裸推；失败且原因为「无上游」时自动 push -u origin HEAD 重试（首次发布分支）。</summary>
    private SemsResult<GitStatusData> RunPush(string root, int projectId, string? actor, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var exec = _runner.Run(root, new[] { "push" }, _pushTimeout, cancellationToken);
        if (exec.Status != GitExecStatus.Completed)
        {
            var (status, message) = DescribeExecFailure("push", exec);
            Audit(actor, "push", projectId, false, sw.ElapsedMilliseconds, message);
            return SemsResult<GitStatusData>.Fail(status, message);
        }
        if (exec.ExitCode != 0)
        {
            var retry = GitRemoteOps.NextPushArgs(exec.Stderr);
            if (retry != null)
                return RunGit(root, projectId, retry, "push", _pushTimeout, actor, cancellationToken);

            var (status, message) = GitRemoteErrors.Classify("push", exec.Stderr, exec.ExitCode);
            Audit(actor, "push", projectId, false, sw.ElapsedMilliseconds, message);
            return SemsResult<GitStatusData>.Fail(status, message);
        }

        // 写已落地：状态回读失败不改写成败语义（只附提示）
        var refreshed = _status.GetStatus(projectId);
        if (!refreshed.Success)
        {
            var hint = $"已push，但状态刷新失败：{refreshed.Error}。请手动刷新 Git 状态后确认。";
            Audit(actor, "push", projectId, true, sw.ElapsedMilliseconds, $"回读失败（写已落地）：{refreshed.Error}");
            return SemsResult<GitStatusData>.OkWithRefreshFailure(UnknownStatus(), hint);
        }

        Audit(actor, "push", projectId, true, sw.ElapsedMilliseconds, null);
        return refreshed;
    }

    /// <summary>
    /// 回读失败时的兜底状态：形状合法（两组空分组）、值全空——
    /// 前端据此知道「状态未知」而不是「无变更」，也不会因缺字段解析失败。
    /// </summary>
    private static GitStatusData UnknownStatus() => new()
    {
        IsGitRepo = true,
        Branch = null,
        Head = null,
        Upstream = null,
        Ahead = null,
        Behind = null,
        Groups =
        [
            new GitStatusGroup
            {
                Key = GitStatusGroupKeys.Unstaged, Label = GitStatusGroupKeys.UnstagedLabel,
                Count = 0, Tree = new List<GitTreeNode>(),
            },
            new GitStatusGroup
            {
                Key = GitStatusGroupKeys.Staged, Label = GitStatusGroupKeys.StagedLabel,
                Count = 0, Tree = new List<GitTreeNode>(),
            },
        ],
        Truncated = false,
    };

    /// <summary>子进程层失败 → (状态, 中文原因)：git 不存在 / 超时 / 取消 / 其它异常。</summary>
    private static (SemsOpStatus Status, string Message) DescribeExecFailure(string operation, GitExecResult exec) => exec.Status switch
    {
        GitExecStatus.GitMissing => (SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage),
        GitExecStatus.TimedOut => (SemsOpStatus.GitUnavailable, GitErrorSanitizer.Sanitize(exec.Stderr)),
        GitExecStatus.Cancelled => (SemsOpStatus.GitUnavailable, GitErrorSanitizer.Sanitize(exec.Stderr)),
        _ => (SemsOpStatus.GitUnavailable, $"git {operation} 执行异常：{GitErrorSanitizer.Sanitize(exec.Stderr)}"),
    };

    /// <summary>
    /// 远端写操作审计留痕（S8：写操作无留痕 → 不可追溯）。
    /// 字段：操作人 / 操作 / 项目 / 结果 / 耗时 / 原因；不记远端 URL 与绝对路径（S10 脱敏口径）。
    /// </summary>
    private void Audit(string? actor, string operation, int projectId, bool success, long elapsedMs, string? reason)
    {
        var line = $"Sems Git 远端写操作审计 | 操作人={(string.IsNullOrWhiteSpace(actor) ? "未提供调用方身份" : actor)}"
                 + $" | 操作={operation} | 项目={projectId} | 结果={(success ? "成功" : "失败")}"
                 + $" | 耗时={elapsedMs}ms | 备注={(string.IsNullOrWhiteSpace(reason) ? "-" : reason)}";
        GitAudit.Write(_logger, line);
    }
}
