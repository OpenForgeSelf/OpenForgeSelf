using System.Diagnostics;
using System.Text;
using System.Text.Json.Serialization;
using ForgeSelf.Abstractions;
using Microsoft.Extensions.Logging;
using NewLife.Log;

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

    /// <summary>
    /// 写操作已成功、但操作后的列表回读失败（S4「写与读解耦」）。
    /// <c>true</c> = 本次写操作<b>已落地</b>，但 <see cref="Branches"/> 只是兜底值（可能不是最新），
    /// 前端应据此单独再触发一次列表刷新（GET <c>/api/projects/{id}/git/branches</c>）。
    /// </summary>
    [JsonPropertyName("refreshFailed")]
    public bool RefreshFailed { get; set; }

    /// <summary>回读失败时的中文提示（可展示给用户）；正常路径为 null。</summary>
    [JsonPropertyName("refreshMessage")]
    public string? RefreshMessage { get; set; }
}

/// <summary>
/// 分支名校验（纯函数，先于 git 执行；规则为 git check-ref-format 的实用子集）。
/// 返回 null 表示合法，否则返回可直接展示给用户的中文原因。
/// </summary>
public static class GitBranchNames
{
    /// <summary>分支名长度上限（防误粘贴超长串）。</summary>
    public const int MaxLength = 255;

    /// <summary>Git 的特殊引用名（不是分支）：HEAD 指向当前提交，切它会进游离态。</summary>
    public const string ReservedHeadName = "HEAD";

