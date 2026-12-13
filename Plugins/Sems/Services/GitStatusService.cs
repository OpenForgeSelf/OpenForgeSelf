using System.Diagnostics;
using System.Text;
using System.Text.Json.Serialization;
using ForgeSelf.Abstractions;

namespace ForgeSelf.Api.Plugins.Sems.Services;

/// <summary>
/// Git 状态分组键（需求 03-git-panel：恰两组，VS Code 语义）。
/// 未跟踪（?）与冲突（U）都归 unstaged 组——不采用 VS Code 用 U 表示 untracked 的写法（G-FR4）。
/// </summary>
public static class GitStatusGroupKeys
{
    /// <summary>未暂存组（「更改」），含未跟踪与冲突。</summary>
    public const string Unstaged = "unstaged";

    /// <summary>已暂存组（「暂存的更改」）。</summary>
    public const string Staged = "staged";

    /// <summary>未暂存组界面文案（G-AC6.1）。</summary>
    public const string UnstagedLabel = "更改";

    /// <summary>已暂存组界面文案（G-AC6.1）。</summary>
    public const string StagedLabel = "暂存的更改";
}

/// <summary>
/// 目录树节点（需求 03-git-panel §5 契约）：目录节点有 <see cref="Children"/>+<see cref="Count"/>，
/// 文件节点有 <see cref="Status"/>（重命名另有 <see cref="OldPath"/>）。
/// </summary>
public class GitTreeNode
{
    /// <summary>节点类型：'dir' | 'file'。</summary>
    [JsonPropertyName("type")]
    public string Type { get; set; } = "file";

    /// <summary>显示名（目录名或文件名）。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>相对项目根的正斜杠路径（G-AC3.2：porcelain v2 -z 本就输出正斜杠）。</summary>
    [JsonPropertyName("path")]
    public string Path { get; set; } = string.Empty;

    /// <summary>仅文件节点：状态字母 M/A/D/R/U/?。</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>仅 R（重命名）：重命名前路径。</summary>
    [JsonPropertyName("oldPath")]
    public string? OldPath { get; set; }

    /// <summary>仅目录节点：其下变更文件总数（G-AC3.1）。</summary>
    [JsonPropertyName("count")]
    public int? Count { get; set; }

    /// <summary>仅目录节点：子节点；文件节点为 null。</summary>
    [JsonPropertyName("children")]
    public List<GitTreeNode>? Children { get; set; }

