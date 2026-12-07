using System.Text;
using NewLife.Log;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

/// <summary>PTY 输出投递目标（WebSocket 连接侧实现）。方法需自带串行化。</summary>
public interface IPtySink
{
    /// <summary>送原始输出字节（含 ANSI 控制序列）。</summary>
    Task SendOutputAsync(byte[] data, int count, CancellationToken ct);

    /// <summary>送退出通知（进程结束帧）。</summary>
    Task SendExitAsync(int exitCode, CancellationToken ct);
}

/// <summary>
/// 一个真实伪终端会话：ConPTY 子进程 + 输出泵 + 环形回放缓冲 + 单活动 sink。
/// 生命周期：Create(running) → attach/detach（WS 断开只 detach，壳进程保留）→ exit / close(killed)。
/// detach 期间输出继续进环形缓冲（上限 256KB），重连回放尾部，避免「断线即丢屏」。
/// </summary>
public sealed class PtySession : IDisposable
{
    /// <summary>回放缓冲上限（字节）。约对应几千屏文本，够重连补画。</summary>
    public const int RingCapacity = 256 * 1024;

    private readonly ConPtyProcess _proc;
    private readonly byte[] _ring = new byte[RingCapacity];
    private int _ringStart;
    private int _ringLen;
    private long _appended;
    private readonly object _ringLock = new();
    private readonly object _sinkLock = new();
    private readonly byte[] _readBuffer = new byte[16 * 1024];
    private IPtySink? _sink;
    private Task? _pumpTask;
    private bool _exited;
    private int _exitCode;
    private bool _disposed;

    private PtySession(ConPtyProcess proc, string id, string title, string shellId, string shellKind, string executable, string cwd, int cols, int rows, string source)
    {
        _proc = proc;
        Id = id;
        Title = title;
        ShellId = shellId;
        ShellKind = shellKind;
        Executable = executable;
        Cwd = cwd;
        Cols = cols;
        Rows = rows;
        Source = source;
        CreatedAt = DateTimeOffset.UtcNow;
        LastActivityUtc = DateTime.UtcNow;
        ProcessId = proc.ProcessId;
    }

    public string Id { get; }
    public string Title { get; set; }
    public string ShellId { get; }
    public string ShellKind { get; }
    public string Executable { get; }
    public string Cwd { get; }
    public int Cols { get; private set; }
    public int Rows { get; private set; }
    public int ProcessId { get; }
    public string Source { get; }
    public DateTimeOffset CreatedAt { get; }
    public DateTime LastActivityUtc { get; private set; }

    public bool IsAlive => !_exited && !_proc.HasExited && !_disposed;
    public bool HasExited => _exited;
    public int ExitCode => _exitCode;
    /// <summary>当前是否有活动连接（用于 detach 保留计时与 UI 状态）。</summary>
    public bool IsAttached { get { lock (_sinkLock) return _sink != null; } }

    /// <summary>进程退出回调（服务层用于审计与状态翻转）。参数：退出码。</summary>
    public Action<PtySession, int>? OnExited { get; set; }

    /// <summary>在伪终端里启动壳进程并接管输出泵。</summary>
    public static PtySession Start(string id, string title, string shellId, string shellKind, string executable, string? arguments, string cwd, int cols, int rows, string source)
    {
        var proc = ConPtyProcess.Spawn(executable, arguments, cwd, cols, rows);
        var session = new PtySession(proc, id, title, shellId, shellKind, executable, cwd, cols, rows, source);
        session._pumpTask = Task.Run(session.PumpOutputAsync);
        // 退出观察者：子进程退出≠输出管道写端必关（ConHost 服务端可能仍持有），
        // 从进程侧兜底判定，避免泵吊在 EOF 上导致会话状态永不翻转。
        _ = Task.Run(() =>
        {
            session._proc.WaitForExit(-1); // INFINITE：进程句柄关闭前必然返回
            if (!session._disposed) session.MarkExited(session._proc.ExitCode, killed: false);
        });
        return session;
    }

    /// <summary>写用户输入（原始 UTF-8 字节，含回车/Ctrl+C 等控制键）。</summary>
    public void WriteInput(byte[] data, int count)
    {
        if (_disposed) throw new InvalidOperationException("会话已关闭");
        if (!IsAlive) throw new InvalidOperationException("会话进程已退出");
        LastActivityUtc = DateTime.UtcNow;

        // 字节流原样入管道（node-pty / xterm.js 式标准基线）。裸 0x03(ETX) 经 ConPTY input 管道
        // 即为有效的 Ctrl+C 中断路径：本机交互式 cmd/pwsh 干净复现实测前台外部命令被中断、回新提示符、
        // shell 存活。前端无选区 Ctrl+C 会发单字节 0x03 到此，直接生效，无需额外"中断"按钮或跨进程侧信道
        // （见 ConPtyProcess.WriteInput remarks 的历史纠偏）。运行中命令的兜底仍是关闭/重开会话。
        _proc.WriteInput(data, count);
    }

    /// <summary>写用户输入（文本，UTF-8 编码后入管道）。</summary>
    public void WriteInput(string text) => WriteInput(Encoding.UTF8.GetBytes(text), Encoding.UTF8.GetByteCount(text));

    /// <summary>已写入环形缓冲的累计字节数。下一次 <see cref="SnapshotSince"/> 用它丢掉更早的屏幕。</summary>
    public long OutputMark { get { lock (_ringLock) return _appended; } }

