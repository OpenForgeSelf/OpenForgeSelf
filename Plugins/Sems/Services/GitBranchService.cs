using System.Diagnostics;
using System.Text;
using System.Text.Json.Serialization;
using ForgeSelf.Abstractions;

namespace ForgeSelf.Api.Plugins.Sems.Services;

/// <summary>单个本地分支条目（需求 04-git-branches §契约）。</summary>
public class GitBranchInfo
{
    /// <summary>分支短名（refs/heads 下相对名，可含 <c>/</c>，如 feature/x）。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>是否为当前检出分支（for-each-ref 的 HEAD 列为 <c>*</c>）。</summary>
    [JsonPropertyName("current")]
    public bool Current { get; set; }

    /// <summary>分支头短哈希（7 位）；异常缺省时为 null。</summary>
    [JsonPropertyName("head")]
    public string? Head { get; set; }
}

/// <summary>本地分支列表数据：HTTP 端点 <c>data</c> 契约。</summary>
public class GitBranchListData
{
    /// <summary>本地分支（按名 Ordinal 升序）；空仓库（尚无分支）时为空列表。</summary>
    [JsonPropertyName("branches")]
    public List<GitBranchInfo> Branches { get; set; } = new();

    /// <summary>HEAD 处于游离态（detached）：有分支但无一被标记为当前。</summary>
    [JsonPropertyName("detached")]
    public bool Detached { get; set; }
}

/// <summary>
/// 分支名校验（纯函数，先于 git 执行；规则为 git check-ref-format 的实用子集）。
/// 返回 null 表示合法，否则返回可直接展示给用户的中文原因。
/// </summary>
public static class GitBranchNames
{
    /// <summary>分支名长度上限（防误粘贴超长串）。</summary>
    public const int MaxLength = 255;

    /// <summary>校验分支名；合法返回 null，非法返回中文原因。</summary>
    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "分支名不能为空";
        if (name.Length > MaxLength)
            return $"分支名过长（上限 {MaxLength} 字符）";
        if (name[0] == '-')
            return "分支名不能以 - 开头（会被 git 当作参数）";
        if (name.Any(char.IsControl) || name.Any(char.IsWhiteSpace))
            return "分支名不能包含空格或控制字符";
        if (name.IndexOfAny(new[] { '\\', '~', '^', ':', '?', '*', '[', ' ' }) >= 0)
            return @"分支名不能包含 \ ~ ^ : ? * [ 空白 等字符";
        if (name.Contains("..", StringComparison.Ordinal))
            return "分支名不能包含 ..";
        if (name.Contains("@{", StringComparison.Ordinal))
            return "分支名不能包含 @{";
        if (name[0] == '/' || name[^1] == '/')
            return "分支名不能以 / 开头或结尾";
        if (name.Contains("//", StringComparison.Ordinal))
            return "分支名不能包含连续的 //";
        if (name[^1] == '.')
            return "分支名不能以 . 结尾";
        if (name.EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            return "分支名不能以 .lock 结尾";

        foreach (var segment in name.Split('/'))
        {
            if (segment.Length == 0)
                return "分支名不能包含空的路径段";
            if (segment[0] == '.')
                return "分支名的每个路径段不能以 . 开头";
        }
        return null;
    }
}

/// <summary>
/// <c>git for-each-ref refs/heads</c> 输出解析器（纯函数，供服务与单测共用）。
/// 输入为 <c>--format=%(HEAD)%00%(refname:short)%00%(objectname:short)</c> 的 stdout：
/// 记录以换行分隔、字段以 NUL 分隔。
/// </summary>
public static class GitBranchListParser
{
    /// <summary>for-each-ref 使用的完整 --format 值（真源单点，服务与测试共用）。</summary>
    public const string ForEachFormat = "%(HEAD)%00%(refname:short)%00%(objectname:short)";