    /// <summary>仅目录节点：是否因达到层级上限折叠（深层子目录不返回，2026-12-10 拍板：用户不会看这么深）。</summary>
    [JsonPropertyName("folded")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Folded { get; set; }

    /// <summary>仅目录节点：因折叠未展开的深层条目数（前端提示用，同时计入 count）。</summary>
    [JsonPropertyName("foldedCount")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FoldedCount { get; set; }
}

/// <summary>一个状态分组：组键、界面文案、文件数与该组自己的目录树（G-AC6.2：两组折叠互不影响）。</summary>
public class GitStatusGroup
{
    /// <summary>组键：unstaged / staged。</summary>
    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;

    /// <summary>界面文案（更改 / 暂存的更改）。</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    /// <summary>该组变更文件数（组头角标）。</summary>
    [JsonPropertyName("count")]
    public int Count { get; set; }

    /// <summary>该组目录树。</summary>
    [JsonPropertyName("tree")]
    public List<GitTreeNode> Tree { get; set; } = new();
}

/// <summary>
/// Git 状态数据（需求 03-git-panel §5 契约）：HTTP 端点 <c>data</c> 与工具 <c>data</c> 逐字段一致（G-AC1b.1）。
/// </summary>
public class GitStatusData
{
    /// <summary>是否为 git 仓库。</summary>
    [JsonPropertyName("isGitRepo")]
    public bool IsGitRepo { get; set; }

    /// <summary>当前分支名；detached 时为 null（§7 非目标：不展示分支列表/远端）。</summary>
    [JsonPropertyName("branch")]
    public string? Branch { get; set; }

    /// <summary>短提交哈希（7 位）；还没有任何提交时为 null。</summary>
    [JsonPropertyName("head")]
    public string? Head { get; set; }

    /// <summary>上游分支短名（如 origin/main）；未设置上游 / detached 为 null（需求 05-git-remote）。</summary>
    [JsonPropertyName("upstream")]
    public string? Upstream { get; set; }

    /// <summary>待推送提交数（本地领先上游，↑N）；无上游为 null（fetch 后为新鲜值）。</summary>
    [JsonPropertyName("ahead")]
    public int? Ahead { get; set; }

    /// <summary>待拉取提交数（落后上游，↓M）；无上游为 null（fetch 后为新鲜值）。</summary>
    [JsonPropertyName("behind")]
    public int? Behind { get; set; }

    /// <summary>恰两组：unstaged（更改）、staged（暂存的更改），顺序固定（G-AC1.1）。</summary>
    [JsonPropertyName("groups")]
    public List<GitStatusGroup> Groups { get; set; } = new();

    /// <summary>是否因超过上限截断（G-AC9.4）。</summary>
    [JsonPropertyName("truncated")]
    public bool Truncated { get; set; }
}

/// <summary>解析中间产物：一条变更条目（同一文件在两组各出现一次，组内唯一）。</summary>
/// <param name="Path">仓库根相对路径（正斜杠，UTF-8 原文）。</param>
/// <param name="OldPath">重命名前路径（仅 R/C 且拿到 origPath）。</param>
/// <param name="Code">状态字母：M/A/D/R/C/U/?。</param>
/// <param name="Group">归属组（unstaged/staged）。</param>
public sealed record GitEntry(string Path, string? OldPath, string Code, string Group);

/// <summary>
/// porcelain v2 解析器（纯函数，供 <see cref="GitStatusService"/> 与单测共用）。
/// 输入为 <c>git status --porcelain=v2 -z --branch</c> 的原始 stdout：记录以 NUL 分隔；
/// <c>2</c>（重命名/复制）记录的下一个 NUL 段是 origPath，必须一并消费。
/// </summary>
public static class GitStatusParser
{
    /// <summary>
    /// 目录树最大层级（2026-12-10 线上 bug 拍板，方案 A）。
    /// HTTP 包络 <c>Ok(new { success, data })</c> 下第 k 层树节点占 JSON 深度 2k+4，
    /// 出参走 ASP.NET Core MVC 管道：<c>MvcJsonOptions.JsonSerializerOptions.MaxDepth</c> 默认 32——
    /// **不是 System.Text.Json 库默认**（库侧 MaxDepth 默认 0 → 生效 64；32 来自 MVC 的 JsonOptions 默认值；
    /// 宿主 <c>ForgeSelf.Api/AppBuilder.cs</c> 的 <c>AddJsonOptions</c> 只改了 Encoder，未改 MaxDepth）。
    /// 实测（隔离探针 .temp/s12-depthprobe，.NET 10.0.12 / 8.0.27 / 7.0.20 三档一致）：同一包络形状下
    /// 13 层树序列化成功、**14 层树抛 JsonException**（节点属性深度 2k+5 超过 32）→ 路径 ≥14 段时序列化中途抛错，
    /// 此时响应头已发出、连接被掐断，浏览器拿到半截 JSON（DevTools 预览降级为纯文本）。
    /// 取 12 留安全余量（最深 2×12+4=28，写到该节点标量属性为 29 ≤ 32）。
    /// </summary>
    public const int MaxTreeDepth = 12;

    /// <summary>解析 porcelain v2 -z 输出：恰两组 + 各自目录树 + 截断标记（G-AC1.1/2.x/3.x/9.4）。</summary>
    public static GitStatusData Parse(string? raw, int maxChanges)
    {
        var entries = new List<GitEntry>();
        var head = new HeadState();

        if (!string.IsNullOrEmpty(raw))
        {
            var tokens = raw.Split('\0');
            for (var i = 0; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (token.Length == 0) continue;

                switch (token[0])
                {
                    case '#':
                        ParseHeader(token, head);
                        continue;
                    case '?':
                        // 未跟踪归 unstaged 组（G-FR4：? 只表示未跟踪）
                        if (token.Length > 2)
                            entries.Add(new GitEntry(token[2..], null, "?", GitStatusGroupKeys.Unstaged));
                        continue;
                    case '!':
                        // ignored 未请求（无 --ignored 时本就不出现）；出现也不展示
                        continue;
                }

                if ((token[0] == '1' || token[0] == '2' || token[0] == 'u') &&
                    token.Length > 2 && token[1] == ' ')
                {
                    i = ParseEntry(entries, tokens, i, token);
                }
            }
        }

        // G-AC9.4：按条目计上限，超出截断并标注，不假装全量
        var truncated = entries.Count > maxChanges;
        if (truncated) entries = entries.Take(maxChanges).ToList();

        var unstaged = entries.Where(e => e.Group == GitStatusGroupKeys.Unstaged).ToList();
        var staged = entries.Where(e => e.Group == GitStatusGroupKeys.Staged).ToList();

        return new GitStatusData
        {
            IsGitRepo = true,
            Branch = head.Detached ? null : head.Branch,
            Head = string.IsNullOrEmpty(head.Oid) || head.Oid == "(initial)" ? null : head.Oid.Length <= 7 ? head.Oid : head.Oid[..7],
            Upstream = head.Upstream,
            Ahead = head.Ahead,
            Behind = head.Behind,
            Groups = new List<GitStatusGroup>
            {
                new()
                {
                    Key = GitStatusGroupKeys.Unstaged, Label = GitStatusGroupKeys.UnstagedLabel,
                    Count = unstaged.Count, Tree = BuildTree(unstaged),
                },
                new()
                {
                    Key = GitStatusGroupKeys.Staged, Label = GitStatusGroupKeys.StagedLabel,
                    Count = staged.Count, Tree = BuildTree(staged),
                },
            },
            Truncated = truncated,
        };
    }

    /// <summary>解析一条 1/2/u 记录；返回应跳到的下一条记录下标（重命名记录要消费 origPath 段）。</summary>
    private static int ParseEntry(List<GitEntry> entries, string[] tokens, int index, string token)
    {
        // 1 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <path>            → 9 段
        // 2 <XY> <sub> <mH> <mI> <mW> <hH> <hI> <X><score> <path> → 10 段，下一 NUL 段 = origPath
        // u <XY> <sub> <m1> <m2> <m3> <mW> <h1> <h2> <h3> <path>  → 11 段
        // 路径是最后一段且可含空格：按段数上限切分，末段即完整路径（G-AC2.1 中文/空格无损）
        var width = token[0] switch { '1' => 9, '2' => 10, _ => 11 };
        var fields = token.Split(' ', width);
        if (fields.Length < width) return index;

        var xy = fields[1];
        var path = fields[^1];

        if (token[0] == 'u')
        {
            // 未合并冲突：U 只表示冲突，归 unstaged 组（G-FR4）
            entries.Add(new GitEntry(path, null, "U", GitStatusGroupKeys.Unstaged));
            return index;
        }

        string? oldPath = null;
        if (token[0] == '2')
        {
            oldPath = index + 1 < tokens.Length ? tokens[index + 1] : null;
            if (string.IsNullOrEmpty(oldPath)) oldPath = null;
        }

        // X 位（staged）与 Y 位（unstaged）独立出条目：同一路径两组各出现一次（G-AC2.2）
        if (xy.Length > 0 && xy[0] != '.' && xy[0] != 'U' && xy[0] != '?')
            entries.Add(new GitEntry(path, NeedsOld(xy[0]) ? oldPath : null, xy[0].ToString(), GitStatusGroupKeys.Staged));
        if (xy.Length > 1 && xy[1] != '.' && xy[1] != 'U' && xy[1] != '?')
            entries.Add(new GitEntry(path, NeedsOld(xy[1]) ? oldPath : null, xy[1].ToString(), GitStatusGroupKeys.Unstaged));
        return index;
    }

    private static bool NeedsOld(char code) => code is 'R' or 'C';

    /// <summary>
    /// <c># branch.*</c> 头部解析的累积状态：分支名 / 短哈希 / 游离态，
    /// 以及远端同步信息（需求 05-git-remote）：上游短名与 ahead/behind。
    /// </summary>
    private sealed class HeadState
    {
        public string? Branch;
        public string? Oid;
        public bool Detached;
        public string? Upstream;
        public int? Ahead;
        public int? Behind;
    }

    /// <summary>解析 <c># branch.*</c> 头部记录（branch.oid / branch.head / branch.upstream / branch.ab）。</summary>
    private static void ParseHeader(string token, HeadState s)
    {
        var parts = token.Split(' ');
        if (parts.Length < 3 || parts[0] != "#" ||
            !parts[1].StartsWith("branch.", StringComparison.Ordinal)) return;

        var value = string.Join(' ', parts[2..]);
        switch (parts[1])
        {
            case "branch.oid":
                s.Oid = value;
                break;
            case "branch.head":
                if (value == "(detached)") s.Detached = true;
                else s.Branch = value;
                break;
            case "branch.upstream":
                // 上游短名（如 origin/main）；"(detached)" 等占位不当上游处理
                if (!value.StartsWith('(')) s.Upstream = value;
                break;
            case "branch.ab":
                // 形如 +2 -3：+ 为 ahead（待推送）、- 为 behind（待拉取），git 固定顺序
                foreach (var seg in parts[2..])
                {
                    if (seg.Length > 1 && int.TryParse(seg[1..], out var n))
                    {
                        if (seg[0] == '+') s.Ahead = n;
                        else if (seg[0] == '-') s.Behind = n;
                    }
                }
                break;
        }
    }

    /// <summary>
    /// 由组内条目构建目录树（G-AC3.1/3.2）：路径正斜杠切分；目录节点聚合 count；
    /// 文件节点带状态与重命名旧路径；同组同路径去重（首见保留）。名称混排按 Ordinal 升序。
    /// 超过 <paramref name="maxDepth"/> 层的条目在当前目录节点折叠：标记 folded 并停止返回
    /// 深层子目录（2026-12-10 拍板：用户不会看这么深），与 500 条截断同一设计精神（G-AC9.4）。
    /// </summary>
    public static List<GitTreeNode> BuildTree(List<GitEntry> entries, int maxDepth = MaxTreeDepth)
    {
        var byPath = new SortedDictionary<string, GitEntry>(StringComparer.Ordinal);
        foreach (var e in entries)
        {
            if (!byPath.ContainsKey(e.Path)) byPath[e.Path] = e;
        }

        // git 保证"同一路径要么是文件要么是目录"，文件叶与文件夹不会冲突
        var root = new GitTreeNode { Type = "dir", Name = string.Empty, Path = string.Empty, Children = new List<GitTreeNode>() };
        foreach (var kv in byPath)
        {
            var segments = kv.Key.Split('/');
            var current = root;
            var prefix = new List<string>();
            var foldedEntry = false;
            for (var i = 0; i < segments.Length; i++)
            {
                // 深度封顶：达到层级上限且仍有剩余段时，当前目录节点标记 folded，
                // 深层子目录不再返回，防止目录树层级击穿 MVC 出参管道默认 MaxDepth=32
                // 导致序列化中断（2026-12-10 线上 bug；实测见 MaxTreeDepth 注释）
                if (i >= maxDepth)
                {
                    current.Folded = true;
                    current.FoldedCount++;
                    // 本分支保证第 maxDepth+1 层起从不建节点，children 恒空，置 null 消除噪音
                    current.Children = null;
                    foldedEntry = true;
                    break;
                }
                prefix.Add(segments[i]);
                current.Children ??= new List<GitTreeNode>();
                var node = current.Children.FirstOrDefault(c => c.Name == segments[i]);
                if (node == null)
                {
                    var isLeaf = i == segments.Length - 1;
                    node = new GitTreeNode
                    {
                        Type = isLeaf ? "file" : "dir",
                        Name = segments[i],
                        Path = string.Join('/', prefix),
                        Children = isLeaf ? null : new List<GitTreeNode>(),
                    };
                    current.Children.Add(node);
                }
                current = node;
            }
            // 折叠条目的状态不落到折叠目录节点（会把它变成假文件），条目数由 foldedCount 说明
            if (!foldedEntry)
            {
                current.Status = kv.Value.Code;
                current.OldPath = kv.Value.OldPath;
                current.Children = null;
            }
        }

        var tree = root.Children ?? new List<GitTreeNode>();
        SortTree(tree);
        FillCount(root);
        return tree;
    }

    private static void SortTree(List<GitTreeNode> nodes)
    {
        nodes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        foreach (var n in nodes)
        {
            if (n.Children is { Count: > 0 }) SortTree(n.Children);
        }
    }

    /// <summary>后序统计目录节点 count（其下变更文件总数，G-AC3.1；折叠条目按 foldedCount 计入）。</summary>
    private static int FillCount(GitTreeNode node)
    {
        // 文件叶计 1（count 语义仅目录节点，文件叶不落 count）
        if (node.Type == "file") return 1;
        var total = node.FoldedCount;
        if (node.Children != null)
        {
            foreach (var child in node.Children) total += FillCount(child);
        }
        node.Count = total;
        return total;
    }
}

/// <summary>失败原因 → 中文文案的统一出口（HTTP 与工具两个消费面共用，单测可直测）。</summary>
public static class GitStatusText
{
    /// <summary>未检测到 git 的固定文案（G-AC9.1，硬性）。</summary>
    public const string GitMissingMessage = "未检测到 git，请安装后重试";

    /// <summary>按 reason 生成中文说明；git-error 时附 stderr 详情（G-AC2.4：给可读句，不把原始 CLI 输出直接抛给前端）。</summary>
    public static string Describe(string reason, string? detail) => reason switch
    {
        "not-a-repo" => "该目录不是 Git 仓库，无法查看变更。可在项目根执行 git init 并完成首次提交后重试。",
        "timeout" => "读取 Git 状态超时，请稍后重试。",
        _ => "git status 执行失败：" + DescribeGitErrorDetail(detail),
    };
    /// <summary>git stderr 详情 → 脱敏后的可读文案（S10：URL 内嵌凭据与本机绝对路径不得进响应体 / 界面 / 日志；多行只取首行）。</summary>
    private static string DescribeGitErrorDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return GitErrorSanitizer.UnknownError;
        var safe = GitErrorSanitizer.Sanitize(GitErrorSanitizer.FirstLine(detail));
        return string.IsNullOrEmpty(safe) ? GitErrorSanitizer.UnknownError : safe;
    }

    /// <summary>把 git stderr 分类为 reason（not-a-repo / git-error）。</summary>
    public static string ClassifyGitError(string? stderr) =>
        stderr != null && stderr.Contains("not a git repository", StringComparison.OrdinalIgnoreCase)
            ? "not-a-repo"
            : "git-error";
}

/// <summary>
/// Git 状态只读服务（需求 03-git-panel）：HTTP 端点与 <c>sems_git_status</c> 工具共用同一实现。
/// 仅执行 <c>git status --porcelain=v2 -z --branch</c>，参数列表传递不经 shell（G-AC8.3），零写操作。
/// git 级不可用（非 git 仓库 / 未装 git / 超时 / git 报错）返回 <see cref="SemsOpStatus.GitUnavailable"/>——
/// HTTP 200 + success=false + 可读原因，不是错误（G-AC1.2）。
/// </summary>
public interface IGitStatusService
{
    /// <summary>按 sems 项目 id 读取 Git 状态（id 无效返回 NotFound）。</summary>
    SemsResult<GitStatusData> GetStatus(int projectId);

