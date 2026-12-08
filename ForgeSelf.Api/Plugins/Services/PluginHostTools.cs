using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins;

namespace ForgeSelf.Api.Plugins.Services;

public sealed class PluginHostToolCatalog
{
    private readonly IDataLocationService _data;
    private readonly PluginInstallerService _installer;
    private readonly PluginVersionService _versions;
    private readonly PluginJobStore _jobs;
    private readonly PluginBuildService _build;
    private readonly PluginSourceResolver _sources;
    private readonly ForgeSelf.Api.Services.GitHubAccountService? _accounts;

    public PluginHostToolCatalog(
        IDataLocationService data,
        PluginInstallerService installer,
        PluginVersionService versions,
        PluginJobStore jobs,
        PluginBuildService build,
        PluginSourceResolver sources,
        ForgeSelf.Api.Services.GitHubAccountService? accounts = null)
    {
        _data = data;
        _installer = installer;
        _versions = versions;
        _jobs = jobs;
        _build = build;
        _sources = sources;
        _accounts = accounts;
    }

    /// <summary>已绑定且开关打开时返回 git -c http.extraheader 前缀（私有仓库克隆/拉取），否则空串。</summary>
    private string GitAuthArgs()
    {
        var token = _accounts?.GetBearerToken();
        return string.IsNullOrWhiteSpace(token) ? "" : $"-c http.extraheader=\"Authorization: Bearer {token}\" ";
    }

    public void Register(IToolRegistry registry)
    {
        registry.RegisterTool(Tool("plugin.scaffold", "在数据根 plugins/{id}/src 生成独立仓库骨架", ScaffoldAsync));
        registry.RegisterTool(Tool("plugin.source.clone", "把远程 https 仓库克隆到该插件 src/，并记住仓库地址", CloneAsync));
        registry.RegisterTool(Tool("plugin.source.sync", "按已保存的仓库地址快进拉取；尚未克隆且地址已保存时改为克隆", SyncAsync));
        registry.RegisterTool(Tool("plugin.build", "只在该插件 src/ 构建", (p, ct) => VerbAsync(p, "build", ct)));
        registry.RegisterTool(Tool("plugin.test", "只在该插件 src/ 测试", (p, ct) => VerbAsync(p, "test", ct)));
        registry.RegisterTool(Tool("plugin.package", "只在该插件 src/ 打包", (p, ct) => VerbAsync(p, "package", ct)));
        registry.RegisterTool(Tool("plugin.stage", "把本地 ZIP 或 DLL 暂存到 versions/，不激活", StageAsync));
        registry.RegisterTool(Tool("plugin.activate", "按指定发行串激活，失败回滚并写 job", ActivateAsync));
        registry.RegisterTool(Tool("plugin.rollback", "按指定发行串回滚", ActivateAsync));
        registry.RegisterTool(Tool("plugin.verify", "对隔离实例打一个需鉴权的只读请求", VerifyAsync));
        registry.RegisterTool(Tool("plugin.publish.github", "无授权或无 GITHUB_TOKEN 时失败，不打印密钥", (p, ct) => PublishAsync(p, "GITHUB_TOKEN", ct)));
        registry.RegisterTool(Tool("plugin.publish.nuget", "无授权或无 NUGET_API_KEY 时失败，不打印密钥", (p, ct) => PublishAsync(p, "NUGET_API_KEY", ct)));
    }

