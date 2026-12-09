using ForgeSelf.Abstractions;
using ForgeSelf.Api.Plugins.SmartTerminal.Models;
using Microsoft.Extensions.DependencyInjection;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

/// <summary>
/// SSH 连接启动参数协议。识别两类形态：
/// 1）SecureCRT 风格：/ARG uuid=… /T /ssh2 主机 /L 用户 /PASSWORD 密码 /p 端口
/// 2）URL 风格：-url ssh://用户:"密码"@主机:端口 -newtab "标题"
/// 解析后在本进程建 SSH 会话、入收件箱，返回前端路由。不启动任何外部进程。
/// </summary>
public sealed class SshArgProtocolHandler : IArgProtocolHandler
{
    public String Id => "smart-terminal.ssh-connect";
    public Int32 Order => 100;

    private static readonly String[] SecureCrtSwitches =
    [
        "/PASSWORD", "/SSH2", "/T", "/L", "/ARG", "/p"
    ];

    public Boolean CanHandle(IReadOnlyList<String> args)
    {
        if (args is null || args.Count == 0) return false;
        return args.Any(a => IsSwitch(a, "-URL"))
               || args.Any(a => SecureCrtSwitches.Any(s => IsSwitch(a, s)));
    }

    public Task<ArgProtocolResult> HandleAsync(ArgProtocolRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parsed = Parse(request.Args);
        if (parsed is null) return Task.FromResult(ArgProtocolResult.Unhandled);

        // 日志只记是否带口令，绝不记口令原文。
        XTrace.Log.Info("[arg-protocol] 识别 SSH 连接：kind=ssh;host={0};user={1};port={2};passwordProvided={3}",
            parsed.Host ?? "-", parsed.User ?? "-", parsed.Port, !String.IsNullOrEmpty(parsed.Password));

        var v2 = request.Services?.GetService<ISmartTerminalV2>();
        if (v2 is null)
        {
            XTrace.Log.Warn("[arg-protocol] 未解析到 ISmartTerminalV2，SSH 协议处理跳过。");
            return Task.FromResult(new ArgProtocolResult
            {
                Handled = false,
                HandlerId = Id,
                Message = "会话服务不可用"
            });
        }

        try
        {
            var session = v2.OpenSession(new CreateSessionRequest
            {
                Kind = "ssh",
                Title = parsed.Title,
                Host = parsed.Host,
                Port = parsed.Port,
                User = parsed.User,
                Auth = "interactive",
                Password = parsed.Password
            }, "arg-protocol", isAgent: false);

            TerminalOpenInbox.Enqueue(null, session.SessionId);
            return Task.FromResult(new ArgProtocolResult
            {
                Handled = true,
                HandlerId = Id,
                SessionId = session.SessionId,
                Route = "/smart-terminal",
                // 不附带 st=1：页面会把 URL query 当深链再建一格标签。
                // 会话由 TerminalOpenInbox 的 sessionId 附着，浏览器只负责打开页面。
                Query = null
            });
        }
        finally
        {
            parsed.Password = null;
        }
    }

    /// <summary>解析结果。Password 用完即焚，不得写入日志或收件箱。</summary>
    public sealed class Parsed
    {
        public String? Host { get; set; }
        public String? User { get; set; }
        public Int32 Port { get; set; } = 22;
        public String? Password { get; set; }
        public String? Title { get; set; }
        public String? Extra { get; set; }
    }

    /// <summary>解析启动参数；无法识别返回 null。</summary>
    public static Parsed? Parse(IReadOnlyList<String> args)
    {
        if (args is null || args.Count == 0) return null;

        for (var i = 0; i < args.Count; i++)
        {
            if (IsSwitch(args[i], "-URL"))
                return ParseUrl(args, i + 1);
        }
        if (args.Any(a => SecureCrtSwitches.Any(s => IsSwitch(a, s))))
            return ParseSecureCrt(args);

        return null;
    }

    private static Parsed ParseUrl(IReadOnlyList<String> args, Int32 start)
    {
        var result = new Parsed();
        for (var i = start; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase))
            {
                ParseSshUrl(arg, result);
                continue;
            }
            if (IsSwitch(arg, "-NEWTAB") && i + 1 < args.Count)
            {
                // -newtab 只当普通参数打印，不执行任何动作。标题只保留到会话摘要。
                result.Title ??= args[i + 1].Trim('"', '\'');
                i++;
            }
        }
        return result;
    }

    private static void ParseSshUrl(String raw, Parsed result)
    {
        var rest = raw["ssh://".Length..];
        // 用最后一个 @ 分隔，避免口令正文含 @ 时被误切。
        var at = rest.LastIndexOf('@');
        var userInfo = at >= 0 ? rest[..at] : rest;
        var hostPort = at >= 0 ? rest[(at + 1)..] : "";
        var slash = hostPort.IndexOf('/');
        if (slash >= 0) hostPort = hostPort[..slash];

        var colon = userInfo.IndexOf(':');
        result.User = Decode(colon >= 0 ? userInfo[..colon] : userInfo);
        if (colon >= 0) result.Password = Decode(userInfo[(colon + 1)..]);

        var portColon = hostPort.LastIndexOf(':');
        result.Host = portColon >= 0 ? hostPort[..portColon] : hostPort;
        if (portColon >= 0 && Int32.TryParse(hostPort[(portColon + 1)..], out var port) && port > 0)
            result.Port = port;
        if (result.Port <= 0) result.Port = 22;
    }

    private static Parsed ParseSecureCrt(IReadOnlyList<String> args)
    {
        var result = new Parsed();
        Boolean afterSsh2 = false;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (IsSwitch(arg, "/ARG"))
            {
                if (i + 1 < args.Count && !IsSwitch(args[i + 1], "/ARG")) result.Extra = args[++i];
                continue;
            }
            if (IsSwitch(arg, "/L"))
            {
                if (i + 1 < args.Count) result.User = Decode(args[++i]);
                continue;
            }
            if (IsSwitch(arg, "/PASSWORD"))
            {
                if (i + 1 < args.Count) result.Password = Decode(args[++i]);
                continue;
            }
            if (IsSwitch(arg, "/p"))
            {
                if (i + 1 < args.Count && Int32.TryParse(args[++i], out var p) && p > 0) result.Port = p;
                continue;
            }
            if (IsSwitch(arg, "/T"))
            {
                // /T 的开关值为 /ssh2 时，协议取 /ssh2；这里只推进到下一个 token 由循环处理。
                continue;
            }
            if (IsSwitch(arg, "/SSH2"))
            {
                afterSsh2 = true;
                continue;
            }
            if (arg.StartsWith('/')) continue;

            // 宿主控制参数形如 --plugins-dir <path>，不属于协议参数，连同其值一并跳过。
            // 否则 `--plugins-dir` 会被「孤立 token 兜底当主机」规则误认作主机名。
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (i + 1 < args.Count && !args[i + 1].StartsWith('-')) i++;
                continue;
            }

            // /ssh2 后第一个非开关 token 是主机；其余孤立非开关 token 兜底当主机。
            if (afterSsh2 || String.IsNullOrEmpty(result.Host))
            {
                result.Host ??= Decode(arg);
                afterSsh2 = false;
            }
        }
        if (result.Port <= 0) result.Port = 22;
        return result;
    }

    private static String Decode(String? value)
    {
        if (String.IsNullOrEmpty(value)) return String.Empty;
        return Uri.UnescapeDataString(value).Trim('"', '\'');
    }

    private static Boolean IsSwitch(String arg, String expected)
        => String.Equals(arg, expected, StringComparison.OrdinalIgnoreCase);
}