    /// <summary>按项目根目录读取 Git 状态（root 必须命中已登记档案，G-AC1b.2）。</summary>
    SemsResult<GitStatusData> GetStatusByRoot(string root);
}

public class GitStatusService : IGitStatusService
{
    /// <summary>变更条目上限（拍板 500；可注入便于测试，G-AC9.4）。</summary>
    public const int DefaultMaxChanges = 500;

    /// <summary>git 子进程默认超时（秒；构造可注入，G-AC9.3）。</summary>
    public const int DefaultTimeoutSeconds = 5;

    private readonly IProjectService _projects;
    private readonly int _maxChanges;
    private readonly TimeSpan _timeout;

    public GitStatusService(IProjectService projects, int maxChanges = DefaultMaxChanges, TimeSpan? timeout = null)
    {
        _projects = projects;
        _maxChanges = maxChanges;
        _timeout = timeout ?? TimeSpan.FromSeconds(DefaultTimeoutSeconds);
    }

    /// <inheritdoc />
    public SemsResult<GitStatusData> GetStatus(int projectId)
    {
        var project = _projects.GetProjects().FirstOrDefault(p => p.Id == projectId);
        if (project == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.NotFound,
                $"项目 id={projectId} 不存在，请先 sems_list_projects 取得有效 id");
        return GetForRoot(project.Root);
    }