    /// <summary>校验分支名；合法返回 null，非法返回中文原因。</summary>
    public static string? Validate(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "分支名不能为空";
        // 语义校验（S8 分支名语义过宽）：HEAD 是 Git 的特殊引用，不是分支——
        // 字面合法但 git switch HEAD 会进游离头，界面却仍按「本地分支」呈现。
        if (string.Equals(name, ReservedHeadName, StringComparison.Ordinal))
            return "分支名不能为 HEAD（HEAD 是 Git 的特殊引用，不是分支）";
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

/// <summary>提交分页常量（页大小真源，前后端一致口径 50，见 docs/04 §C 契约）。</summary>
public static class GitCommits
{
    /// <summary>默认页大小：用户 2026-12-02 拍板每批 50 条。</summary>
    public const int DefaultPageSize = 50;
}

/// <summary>单条提交条目（需求 04-git-branches 追加：分支展开提交列表）。</summary>
public class GitCommitInfo
{
    /// <summary>提交短哈希（git %h，默认 7 位）。</summary>
    [JsonPropertyName("sha")]
    public string Sha { get; set; } = string.Empty;

    /// <summary>作者名（git %an）。</summary>
    [JsonPropertyName("author")]
    public string Author { get; set; } = string.Empty;

    /// <summary>作者时间，严格 ISO 8601 含时区偏移（git %aI）；解析失败为 null。</summary>
    [JsonPropertyName("date")]
    public string? Date { get; set; }

    /// <summary>提交标题（git %s，首行）。</summary>
    [JsonPropertyName("subject")]
    public string Subject { get; set; } = string.Empty;
}

/// <summary>分支提交分页数据：HTTP 端点 <c>data</c> 契约。</summary>
public class GitCommitListData
{
    /// <summary>本页提交（从新到旧）。</summary>
    [JsonPropertyName("commits")]
    public List<GitCommitInfo> Commits { get; set; } = new();

    /// <summary>是否还有更旧的提交未返回（take+1 探测，竞品 GitHub「Older」同款语义）。</summary>
    [JsonPropertyName("hasMore")]
    public bool HasMore { get; set; }
}

/// <summary>
/// <c>git log</c> 输出解析器（纯函数，供服务与单测共用）。
/// 输入为 <c>--format=%h%x00%an%x00%aI%x00%s</c> 的 stdout：记录以换行分隔、字段以 NUL 分隔；
/// 注意 log 的 pretty 语法与 for-each-ref 不同——NUL 必须写 <c>%x00</c>，<c>%00</c> 会原样输出。
/// %s 为提交标题（仅首行），记录内不含换行，按行切分安全。
/// </summary>
public static class GitCommitListParser
{
    /// <summary>git log 使用的完整 --format 值（真源单点，服务与测试共用）。</summary>
    public const string LogFormat = "%h%x00%an%x00%aI%x00%s";

    /// <summary>
    /// 解析一页提交：多取一条（take+1）仅用于探测 <see cref="GitCommitListData.HasMore"/>，
    /// 超出 take 的记录被丢弃且不返回。
    /// </summary>
    public static GitCommitListData Parse(string? raw, int take)
    {
        var commits = new List<GitCommitInfo>();
        var hasMore = false;
        if (!string.IsNullOrEmpty(raw))
        {
            foreach (var line in raw.Split('\n'))
            {
                if (line.Length == 0) continue;
                var fields = line.Split('\0');
                if (fields.Length < 4) continue;

                if (commits.Count >= take)
                {
                    hasMore = true;
                    break;
                }
                commits.Add(new GitCommitInfo
                {
                    Sha = fields[0].Trim(),
                    Author = fields[1].Trim(),
                    Date = NormalizeDate(fields[2]),
                    Subject = fields[3].TrimEnd('\r'),
                });
            }
        }
        return new GitCommitListData { Commits = commits, HasMore = hasMore };
    }

    /// <summary>%aI 原样透传（前端转相对时间）；异常缺省归 null。</summary>
    private static string? NormalizeDate(string field)
    {
        var v = field.Trim();
        return v.Length == 0 ? null : v;
    }
}

/// <summary>分支错误 reason 分类（HTTP 与后续工具两个消费面共用，单测可直测）。</summary>
public static class GitBranchErrors
{
    /// <summary>
    /// 把 git stderr 分类为 (status, 中文说明)；未识别的错误兜底为
    /// <c>git {op} 执行失败（退出码 {exit}）：{脱敏首行}</c>（脱敏见 <see cref="GitErrorSanitizer"/>：本机绝对路径不外泄）。
    /// </summary>
    public static (SemsOpStatus Status, string Message) Classify(string operation, string stderr, int? exitCode = null)
    {
        var detail = stderr.Trim();

        if (detail.Contains("not a git repository", StringComparison.OrdinalIgnoreCase))
            return (SemsOpStatus.GitUnavailable, GitStatusText.Describe("not-a-repo", null));
        if (detail.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            // S4 幂等语义：409 的文案必须落在「已存在」而不是「创建失败」——
            // 用户重试同一个创建动作时看到的是「这个名字已经有了、这次没重复建」，而不是「创建失败」。
            return (SemsOpStatus.Conflict, $"分支已存在：目标分支名已被占用，本次{operation}未执行。");
        if (detail.Contains("invalid reference", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("unknown revision", StringComparison.OrdinalIgnoreCase) ||
            detail.Contains("ambiguous argument", StringComparison.OrdinalIgnoreCase) ||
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
        return (SemsOpStatus.GitUnavailable, GitErrorSanitizer.FallbackMessage(operation, exitCode, stderr));
    }
}

/// <summary>
/// Git 写操作审计留痕出口（S8：建/切/删全程无日志 →「谁在何时删了哪个分支」不可追溯）。
/// <para>插件运行在<b>插件子容器</b>里（宿主 <c>PluginServiceRegistry.BuildServiceProvider</c>），
/// 容器内没有宿主日志服务 → <c>ILogger&lt;T&gt;</c> 往往缺席（注入退化为 null）。
/// 故此处双出口：拿到结构化 <see cref="ILogger"/> 就用它（单测可断言），
/// 否则退回 NewLife <c>XTrace</c>（宿主日志可见，与插件既有日志口径一致）。</para>
/// </summary>
public static class GitAudit
{
    /// <summary>写一条审计行（失败不阻断业务）。</summary>
    public static void Write(ILogger? logger, string message)
    {
        if (logger != null)
        {
            logger.LogInformation("{AuditLine}", message);
            return;
        }

        try { XTrace.Log?.Info("{0}", message); }
        catch { /* 审计落盘失败不阻断业务 */ }
    }
}

/// <summary>
/// Git 子进程执行结果分类（S8 异常兜底 / 取消）：
/// 区分「完成 / git 不存在 / 超时 / 已取消 / 其它异常」——原先只区分「git 不存在」与「非 0 退出码」，
/// 其余异常直接逃出服务层（宿主无全局异常中间件 → 生产 500 空响应体，前端拿不到 {success:false,message}）。
/// </summary>
public enum GitExecStatus
{
    /// <summary>正常跑完（退出码见 <see cref="GitExecResult.ExitCode"/>）。</summary>
    Completed,

    /// <summary>git 可执行文件不存在（未装 git / PATH 缺失）。</summary>
    GitMissing,

    /// <summary>超过超时上限，已 kill 整棵进程树。</summary>
    TimedOut,

    /// <summary>调用方取消（<see cref="CancellationToken"/> 触发），已 kill 进程树。</summary>
    Cancelled,

    /// <summary>其它未预期异常（进程启动失败 / 输出流读取失败等）——已兜底成可读原因，不逃逸。</summary>
    Faulted,
}

/// <summary>git 子进程执行结果（只带可展示信息，不带异常对象）。</summary>
public readonly record struct GitExecResult(GitExecStatus Status, int ExitCode, string Stdout, string Stderr)
{
    /// <summary>正常完成（<paramref name="exitCode"/> 非 0 表示 git 自己报的错）。</summary>
    public static GitExecResult Ok(int exitCode, string stdout, string stderr) =>
        new(GitExecStatus.Completed, exitCode, stdout, stderr);

    /// <summary>git 不存在。</summary>
    public static GitExecResult Missing() => new(GitExecStatus.GitMissing, -1, string.Empty, string.Empty);

    /// <summary>超时（已 kill 整树）。</summary>
    public static GitExecResult Timeout(string message) => new(GitExecStatus.TimedOut, 124, string.Empty, message);

    /// <summary>已取消（已 kill 整树）。</summary>
    public static GitExecResult Cancel(string message) => new(GitExecStatus.Cancelled, 125, string.Empty, message);

    /// <summary>其它异常（已兜底成可读原因）。</summary>
    public static GitExecResult Fault(string message) => new(GitExecStatus.Faulted, 126, string.Empty, message);
}

/// <summary>
/// git 子进程执行器接缝：默认实现起真 git 子进程；单测 / 隔离探针可注入桩制造故障
/// （回读失败、非 Win32Exception 异常、取消）——S4/S8 的故障路径必须<b>可复现</b>，否则回归无从守住。
/// </summary>
public interface IGitCommandRunner
{
    /// <summary>在工作目录执行 git（参数列表，不经 shell）。</summary>
    GitExecResult Run(string workingDirectory, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// 默认 git 执行器（GitBranchService 与 GitRemoteService 共用）：
/// 参数列表传递（不经 shell，沿用 03-git-panel G-AC8.3 口径）；超时先 kill 整树；取消给独立文案；
/// <b>任何异常都在此兜底</b>（S8：原先只捕获 Win32Exception，其余异常逃出服务层）。
/// 注入 GIT_TERMINAL_PROMPT=0：无终端凭据提示，避免子进程悬挂（GCM 图形弹窗不受影响）。
/// </summary>
public class GitCommandRunner : IGitCommandRunner
{
    /// <inheritdoc />
    public GitExecResult Run(string workingDirectory, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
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
            // git 不存在（未装 git / PATH 缺失）
            return GitExecResult.Missing();
        }
        catch (Exception ex)
        {
            // 其它启动异常（权限、工作目录失效等）——兜底成可读原因，绝不逃逸
            return GitExecResult.Fault(GitErrorSanitizer.Sanitize($"git 子进程启动失败（{ex.GetType().Name}）：{ex.Message}"));
        }
        if (process == null) return GitExecResult.Missing();

        using (process)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                TryKill(process);
                return GitExecResult.Cancel(GitBranchService.CancelledMessage);
            }

            // 双流异步读避免管道缓冲写满死锁
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            bool exited;
            try
            {
                // WaitForExitAsync + Task.Wait(ms, ct)：既等进程退出，又能在取消时立刻中断（不阻塞到超时）
                exited = process.WaitForExitAsync(cancellationToken).Wait((int)timeout.TotalMilliseconds, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                return GitExecResult.Cancel(GitBranchService.CancelledMessage);
            }

            if (!exited)
            {
                TryKill(process);
                return GitExecResult.Timeout($"git 执行超时（上限 {(int)timeout.TotalSeconds} 秒），请稍后重试");
            }

            try
            {
                return GitExecResult.Ok(process.ExitCode,
                    stdoutTask.GetAwaiter().GetResult(),
                    stderrTask.GetAwaiter().GetResult());
            }
            catch (Exception ex)
            {
                return GitExecResult.Fault(GitErrorSanitizer.Sanitize($"git 输出读取失败（{ex.GetType().Name}）：{ex.Message}"));
            }
        }
    }

    /// <summary>kill 整棵进程树（已退出则忽略）。</summary>
    private static void TryKill(Process process)
    {
        try { process.Kill(entireProcessTree: true); } catch { /* 已退出则忽略 */ }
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
    SemsResult<GitBranchListData> ListBranches(int projectId, CancellationToken cancellationToken = default);

    /// <summary>创建分支；checkout=true 时创建后立即切换（git switch -c）。</summary>
    SemsResult<GitBranchListData> CreateBranch(int projectId, string name, bool checkout, string? actor = null, CancellationToken cancellationToken = default);

    /// <summary>切换分支（git switch）。</summary>
    SemsResult<GitBranchListData> SwitchBranch(int projectId, string name, string? actor = null, CancellationToken cancellationToken = default);

    /// <summary>删除分支（git branch -d，安全删除）。</summary>
    SemsResult<GitBranchListData> DeleteBranch(int projectId, string name, string? actor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 列出某分支的提交（git log，从新到旧分页）：skip 为偏移、take 为页大小（服务端封顶）；
    /// 多取一条探测 hasMore，界面据此决定「更多」按钮。
    /// </summary>
    SemsResult<GitCommitListData> ListCommits(int projectId, string name, int skip, int take, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public class GitBranchService : IGitBranchService
{
    /// <summary>git 子进程默认超时（秒；写操作比只读状态放宽，大仓 checkout 可能较慢）。</summary>
    public const int DefaultTimeoutSeconds = 15;

    /// <summary>页大小上限（防误传超大参数把整仓 log 拉进内存；竞品 GitHub 单页 35，本处取 50 默认）。</summary>
    public const int MaxCommitPageSize = 200;

    /// <summary>
    /// 提交分页偏移上限（S8：原先 <c>skip</c> 只做 <c>Math.Max(skip,0)</c>，<c>--skip=999999</c> 会让 git 遍历整段历史）。
    /// 超限直接给明确提示，不做长阻塞。
    /// </summary>
    public const int MaxCommitSkip = 1000;

    /// <summary>取消文案（与超时文案区分，S8）。</summary>
    public const string CancelledMessage = "操作已取消（调用方中止请求），未产生变更。";

    /// <summary>项目定位结果（id / 显示名 / 根目录）；审计日志只记 id 与显示名，不记绝对路径。</summary>
    private readonly record struct ProjectRef(int Id, string Name, string Root);

    private readonly IProjectService _projects;
    private readonly TimeSpan _timeout;
    private readonly IGitCommandRunner _runner;
    private readonly ILogger<GitBranchService>? _logger;

    public GitBranchService(
        IProjectService projects,
        TimeSpan? timeout = null,
        ILogger<GitBranchService>? logger = null,
        IGitCommandRunner? runner = null)
    {
        _projects = projects;
        _timeout = timeout ?? TimeSpan.FromSeconds(DefaultTimeoutSeconds);
        _logger = logger;
        _runner = runner ?? new GitCommandRunner();
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> ListBranches(int projectId, CancellationToken cancellationToken = default) =>
        Guard(() => WithProject(
            (project, ct) => ListFor(project.Root, ct),
            projectId,
            cancellationToken), projectId);

    /// <inheritdoc />
    public SemsResult<GitBranchListData> CreateBranch(
        int projectId, string name, bool checkout, string? actor = null, CancellationToken cancellationToken = default)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return Guard(() => WithProject(
            (project, ct) =>
            {
                // 语义校验（S8 分支名语义过宽）：新分支名不得撞远端跟踪名 / 工作区同名文件
                if (CreateNameGuard(project.Root, name) is { } guardError)
                    return FailList(SemsOpStatus.Invalid, guardError);

                // checkout=true 用 git switch -c（创建+切换原子完成）；否则 git branch 仅创建
                var args = checkout
                    ? new[] { "switch", "-c", name }
                    : new[] { "branch", name };
                var op = checkout ? "创建并切换分支" : "创建分支";
                return RunOpsResult(project, args, op, name, actor, ct);
            },
            projectId,
            cancellationToken), projectId);
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> SwitchBranch(
        int projectId, string name, string? actor = null, CancellationToken cancellationToken = default)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return Guard(() => WithProject(
            (project, ct) =>
            {
                // 语义校验（S8 分支名语义过宽）：只允许切到 refs/heads 下**既有**本地分支——
                // HEAD / origin/main / 与文件同名 全部落空，避免切换后进入游离头。
                // （git switch 只接受短分支名：传 refs/heads/x 会报 "a branch is expected"，
                //   故这里用短名；上面的守卫已保证 refs/heads/<name> 确实存在，git 才会切到本地分支。）
                if (LocalBranchGuard(project.Root, name) is { } guardError)
                    return FailList(SemsOpStatus.NotFound, guardError);

                return RunOpsResult(project, new[] { "switch", name }, "切换分支", name, actor, ct);
            },
            projectId,
            cancellationToken), projectId);
    }

    /// <inheritdoc />
    public SemsResult<GitBranchListData> DeleteBranch(
        int projectId, string name, string? actor = null, CancellationToken cancellationToken = default)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return FailList(SemsOpStatus.Invalid, error);

        return Guard(() => WithProject(
            (project, ct) =>
            {
                // 只允许删既有本地分支（与切换同口径，避免误删远端跟踪名之类的影子引用）
                if (LocalBranchGuard(project.Root, name) is { } guardError)
                    return FailList(SemsOpStatus.NotFound, guardError);

                return RunOpsResult(project, new[] { "branch", "-d", name }, "删除分支", name, actor, ct);
            },
            projectId,
            cancellationToken), projectId);
    }

    /// <inheritdoc />
    public SemsResult<GitCommitListData> ListCommits(
        int projectId, string name, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (GitBranchNames.Validate(name) is { } error)
            return SemsResult<GitCommitListData>.Fail(SemsOpStatus.Invalid, error);

        var pageSize = take <= 0 ? GitCommits.DefaultPageSize : Math.Min(take, MaxCommitPageSize);
        // skip 上限（S8）：原先只 Math.Max(skip,0)，--skip=999999 会让 git 遍历整段历史（长阻塞）
        if (skip > MaxCommitSkip)
            return SemsResult<GitCommitListData>.Fail(SemsOpStatus.Invalid,
                $"翻页过深：skip 上限 {MaxCommitSkip} 条（约 {MaxCommitSkip / GitCommits.DefaultPageSize} 页），" +
                $"请回到前 {MaxCommitSkip} 条以内翻页，或在终端用 git log 查看更早历史。");
        var offset = Math.Max(skip, 0);

        return Guard(() => WithCommits(
            root =>
            {
                // take+1 条仅用于探测「是否还有更多」，Parse 截断后不返回多余那条
                var exec = Run(root, new[]
                {
                    "-c", "core.quotepath=false",
                    "log", name,
                    $"--format={GitCommitListParser.LogFormat}",
                    $"--skip={offset}",
                    $"--max-count={pageSize + 1}",
                }, cancellationToken);
                if (exec.Status != GitExecStatus.Completed)
                {
                    var (faultStatus, faultMessage) = DescribeExecFailure("读取提交历史", exec);
                    return SemsResult<GitCommitListData>.Fail(faultStatus, faultMessage);
                }
                if (exec.ExitCode != 0)
                {
                    var (status, message) = GitBranchErrors.Classify("读取提交历史", exec.Stderr, exec.ExitCode);
                    return SemsResult<GitCommitListData>.Fail(status, message);
                }
                return SemsResult<GitCommitListData>.Ok(GitCommitListParser.Parse(exec.Stdout, pageSize));
            },
            projectId), projectId);
    }

    private static SemsResult<GitBranchListData> FailList(SemsOpStatus status, string error) =>
        SemsResult<GitBranchListData>.Fail(status, error);

    /// <summary>
    /// 服务层统一兜底（S8 异常逃逸）：任何未预期异常都转成「HTTP 200 + success=false + 中文原因」，
    /// 绝不逃出服务层——宿主无全局异常中间件，逃出去就是生产 500 空响应体（前端拿不到 {success,message}）。
    /// </summary>
    private SemsResult<T> Guard<T>(Func<SemsResult<T>> action, int projectId)
    {
        try
        {
            return action();
        }
        catch (OperationCanceledException)
        {
            _logger?.LogWarning("Sems Git 操作被取消：项目 {ProjectId}", projectId);
            return SemsResult<T>.Fail(SemsOpStatus.GitUnavailable, CancelledMessage);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Sems Git 操作异常：项目 {ProjectId}", projectId);
            return SemsResult<T>.Fail(SemsOpStatus.GitUnavailable, InternalErrorMessage(ex));
        }
    }

    /// <summary>未预期异常 → 可展示的中文原因（脱敏，不回显本机绝对路径）。</summary>
    private static string InternalErrorMessage(Exception ex) =>
        $"服务内部异常（{ex.GetType().Name}）：{GitErrorSanitizer.Sanitize(ex.Message)}。请稍后重试或查看宿主日志。";

    /// <summary>项目 id → 项目定位 → 具体操作；目录不可达按 GitUnavailable 处理（不尝试执行 git）。</summary>
    private SemsResult<GitBranchListData> WithProject(
        Func<ProjectRef, CancellationToken, SemsResult<GitBranchListData>> action,
        int projectId,
        CancellationToken cancellationToken)
    {
        var found = ResolveProject(projectId);
        if (found == null)
            return FailList(SemsOpStatus.NotFound, $"项目 id={projectId} 不存在，请先在 sems 登记项目");
        var project = found.Value;
        if (!Directory.Exists(project.Root))
            return FailList(SemsOpStatus.GitUnavailable, $"项目目录不可达：{GitErrorSanitizer.Sanitize(project.Root)}");
        return action(project, cancellationToken);
    }

    /// <summary>提交分页操作的项目解析（与 WithProject 同型，结果类型不同）。</summary>
    private SemsResult<GitCommitListData> WithCommits(
        Func<string, SemsResult<GitCommitListData>> action,
        int projectId)
    {
        var project = ResolveProject(projectId);
        if (project == null)
            return SemsResult<GitCommitListData>.Fail(SemsOpStatus.NotFound, $"项目 id={projectId} 不存在，请先在 sems 登记项目");
        if (!Directory.Exists(project.Value.Root))
            return SemsResult<GitCommitListData>.Fail(SemsOpStatus.GitUnavailable, $"项目目录不可达：{GitErrorSanitizer.Sanitize(project.Value.Root)}");
        return action(project.Value.Root);
    }

    /// <summary>
    /// 按 id 直取项目（N+1 修复，S8）：原实现走 <see cref="IProjectService.GetProjects"/>
    /// （registry.GetAll 全表 + 每项目一次 GetCommands），100 个项目即 101 次查询；
    /// 现改为注册表单条查询（O(1)，与项目总数无关）。
    /// </summary>
    private ProjectRef? ResolveProject(int projectId)
    {
        var project = _projects.GetProject(projectId);
        return project == null ? null : new ProjectRef(project.Id, project.Name, project.Root);
    }

    /// <summary>
    /// 执行写操作并回读最新分支列表。
    /// <b>写与读解耦（S4）</b>：成败只看写命令自身的退出码；写已落地后回读失败<b>不改变</b>成败语义——
    /// 改为「成功 + refreshFailed 提示」，列表刷新交给前端单独触发。
    /// （旧行为：回读失败 → success=false，但分支已建好 → 用户重试拿 409 / 误判操作没生效。）
    /// </summary>
    private SemsResult<GitBranchListData> RunOpsResult(
        ProjectRef project, string[] gitArgs, string operation, string branch, string? actor, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var exec = Run(project.Root, gitArgs, cancellationToken);
        if (exec.Status != GitExecStatus.Completed)
        {
            var (status, message) = DescribeExecFailure(operation, exec);
            Audit(actor, operation, project, branch, false, sw.ElapsedMilliseconds, message);
            return FailList(status, message);
        }
        if (exec.ExitCode != 0)
        {
            var (status, message) = GitBranchErrors.Classify(operation, exec.Stderr, exec.ExitCode);
            Audit(actor, operation, project, branch, false, sw.ElapsedMilliseconds, message);
            return FailList(status, message);
        }

        // 写已落地：回读失败不改写成败语义（只附提示，前端按 refreshFailed 单独刷新）
        var read = ListFor(project.Root, cancellationToken);
        if (!read.Success)
        {
            var hint = $"已{operation}，但状态刷新失败：{read.Error}。请手动刷新分支列表后确认。";
            Audit(actor, operation, project, branch, true, sw.ElapsedMilliseconds, $"回读失败（写已落地）：{read.Error}");
            var data = new GitBranchListData
            {
                Branches = new List<GitBranchInfo>(),
                Detached = false,
                RefreshFailed = true,
                RefreshMessage = hint,
            };
            return SemsResult<GitBranchListData>.OkWithRefreshFailure(data, hint);
        }

        Audit(actor, operation, project, branch, true, sw.ElapsedMilliseconds, null);
        return read;
    }

    /// <summary>执行 for-each-ref 并解析（操作成功后统一回读最新列表，前端一次拿全）。</summary>
    private SemsResult<GitBranchListData> ListFor(string root, CancellationToken cancellationToken)
    {
        var exec = Run(root, new[]
        {
            "-c", "core.quotepath=false",
            "for-each-ref", $"--format={GitBranchListParser.ForEachFormat}", "refs/heads",
        }, cancellationToken);
        if (exec.Status != GitExecStatus.Completed)
        {
            var (status, message) = DescribeExecFailure("列出分支", exec);
            return FailList(status, message);
        }
        if (exec.ExitCode != 0)
        {
            var (status, message) = GitBranchErrors.Classify("列出分支", exec.Stderr, exec.ExitCode);
            return FailList(status, message);
        }
        return SemsResult<GitBranchListData>.Ok(GitBranchListParser.Parse(exec.Stdout));
    }

    /// <summary>执行 git（参数列表传递，不经 shell）。</summary>
    private GitExecResult Run(string root, string[] args, CancellationToken cancellationToken) =>
        _runner.Run(root, args, _timeout, cancellationToken);

    /// <summary>子进程层失败 → (状态, 中文原因)：git 不存在 / 超时 / 取消 / 其它异常。</summary>
    private static (SemsOpStatus Status, string Message) DescribeExecFailure(string operation, GitExecResult exec) => exec.Status switch
    {
        GitExecStatus.GitMissing => (SemsOpStatus.GitUnavailable, GitStatusText.GitMissingMessage),
        GitExecStatus.TimedOut => (SemsOpStatus.GitUnavailable, GitErrorSanitizer.Sanitize(exec.Stderr)),
        GitExecStatus.Cancelled => (SemsOpStatus.GitUnavailable, GitErrorSanitizer.Sanitize(exec.Stderr)),
        _ => (SemsOpStatus.GitUnavailable, $"git {operation} 执行异常：{GitErrorSanitizer.Sanitize(exec.Stderr)}"),
    };

    /// <summary>
    /// 切换/删除前的语义校验（S8 分支名语义过宽）：目标必须是 refs/heads 下<b>既有</b>本地分支。
    /// HEAD / origin/main（远端跟踪名）/ 与文件同名 全部落空 → 避免切换后进入游离头。
    /// </summary>
    private string? LocalBranchGuard(string root, string name)
    {
        var probe = Run(root, new[] { "show-ref", "--verify", "--quiet", $"refs/heads/{name}" }, CancellationToken.None);
        if (probe.Status != GitExecStatus.Completed)
            return null; // 探测本身失败不拦截：让真正的 git 命令给出原因
        if (probe.ExitCode == 0) return null;
        return $"目标不是既有本地分支：「{name}」。本面板只允许操作 refs/heads 下的本地分支"
             + "（远端跟踪分支如 origin/main 请先创建对应本地分支；HEAD 与同名文件都不是分支）";
    }

    /// <summary>
    /// 创建前的语义校验（S8）：名字不得与远端跟踪分支（refs/remotes/*）同名，也不得与工作区文件同名
    /// （否则 git 侧出现引用歧义：既像分支又像文件，切换后成游离头）。
    /// </summary>
    private string? CreateNameGuard(string root, string name)
    {
        var remote = Run(root, new[] { "show-ref", "--verify", "--quiet", $"refs/remotes/{name}" }, CancellationToken.None);
        if (remote.Status == GitExecStatus.Completed && remote.ExitCode == 0)
            return $"分支名「{name}」与远端跟踪分支（refs/remotes/{name}）同名，请改用其它本地分支名";

        try
        {
            if (File.Exists(Path.Combine(root, name)))
                return $"分支名「{name}」与工作区中的文件同名，会造成 Git 引用歧义，请换一个名字";
        }
        catch
        {
            // 路径探测失败不拦截（Windows 非法路径字符等）
        }

        return null;
    }

    /// <summary>
    /// 写操作审计留痕（S8：建/切/删全程无日志 → 「谁在何时删了哪个分支」不可追溯）。
    /// 字段：操作人 / 操作 / 项目 / 分支 / 结果 / 耗时 / 原因；不记绝对路径（S10 脱敏口径）。
    /// </summary>
    private void Audit(string? actor, string operation, ProjectRef project, string branch, bool success, long elapsedMs, string? reason)
    {
        var line = $"Sems Git 分支写操作审计 | 操作人={(string.IsNullOrWhiteSpace(actor) ? "未提供调用方身份" : actor)}"
                 + $" | 操作={operation} | 项目={project.Id}:{project.Name} | 分支={branch}"
                 + $" | 结果={(success ? "成功" : "失败")} | 耗时={elapsedMs}ms"
                 + $" | 备注={(string.IsNullOrWhiteSpace(reason) ? "-" : reason)}";
        GitAudit.Write(_logger, line);
    }
}