    /// <summary>解析为列表数据；无分支记录时返回空列表（detached=false）。</summary>
    public static GitBranchListData Parse(string? raw)
    {
        var branches = new List<GitBranchInfo>();
        if (!string.IsNullOrEmpty(raw))
        {
            var lines = raw.Split('\n');
            foreach (var line in lines)
            {
                if (line.Length == 0) continue;
                var fields = line.Split('\0');
                if (fields.Length < 2) continue;

                var name = fields[1].Trim();
                if (name.Length == 0) continue;
                var head = fields.Length > 2 ? fields[2].Trim() : string.Empty;
                branches.Add(new GitBranchInfo
                {
                    Name = name,
                    Current = fields[0].Trim() == "*",
                    Head = head.Length == 0 ? null : (head.Length <= 7 ? head : head[..7]),
                });
            }
        }

        branches.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        return new GitBranchListData
        {
            Branches = branches,
            // 有分支但无一标记为当前 → HEAD 游离（detached）
            Detached = branches.Count > 0 && branches.TrueForAll(b => !b.Current),
        };
    }
}

/// <summary>分支错误 reason 分类（HTTP 与后续工具两个消费面共用，单测可直测）。</summary>
public static class GitBranchErrors
{
    /// <summary>把 git stderr 分类为 (status, 中文说明)；detail 附在说明尾部供排查。</summary>
    public static (SemsOpStatus Status, string Message) Classify(string operation, string stderr)
    {
        var detail = stderr.Trim();
        var oneLine = detail.Length > 0 ? detail.ReplaceLineEndings(" ") : "未知错误";

        if (detail.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable, GitStatusText.Describe("not-a-repo", null));
        if (detail.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict, $"分支已存在：{operation}失败，目标分支名已被占用。");
        if (detail.Contains("invalid reference", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("not found", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.NotFound, $"目标分支不存在（{operation}）。");
        if (detail.Contains("Cannot delete branch", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict, "不能删除当前所在分支，请先切换到其他分支再删除。");
        if (detail.Contains("not fully merged", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "该分支存在未合并的提交，安全删除被 git 拒绝。请先合并该分支，或改用命令行强制删除。");
        if (detail.Contains("would be overwritten", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("local changes", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.Conflict,
                "工作区有未提交改动会被切换覆盖，请先提交或暂存（可在「改动」页签查看）后再切换分支。");
        return (SemsOpStatus.GitUnavailable, $"git {operation}执行失败：{oneLine}");
    }
}

/// <summary>
/// Git 分支管理服务（需求 04-git-branches）：列出本地分支 / 创建 / 切换 / 删除。
/// 全部经 git CLI 参数列表传递（不经 shell 拼接，沿用 03-git-panel G-AC8.3 口径）；
/// git 级不可用（非仓库 / 未装 git / 超时）与状态栏同型：GitUnavailable → HTTP 200 + success=false + 可读原因。
/// 删除只走 <c>git branch -d</c>（安全删除），未合并分支由 git 拒绝并转中文提示，不提供强制删除入口。
/// </summary>
public interface IGitBranchService
{
    /// <summary>列出本地分支并标识当前分支（按 sems 项目 id）。</summary>
    SemsResult<GitBranchListData> ListBranches(int projectId);

    /// <summary>创建分支；checkout=true 时创建后立即切换（git switch -c）。</summary>
    SemsResult<GitBranchListData> CreateBranch(int projectId, string name, bool checkout);

    /// <summary>切换分支（git switch）。</summary>
    SemsResult<GitBranchListData> SwitchBranch(int projectId, string name);

    /// <summary>删除分支（git branch -d，安全删除）。</summary>
    SemsResult<GitBranchListData> DeleteBranch(int projectId, string name);
}

/// <inheritdoc />
public class GitBranchService : IGitBranchService
{
    /// <summary>git 子进程默认超时（秒；写操作比只读状态放宽，大仓 checkout 可能较慢）。</summary>
    public const int DefaultTimeoutSeconds = 15;

    private readonly IProjectService _projects;
    private readonly TimeSpan _timeout;

    public GitBranchService(IProjectService projects, TimeSpan? timeout = null)
    {
        _projects = projects;
        _timeout = timeout ?? TimeSpan.FromSeconds(DefaultTimeoutSeconds);
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> ListBranches(int projectId) =>
        WithProject(static (svc, root) => svc.ListFor(root), projectId);

    /// <inheritdoc />
    public SemsResult<GitBranchListData> CreateBranch(int projectId, string name, bool checkout)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return WithProject((svc, root) =>
        {
            // checkout=true 用 git switch -c（创建+切换原子完成）；否则 git branch 仅创建
            var args = checkout
                ? new[] { "switch", "-c", name }
                : new[] { "branch", name };
            var op = checkout ? "创建并切换分支" : "创建分支";
            return svc.RunOpsResult(root, args, op);
        }, projectId);
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> SwitchBranch(int projectId, string name)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return WithProject((svc, root) =>
            svc.RunOpsResult(root, new[] { "switch", name }, "切换分支"), projectId);
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> DeleteBranch(int projectId, string name)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return WithProject((svc, root) =>
            svc.RunOpsResult(root, new[] { "branch", "-d", name }, "删除分支"), projectId);
    }

    private static SemsResult<GitBranchListData> FailList(SemsOpStatus status, string error) =>
        SemsResult<GitBranchListData>.Fail(status, error);

    /// <summary>项目 id → 根目录 → 具体操作；目录不可达按 GitUnavailable 处理（不尝试执行 git）。</summary>
    private SemsResult<GitBranchListData> WithProject(
        Func<GitBranchService, string, SemsResult<GitBranchListData>> action,
        int projectId)
    {
        var project = _projects.GetProjects().FirstOrDefault(p => p.Id == projectId);
        if (project == null)
            return FailList(SemsOpStatus.NotFound, $"项目 id={projectId} 不存在，请先在 sems 登记项目");
        if (!Directory.Exists(project.Root))
            return FailList(SemsOpStatus.GitUnavailable, $"项目目录不可达：{project.Root}");
        return action(this, project.Root);
    }

    /// <summary>执行写操作，成功后刷新分支列表返回；任何失败转 SemsResult（不抛）。</summary>
    private SemsResult<GitBranchListData> RunOpsResult(string root, string[] gitArgs, string operation)
    {
        var exec = Execute(root, gitArgs);
        if (exec == null)
            return FailList(SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage);
        if (exec.Value.exit != 0)
        {
            var (status, message) = GitBranchErrors.Classify(operation, exec.Value.stderr);
            return FailList(status, message);
        }
        return ListFor(root);
    }

    /// <summary>执行 for-each-ref 并解析（操作成功后统一回读最新列表，前端一次拿全）。</summary>
    private SemsResult<GitBranchListData> ListFor(string root)
    {
        var exec = Execute(root, new[]
        {
            "-c", "core.quotepath=false",
            "for-each-ref", $"--format={GitBranchListParser.ForEachFormat}", "refs/heads",
        });
        if (exec == null)
            return FailList(SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage);
        var (exit, stdout, stderr) = exec.Value;
        if (exit != 0)
        {
            var (status, message) = GitBranchErrors.Classify("列出分支", stderr);
            return FailList(status, message);
        }
        return SemsResult<GitBranchListData>.Ok(GitBranchListParser.Parse(stdout));
    }

    /// <summary>
    /// 在项目根执行 git（参数列表传递，不经 shell）；git 不存在返回 null；
    /// 超时先 kill 整树再按 GitUnavailable stderr 返回。
    /// </summary>
    private (int exit, string stdout, string stderr)? Execute(string root, string[] args)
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
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)_timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* 已退出则忽略 */ }
                return (128, string.Empty,
                    $"git 执行超时（上限 {(int)_timeout.TotalSeconds} 秒），请稍后重试");
            }
            return (process.ExitCode,
                stdoutTask.GetAwaiter().GetResult(),
                stderrTask.GetAwaiter().GetResult());
        }
    }
}