    private async Task<string> ScaffoldAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var name = Optional(root, "name") ?? id;
        var pluginDir = _data.GetPluginDataDirectory(id);
        PluginVersionLayout.EnsureLayout(pluginDir);
        var src = PluginVersionLayout.SourceDirectory(pluginDir);
        PluginSrcScaffold.Write(src, id, name);
        var job = _jobs.Write(pluginDir, "scaffold", true, null, src);
        return Ok(job, "骨架已写入 " + src);
    }

    /// <summary>读取已保存的仓库地址，以及 src/ 是否已是 git 仓库。</summary>
    public PluginSourceGitStatus ReadSource(string pluginId)
    {
        var pluginDir = _data.GetPluginDataDirectory(pluginId);
        var src = PluginVersionLayout.SourceDirectory(pluginDir);
        return new PluginSourceGitStatus
        {
            Url = ReadSavedUrl(pluginDir),
            Cloned = IsGitRepo(src)
        };
    }

    /// <summary>保存或清除插件仓库地址。只接受 https 绝对地址；空字符串表示清除。</summary>
    public (bool Ok, string Message) SaveSource(string pluginId, string? url)
    {
        var pluginDir = _data.GetPluginDataDirectory(pluginId);
        PluginVersionLayout.EnsureLayout(pluginDir);
        var trimmed = (url ?? "").Trim();
        var path = SourceConfigPath(pluginDir);
        if (trimmed.Length == 0)
        {
            if (File.Exists(path))
                File.Delete(path);
            return (true, "已清除仓库地址");
        }

        if (!TryNormalizeHttps(trimmed, out var normalized, out var error))
            return (false, error);

        File.WriteAllText(path, JsonSerializer.Serialize(new { url = normalized }, ForgeJson.Indented));
        return (true, "已保存仓库地址");
    }

    /// <summary>
    /// 按已保存地址拉取源码：已是 git 仓库则改 remote 后 <c>pull --ff-only</c>；
    /// 目录为空则克隆。不覆盖非 git 的已有文件，也不替换已安装的版本包。
    /// </summary>
    public async Task<(bool Ok, string Message)> PullSourceAsync(string pluginId, CancellationToken cancellationToken)
    {
        var pluginDir = _data.GetPluginDataDirectory(pluginId);
        var url = ReadSavedUrl(pluginDir);
        if (string.IsNullOrWhiteSpace(url))
            return (false, "请先保存仓库地址，再拉取代码");

        try
        {
            PluginVersionLayout.EnsureLayout(pluginDir);
            var src = PluginVersionLayout.SourceDirectory(pluginDir);
            if (IsGitRepo(src))
            {
                var remote = await EnsureRemoteAsync(src, url, cancellationToken);
                if (!remote.Ok)
                    return remote;
                var pull = await RunGitAsync($"-C \"{src}\" pull --ff-only", cancellationToken);
                var detail = DescribeGitFailure(url, pull.Output);
                var summary = Redact(Summarize(pull.Output));
                _ = _jobs.Write(pluginDir, "sync", pull.ExitCode == 0, null, pull.ExitCode == 0 ? "已同步" : detail);
                if (pull.ExitCode == 0)
                {
                    var head = string.IsNullOrWhiteSpace(summary)
                        ? "插件代码已与远程一致。"
                        : "拉取完成：" + summary + "。";
                    return (true, head + "这只更新源码目录，不会替换当前已安装的版本。");
                }

                return (false, "拉取失败" + detail + "。快进拉取不会覆盖已分叉的本地提交。");
            }

            if (Directory.Exists(src) && Directory.EnumerateFileSystemEntries(src).Any())
            {
                _ = _jobs.Write(pluginDir, "clone", false, null, "src 非空");
                return (false, "源码目录已有文件，且不是 git 仓库，已拒绝覆盖。请先移走该插件 src 目录里的文件。");
            }

            if (Directory.Exists(src))
                Directory.Delete(src, true);
            var clone = await RunGitAsync($"clone -- \"{url}\" \"{src}\"", cancellationToken);
            var cloneDetail = DescribeGitFailure(url, clone.Output);
            _ = _jobs.Write(pluginDir, "clone", clone.ExitCode == 0, null, clone.ExitCode == 0 ? "已克隆" : cloneDetail);
            return clone.ExitCode == 0
                ? (true, "已把仓库克隆到该插件的源码目录。这不会改当前正在运行的版本。")
                : (false, "克隆失败" + cloneDetail);
        }
        catch (Exception ex)
        {
            return (false, "拉取没有执行：" + Redact(ex.Message));
        }
    }

    private async Task<string> CloneAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var url = Required(root, "url");
        var saved = SaveSource(id, url);
        if (!saved.Ok)
            return Fail(null, saved.Message);
        var (ok, message) = await PullSourceAsync(id, cancellationToken);
        return ok ? Ok(null, message) : Fail(null, message);
    }

    private async Task<string> SyncAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var pluginDir = _data.GetPluginDataDirectory(id);
        if (!string.IsNullOrWhiteSpace(ReadSavedUrl(pluginDir)))
        {
            var (ok, message) = await PullSourceAsync(id, cancellationToken);
            return ok ? Ok(null, message) : Fail(null, message);
        }

        var src = PluginVersionLayout.SourceDirectory(pluginDir);
        if (!IsGitRepo(src))
        {
            var job = _jobs.Write(pluginDir, "sync", false, null, "未保存仓库地址");
            return Fail(job, "还没有保存仓库地址，也无法在源码目录里找到已有仓库。请先保存 https 仓库地址。");
        }

        var result = await RunGitAsync($"-C \"{src}\" pull --ff-only", cancellationToken);
        var detail = DescribeGitFailure("", result.Output);
        var summary = Redact(Summarize(result.Output));
        var syncJob = _jobs.Write(pluginDir, "sync", result.ExitCode == 0, null, result.ExitCode == 0 ? "已同步" : detail);
        if (result.ExitCode == 0)
        {
            var head = string.IsNullOrWhiteSpace(summary)
                ? "插件代码已与远程一致。"
                : "拉取完成：" + summary + "。";
            return Ok(syncJob, head + "这只更新源码目录，不会替换当前已安装的版本。");
        }

        return Fail(syncJob, "拉取失败" + detail + "。快进拉取不会覆盖已分叉的本地提交。");
    }

    private async Task<string> VerbAsync(JsonElement root, string verb, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var (ok, job, message) = await _build.RunAsync(id, verb, cancellationToken);
        return ok ? Ok(job, message) : Fail(job, message);
    }

    private Task<string> StageAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var path = Required(root, "packagePath");
        var meta = _installer.StageFromPackage(path);
        if (meta == null)
            return Task.FromResult(Fail(null, "暂存失败"));
        var job = _jobs.Write(meta.PluginDirectory, "stage", true, meta.Version, "已暂存");
        return Task.FromResult(Ok(job, "已暂存 " + meta.Version));
    }

    private Task<string> ActivateAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var version = Required(root, "version");
        var ok = _versions.Activate(id, version);
        return Task.FromResult(ok ? Ok(null, "已激活 " + version) : Fail(null, "激活失败，指针已回滚"));
    }

    private async Task<string> VerifyAsync(JsonElement root, CancellationToken cancellationToken)
    {
        var id = Required(root, "pluginId");
        var baseUrl = Optional(root, "baseUrl");
        var path = Optional(root, "path") ?? "/api/plugin";
        var token = Optional(root, "token");
        var pluginDir = _data.GetPluginDataDirectory(id);
        if (string.IsNullOrWhiteSpace(baseUrl) || string.IsNullOrWhiteSpace(token))
        {
            var job = _jobs.Write(pluginDir, "verify", false, null, "需要 baseUrl 与 token，未默认指向任何运行中的宿主");
            return Fail(job, "需要 baseUrl 与 token");
        }

        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, baseUrl.TrimEnd('/') + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (Exception ex)
        {
            var job = _jobs.Write(pluginDir, "verify", false, null, ex.Message);
            return Fail(job, ex.Message);
        }

        var ok = (int)response.StatusCode == 200;
        var message = "HTTP " + (int)response.StatusCode;
        var jobId = _jobs.Write(pluginDir, "verify", ok, null, message);
        return ok ? Ok(jobId, message) : Fail(jobId, message);
    }

    private Task<string> PublishAsync(JsonElement root, string envName, CancellationToken cancellationToken)
    {
        var id = Optional(root, "pluginId") ?? "unknown";
        var pluginDir = _data.GetPluginDataDirectory(id);
        PluginVersionLayout.EnsureLayout(pluginDir);
        var confirm = root.TryGetProperty("confirm", out var c) && c.ValueKind == JsonValueKind.True;
        var secret = Environment.GetEnvironmentVariable(envName);
        if (!confirm || string.IsNullOrWhiteSpace(secret))
        {
            var why = !confirm ? "缺少用户当次授权 confirm=true" : "缺少环境变量 " + envName;
            var job = _jobs.Write(pluginDir, "publish", false, null, why);
            return Task.FromResult(Fail(job, why + "。未读取密钥文件，未上传。"));
        }

        var jobReady = _jobs.Write(pluginDir, "publish", false, null, "宿主不代发。请用插件仓库 Actions。");
        return Task.FromResult(Fail(jobReady, "已具备授权与密钥，但宿主不代为 push、打 tag 或上传。"));
    }

    private static PluginHostTool Tool(string name, string description, Func<JsonElement, CancellationToken, Task<string>> execute) =>
        new(name, description, execute);

    private static string Required(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException("缺少参数 " + name);
        var text = value.GetString();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidDataException("参数为空 " + name);
        return text;
    }

    private static string? Optional(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Ok(string? jobId, string message) =>
        JsonSerializer.Serialize(new { ok = true, jobId, message }, ForgeJson.Default);

    private static string Fail(string? jobId, string message) =>
        JsonSerializer.Serialize(new { ok = false, jobId, message }, ForgeJson.Default);

    private async Task<(bool Ok, string Message)> EnsureRemoteAsync(string src, string url, CancellationToken cancellationToken)
    {
        var current = await RunGitAsync($"-C \"{src}\" remote get-url origin", cancellationToken);
        var verb = current.ExitCode == 0 ? "set-url" : "add";
        var set = await RunGitAsync($"-C \"{src}\" remote {verb} origin \"{url}\"", cancellationToken);
        if (set.ExitCode == 0)
            return (true, "");
        return (false, "无法把仓库地址写成 origin" + DescribeGitFailure(url, set.Output));
    }

    private async Task<(int ExitCode, string Output)> RunGitAsync(string args, CancellationToken cancellationToken)
    {
        try
        {
            return await RunAsync("git", GitAuthArgs() + args, cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return (1, "本机没有可用的 git 命令。请先安装 Git，并把它加入 PATH。");
        }
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(string file, string args, CancellationToken cancellationToken)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 " + file);
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        var text = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
        return (process.ExitCode, text ?? "");
    }

    private static string SourceConfigPath(string pluginDir) =>
        Path.Combine(PluginVersionLayout.ForgeDirectory(pluginDir), "source.json");

    private static string ReadSavedUrl(string pluginDir)
    {
        var path = SourceConfigPath(pluginDir);
        if (!File.Exists(path))
            return "";
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String)
                return (url.GetString() ?? "").Trim();
        }
        catch (JsonException)
        {
            return "";
        }

        return "";
    }

    private static bool IsGitRepo(string src) =>
        Directory.Exists(Path.Combine(src, ".git")) || File.Exists(Path.Combine(src, ".git"));

    private static bool TryNormalizeHttps(string url, out string normalized, out string error)
    {
        normalized = url.Trim();
        error = "";
        if (normalized.Contains('"') || normalized.Contains('\n') || normalized.Contains('\r') || normalized.Contains(' '))
        {
            error = "仓库地址含有空格或引号，无法保存";
            return false;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            error = "仓库地址必须是 https 开头的绝对地址，例如 https://github.com/owner/repo";
            return false;
        }

        return true;
    }

    private string DescribeGitFailure(string url, string output)
    {
        var summary = Redact(Summarize(output));
        if (string.IsNullOrWhiteSpace(summary))
            summary = "";
        else
            summary = "：" + summary;

        if (url.Contains("github.com", StringComparison.OrdinalIgnoreCase))
            summary += "。公开仓库可直接拉取；私有仓库需要已绑定 GitHub 账号，并打开「自动附凭据」。";
        return summary;
    }

    private string Redact(string? text)
    {
        var value = text ?? "";
        var token = _accounts?.GetBearerToken();
        if (!string.IsNullOrEmpty(token))
            value = value.Replace(token, "***", StringComparison.Ordinal);
        return value.Replace("Authorization: Bearer", "Authorization: ***", StringComparison.OrdinalIgnoreCase);
    }

    private static string Summarize(string? text)
    {
        var value = (text ?? "").Replace("\r", "").Trim();
        var lines = value.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0)
            return "";
        var last = lines[^1];
        return last.Length > 180 ? last[..180] : last;
    }
}

