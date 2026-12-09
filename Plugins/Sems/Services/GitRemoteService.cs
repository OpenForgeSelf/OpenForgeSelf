using System.Diagnostics;
using System.Text;
using ForgeSelf.Abstractions;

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
    /// <summary>把 git stderr 分类为 (status, 中文说明)；未识别的错误兜底为 GitUnavailable + 单行 stderr。</summary>
    public static (SemsOpStatus Status, string Message) Classify(string operation, string? stderr)
    {
        var detail = (stderr ?? string.Empty).Trim();
        var oneLine = detail.Length > 0 ? detail.ReplaceLineEndings(" ") : "未知错误";

        if (detail.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable, GitStatusText.Describe("not-a-repo", null));
        // Execute 超时给的可读文案已含上限秒数，直接透传
        if (detail.Contains("git 执行超时", StringComparison.Ordinal))
            return (SemsOpStatus.GitUnavailable, detail);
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
        if (detail.Contains("Couldn't find remote ref", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.NotFound, "远端上找不到对应分支，可能尚未推送过。");
        return (SemsOpStatus.GitUnavailable, $"git {operation}执行失败：{oneLine}");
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
    SemsResult<GitStatusData> Fetch(int projectId);

    /// <summary>push：推送当前分支；未设置上游时自动 push -u origin HEAD（对标 VS Code publish）。</summary>
    SemsResult<GitStatusData> Push(int projectId);

    /// <summary>pull --ff-only：仅快进合并；本地远端分叉时被拒并给中文引导，不产生合并提交。</summary>
    SemsResult<GitStatusData> Pull(int projectId);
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

    public GitRemoteService(
        IProjectService projects,
        IGitStatusService status,
        TimeSpan? networkTimeout = null,
        TimeSpan? pushTimeout = null)
    {
        _projects = projects;
        _status = status;
        _networkTimeout = networkTimeout ?? TimeSpan.FromSeconds(DefaultNetworkTimeoutSeconds);
        _pushTimeout = pushTimeout ?? TimeSpan.FromSeconds(DefaultPushTimeoutSeconds);
    }

    /// <inheritdoc />
    public SemsResult<GitStatusData> Fetch(int projectId) =>
        WithRoot(projectId, root => RunGit(root, projectId, new[] { "fetch" }, "fetch", _networkTimeout));

    /// <inheritdoc />
    public SemsResult<GitStatusData> Push(int projectId) =>
        WithRoot(projectId, root => RunPush(root, projectId));

    /// <inheritdoc />
    public SemsResult<GitStatusData> Pull(int projectId) =>
        WithRoot(projectId, root => RunGit(root, projectId, new[] { "pull", "--ff-only" }, "pull", _networkTimeout));

    /// <summary>项目 id → 根目录；项目不存在 / 目录不可达不尝试执行 git（与分支服务同型）。</summary>
    private SemsResult<GitStatusData> WithRoot(int projectId, Func<string, SemsResult<GitStatusData>> action)
    {
        var project = _projects.GetProjects().FirstOrDefault(p => p.Id == projectId);
        if (project == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.NotFound,
                $"项目 id={projectId} 不存在，请先在 sems 登记项目");
        if (!Directory.Exists(project.Root))
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable, $"项目目录不可达：{project.Root}");
        return action(project.Root);
    }

    /// <summary>执行 git 操作；成功后回读状态；失败按 GitRemoteErrors 分类（不抛）。</summary>
    private SemsResult<GitStatusData> RunGit(
        string root, int projectId, string[] args, string operation, TimeSpan timeout)
    {
        var exec = Execute(root, args, timeout);
        if (exec == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage);
        var (exit, _, stderr) = exec.Value;
        if (exit != 0)
        {
            var (status, message) = GitRemoteErrors.Classify(operation, stderr);
            return SemsResult<GitStatusData>.Fail(status, message);
        }
        return _status.GetStatus(projectId);
    }

    /// <summary>push 两步：先裸推；失败且原因为「无上游」时自动 push -u origin HEAD 重试（首次发布分支）。</summary>
    private SemsResult<GitStatusData> RunPush(string root, int projectId)
    {
        var exec = Execute(root, new[] { "push" }, _pushTimeout);
        if (exec == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage);
        var (exit, _, stderr) = exec.Value;
        if (exit != 0)
        {
            var retry = GitRemoteOps.NextPushArgs(stderr);
            if (retry != null)
                return RunGit(root, projectId, retry, "push", _pushTimeout);

            var (status, message) = GitRemoteErrors.Classify("push", stderr);
            return SemsResult<GitStatusData>.Fail(status, message);
        }
        return _status.GetStatus(projectId);
    }

    /// <summary>
    /// 在项目根执行 git（参数列表传递，不经 shell）；git 不存在返回 null；
    /// 超时先 kill 整树再按超时 stderr 返回（GitRemoteErrors 归 GitUnavailable）。
    /// 注入 GIT_TERMINAL_PROMPT=0：无终端凭据提示，避免子进程悬挂（GCM 图形弹窗不受影响）。
    /// </summary>
    private static (int exit, string stdout, string stderr)? Execute(string root, string[] args, TimeSpan timeout)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = root,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var a in args) psi.ArgumentList.Add(a);

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
        if (process == null) return null;

        using (process)
        {
            // 双流异步读避免管道缓冲写满死锁；超时先 kill 整树再返回
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* 已退出则忽略 */ }
                return (128, string.Empty, $"git 执行超时（上限 {(int)timeout.TotalSeconds} 秒），请稍后重试");
            }
            return (process.ExitCode,
                stdoutTask.GetAwaiter().GetResult(),
                stderrTask.GetAwaiter().GetResult());
        }
    }
}