    /// <inheritdoc />
    public SemsResult<GitStatusData> GetStatusByRoot(string root)
    {
        string normalized;
        try
        {
            normalized = System.IO.Path.GetFullPath((root ?? string.Empty).Trim().Trim('"'));
        }
        catch (Exception)
        {
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.Invalid, "root 不是合法的目录绝对路径");
        }

        var project = _projects.GetProjects()
            .FirstOrDefault(p => string.Equals(p.Root, normalized, StringComparison.OrdinalIgnoreCase));
        if (project == null)
            return SemsResult<GitStatusData>.Fail(SemsOpStatus.NotFound,
                "目录未登记为项目，请先 sems_register_project");
        return GetForRoot(project.Root);
    }

    private SemsResult<GitStatusData> GetForRoot(string root)
    {
        if (!Directory.Exists(root))
            return Unavailable($"项目目录不可达：{root}（G-AC9.2：不尝试执行 git）");
        return RunGit(root);
    }

    private static SemsResult<GitStatusData> Unavailable(string message) =>
        SemsResult<GitStatusData>.Fail(SemsOpStatus.GitUnavailable, message);

    /// <summary>执行 git status 并解析；进程级失败一律转成 GitUnavailable（不抛，G-AC9.x）。</summary>
    private SemsResult<GitStatusData> RunGit(string root)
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
        // G-AC8.3：参数列表传递，不经 shell 拼接；-z 解决中文路径转义（拍板）；
        // --untracked-files=all 逐文件展开未跟踪目录（porcelain v2 的 ? 记录默认折叠为 ? src/，
        // 无法按目录树组织——VS Code 同款参数）
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("core.quotepath=false");
        psi.ArgumentList.Add("status");
        psi.ArgumentList.Add("--porcelain=v2");
        psi.ArgumentList.Add("-z");
        psi.ArgumentList.Add("--branch");
        psi.ArgumentList.Add("--untracked-files=all");

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return Unavailable(GitStatusText.GitMissingMessage);
        }
        if (process == null) return Unavailable(GitStatusText.GitMissingMessage);

        using (process)
        {
            // 双流异步读避免管道缓冲写满死锁；超时先 kill 整树再返回（G-AC9.3 请求不悬挂）
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)_timeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* 已退出则忽略 */ }
                return Unavailable($"读取 Git 状态超时（上限 {(int)_timeout.TotalSeconds} 秒），请稍后重试");
            }
            var stdout = stdoutTask.GetAwaiter().GetResult();
            var stderr = stderrTask.GetAwaiter().GetResult();

            if (process.ExitCode != 0)
                return Unavailable(GitStatusText.Describe(GitStatusText.ClassifyGitError(stderr), stderr));
            return SemsResult<GitStatusData>.Ok(GitStatusParser.Parse(stdout, _maxChanges));
        }
    }
}