/// <summary>插件源码仓库的已保存地址，以及 src/ 是否已经是 git 仓库。</summary>
public sealed class PluginSourceGitStatus
{
    public string Url { get; init; } = "";

    public bool Cloned { get; init; }
}

public sealed class PluginHostTool : IToolFunctionExtension
{
    private readonly Func<JsonElement, CancellationToken, Task<string>> _execute;

    public PluginHostTool(string name, string description, Func<JsonElement, CancellationToken, Task<string>> execute)
    {
        Name = name;
        Id = name;
        Description = description;
        _execute = execute;
    }

    public string Id { get; }
    public string Name { get; }
    public string PluginId => "host";
    public string Description { get; }
    public string ParametersJsonSchema => """
        {"type":"object","properties":{"pluginId":{"type":"string"},"name":{"type":"string"},"url":{"type":"string"},"packagePath":{"type":"string"},"version":{"type":"string"},"baseUrl":{"type":"string"},"path":{"type":"string"},"token":{"type":"string"},"confirm":{"type":"boolean"}},"additionalProperties":true}
        """;

    public Task<string> ExecuteAsync(string parameters) => ExecuteAsync(parameters, CancellationToken.None);

    public async Task<string> ExecuteAsync(string parameters, CancellationToken cancellationToken)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
            return await _execute(doc.RootElement, cancellationToken);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { ok = false, jobId = (string?)null, message = ex.Message }, ForgeJson.Default);
        }
    }
}
