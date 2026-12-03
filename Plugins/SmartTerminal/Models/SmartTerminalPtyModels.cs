namespace ForgeSelf.Api.Plugins.SmartTerminal.Models;

/// <summary>创建 PTY 真终端会话请求。</summary>
public sealed class CreatePtySessionRequest
{
    /// <summary>本机壳 id（cmd/powershell/pwsh/bash…）；缺省取检测到的默认壳。</summary>
    public string? ShellId { get; set; }
    /// <summary>起始目录（支持 ~ / $HOME 展开）；缺省用户主目录。</summary>
    public string? Cwd { get; set; }
    public string? Title { get; set; }
    /// <summary>初始列数，缺省 100，钳到 1~500。</summary>
    public int Cols { get; set; } = 100;
    /// <summary>初始行数，缺省 30，钳到 1~200。</summary>
    public int Rows { get; set; } = 30;
}

/// <summary>PTY 会话状态快照。</summary>
public sealed class PtySessionDto
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string ShellId { get; init; } = string.Empty;
    public string ShellKind { get; init; } = string.Empty;
    public string Executable { get; init; } = string.Empty;
    public string Cwd { get; init; } = string.Empty;
    public int Cols { get; init; }
    public int Rows { get; init; }
    public int ProcessId { get; init; }
    /// <summary>connected（有活动连接）/ detached（壳存活待重连）/ exited。</summary>
    public string Status { get; init; } = string.Empty;
    public bool Attached { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public int? ExitCode { get; init; }
}

/// <summary>PTY resize 请求（cols×rows 同步）。</summary>
public sealed class PtyResizeRequest
{
    public int Cols { get; set; }
    public int Rows { get; set; }
}

/// <summary>PTY 文本输入请求（测试与脚本注入用；交互主路径是 WebSocket 二进制帧）。</summary>
public sealed class PtyInputRequest
{
    public string Text { get; set; } = string.Empty;
}