    /// <summary>环形回放的当前文本（UTF-8；若像 UTF-16LE 则按 Unicode 解）。不摘掉活动 sink。</summary>
    public string SnapshotText() => Decode(CopyRing(0));

    /// <summary>只取 <paramref name="mark"/>（某次 <see cref="OutputMark"/>）之后新增的文本。</summary>
    public string SnapshotSince(long mark) => Decode(CopyRing(mark));

    private byte[] CopyRing(long mark)
    {
        lock (_ringLock)
        {
            var available = mark <= 0 ? _ringLen : _appended - mark;
            if (available <= 0) return Array.Empty<byte>();
            if (available > _ringLen) available = _ringLen;
            var start = (_ringStart + _ringLen - (int)available) % RingCapacity;
            if (start < 0) start += RingCapacity;
            var bytes = new byte[available];
            for (var i = 0; i < available; i++)
                bytes[i] = _ring[(start + i) % RingCapacity];
            return bytes;
        }
    }

    private static string Decode(byte[] bytes)
    {
        if (bytes.Length == 0) return string.Empty;
        if (bytes.Length >= 4 && bytes[1] == 0 && bytes[3] == 0)
            return Encoding.Unicode.GetString(bytes);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>同步窗口尺寸；xterm 前端 fit 后调用。非法值夹紧到 1~500 / 1~200。</summary>
    public void Resize(int cols, int rows)
    {
        cols = Math.Clamp(cols, 1, 500);
        rows = Math.Clamp(rows, 1, 200);
        if (cols == Cols && rows == Rows) return;
        if (_disposed || _exited) return;
        _proc.Resize(cols, rows);
        Cols = cols;
        Rows = rows;
        LastActivityUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// 挂接 sink（新连接）：原子替换旧 sink，返回 attach 前已积累的尾部回放。
    /// 调用方把回放写入连接后再进入实时泵，避免竞态丢字。
    /// </summary>
    public byte[] Attach(IPtySink sink, out bool alreadyExited, out int exitCode)
    {
        lock (_sinkLock)
        {
            _sink = sink;
        }
        alreadyExited = _exited;
        exitCode = _exitCode;
        lock (_ringLock)
        {
            var snapshot = new byte[_ringLen];
            for (var i = 0; i < _ringLen; i++)
                snapshot[i] = _ring[(_ringStart + i) % RingCapacity];
            return snapshot;
        }
    }

    /// <summary>摘除 sink（连接断开）；只影响投递，不影响壳进程存活。</summary>
    public void Detach(IPtySink sink)
    {
        lock (_sinkLock)
        {
            if (_sink == sink) _sink = null;
        }
    }

    /// <summary>关闭会话：终止进程树、停泵、释放伪控制台。幂等。</summary>
    public void Close()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _proc.Dispose();
            MarkExited(_exited ? _exitCode : _proc.ExitCode, killed: true);
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[smart-terminal] PTY 关闭异常 {0}: {1}", Id, ex.Message);
        }
    }

    /// <summary>输出泵：读伪控制台输出 → 环形缓冲 + 投递当前 sink；EOF/异常即判退出。</summary>
    private async Task PumpOutputAsync()
    {
        try
        {
            while (!_disposed)
            {
                var read = await _proc.OutputStream.ReadAsync(_readBuffer.AsMemory(0, _readBuffer.Length)).ConfigureAwait(false);
                if (read <= 0) break;
                AppendRing(_readBuffer, read);
                IPtySink? sink;
                lock (_sinkLock) sink = _sink;
                if (sink != null)
                {
                    try { await sink.SendOutputAsync(_readBuffer, read, CancellationToken.None).ConfigureAwait(false); }
                    catch { /* sink 故障由连接侧 detach */ }
                }
            }
        }
        catch (Exception ex)
        {
            if (!_disposed)
                XTrace.Log.Debug("[smart-terminal] PTY 输出泵结束 {0}: {1}", Id, ex.Message);
        }
        MarkExited(_proc.ExitCode, killed: false);
    }

    private void MarkExited(int exitCode, bool killed)
    {
        if (_exited) return;
        _exited = true;
        _exitCode = exitCode;
        try
        {
            OnExited?.Invoke(this, exitCode);
            IPtySink? sink;
            lock (_sinkLock)
            {
                sink = _sink;
                _sink = null;
            }
            if (sink != null)
            {
                _ = Task.Run(async () =>
                {
                    try { await sink.SendExitAsync(exitCode, CancellationToken.None); } catch { /* 连接已断 */ }
                });
            }
        }
        catch (Exception ex)
        {
            XTrace.Log.Debug("[smart-terminal] PTY 退出回调异常 {0}: {1}", Id, ex.Message);
        }
        _ = killed; // killed 仅日志语义，状态统一走 HasExited
    }

    private void AppendRing(byte[] data, int count)
    {
        lock (_ringLock)
        {
            for (var i = 0; i < count; i++)
            {
                var pos = (_ringStart + _ringLen) % RingCapacity;
                _ring[pos] = data[i];
                if (_ringLen < RingCapacity) _ringLen++;
                else _ringStart = (_ringStart + 1) % RingCapacity; // 满则丢最旧
                _appended++;
            }
        }
    }

    public void Dispose() => Close();
}
