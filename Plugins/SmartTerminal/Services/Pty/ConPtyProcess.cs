using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

/// <summary>
/// Windows ConPTY（伪终端）封装：CreatePseudoConsole + 子进程挂接 + 尺寸调整 + 进程树终止。
/// 这是「真 TTY」的后端底座——子进程认为自己连着控制台，输出保留 ANSI 控制序列，
/// 支持交互式程序（vim/top/ssh 交互登录等）与 TIOCGWINSZ 式的窗口调整。
/// </summary>
/// <remarks>
/// 选型对齐 VS Code / Windows Terminal：Windows 原生 ConPTY，P/Invoke 自包含，不引第三方 NuGet
/// （遵守 AGENTS §5 依赖红线）。仅支持 Windows 10 19H1+（CreatePseudoConsole 起）；
/// 其余平台 <see cref="IsSupported"/> 为 false，上层回退既有管道壳模式。
/// 句柄纪律：CreatePseudoConsole 成功后 hInput/hOutput 两端由系统复制进 ConHost，
/// 应用侧本地副本立即关闭（否则输出管道写端被本地引用吊住，泵等不到 EOF）；
/// 子进程标准句柄必须显式置空（STARTF_USESTDHANDLES + NULL），切断宿主控制台继承，
/// 否则壳进程把宿主管道当 stdin 读到 EOF 即退（exit=0、只见 conpty 初始化序列）。
/// </remarks>
internal sealed class ConPtyProcess : IDisposable
{
    private const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const int STARTF_USESTDHANDLES = 0x00000100; // STARTUPINFO.dwFlags 为 int
    private const uint STILL_ACTIVE = 259;
    // PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = ProcThreadAttributeValue(22, FALSE, TRUE, FALSE)
    // = (22 & 0xFFFF) | PROC_THREAD_ATTRIBUTE_INPUT(0x00020000) = 0x00020016（与 MSDN 示例/多份 C#·Py 实现一致）
    private static readonly UIntPtr AttrPseudoConsole = new(0x00020016);

    private readonly IntPtr _hPty;
    private readonly SafeProcessHandle _process;
    private readonly FileStream _input;
    private readonly FileStream _output;
    private readonly Func<IntPtr, int>? _killPseudoConsole;
    private bool _disposed;

    private ConPtyProcess(
        IntPtr hPty,
        SafeProcessHandle process,
        FileStream input,
        FileStream output,
        int pid,
        Func<IntPtr, int>? killPseudoConsole)
    {
        _hPty = hPty;
        _process = process;
        _input = input;
        _output = output;
        ProcessId = pid;
        _killPseudoConsole = killPseudoConsole;
    }

    public int ProcessId { get; }

    public Stream OutputStream => _output;

    /// <summary>探测 kernel32 是否导出 CreatePseudoConsole（Win10 1809+ 才有）。</summary>
    public static bool ProbeSupport()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            return NativeLibrary.TryGetExport(
                NativeLibrary.Load("kernel32.dll", typeof(ConPtyProcess).Assembly, 0),
                "CreatePseudoConsole", out _);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 在伪终端里启动子进程。
    /// </summary>
    /// <param name="fileName">可执行文件（绝对或 PATH 可寻）。</param>
    /// <param name="arguments">命令行参数（可空）。</param>
    /// <param name="workingDirectory">工作目录（须已存在）。</param>
    /// <param name="cols">初始列数（1~500 由调用方约束）。</param>
    /// <param name="rows">初始行数（1~200 由调用方约束）。</param>
    public static ConPtyProcess Spawn(string fileName, string? arguments, string workingDirectory, int cols, int rows)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("ConPTY 仅支持 Windows；其他平台请沿用管道壳模式。");
        if (cols is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(cols));
        if (rows is < 1 or > 200) throw new ArgumentOutOfRangeException(nameof(rows));

        if (!NativeMethods.CreatePipe(out var inputRead, out var inputWrite, IntPtr.Zero, 0))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe(input) 失败");
        if (!NativeMethods.CreatePipe(out var outputRead, out var outputWrite, IntPtr.Zero, 0))
        {
            inputRead.Dispose();
            inputWrite.Dispose();
            throw new Win32Exception(Marshal.GetLastWin32Error(), "CreatePipe(output) 失败");
        }

        var size = new NativeMethods.COORD { X = (short)cols, Y = (short)rows };
        var hr = NativeMethods.CreatePseudoConsole(size, inputRead, outputWrite, 0, out var hPty);
        if (hr != 0)
        {
            // 未移交成功：四个句柄都还归我们，直接释放。
            inputRead.Dispose(); inputWrite.Dispose();
            outputRead.Dispose(); outputWrite.Dispose();
            throw new Win32Exception(hr, "CreatePseudoConsole 失败");
        }

        // 伪控制台已把这两端复制进 ConHost（EchoCon 官方示例同款），本地副本必须立刻释放：
        // 留着会让输出管道写端始终有本地引用，子进程退出后泵永远等不到 EOF。
        inputRead.Dispose();
        outputWrite.Dispose();

        IntPtr attrList = IntPtr.Zero;
        var attrSize = IntPtr.Zero;
        try
        {
            _ = NativeMethods.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attrSize);
            attrList = Marshal.AllocHGlobal(attrSize);
            if (!NativeMethods.InitializeProcThreadAttributeList(attrList, 1, 0, ref attrSize))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "InitializeProcThreadAttributeList 失败");
            if (!NativeMethods.UpdateProcThreadAttribute(attrList, 0, AttrPseudoConsole, hPty, (UIntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"UpdateProcThreadAttribute(PSEUDOCONSOLE) 失败 err={Marshal.GetLastWin32Error()} hPty={hPty} attrSize={attrSize}");

            var siex = new NativeMethods.STARTUPINFOEXW();
            siex.StartupInfo.cb = Marshal.SizeOf<NativeMethods.STARTUPINFOEXW>();
            // 关键接法（node-pty 同款、本机实证）：显式 STARTF_USESTDHANDLES 且置空三个 std 句柄。
            // 不这样做时子进程会继承宿主进程的 std 句柄（宿主控制台/重定向管道），cmd 读不到
            // 伪控制台输入、把 stdin 当已关闭的流直接以 0 退出——表现为「会话秒挂、只收到
            // conpty 初始化序列」。置空后子进程标准流绑定到伪控制台，输入输出双向贯通。
            siex.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
            siex.StartupInfo.hStdInput = IntPtr.Zero;
            siex.StartupInfo.hStdOutput = IntPtr.Zero;
            siex.StartupInfo.hStdError = IntPtr.Zero;
            siex.lpAttributeList = attrList;

            var commandLine = BuildCommandLine(fileName, arguments);
            var envBlock = BuildEnvironmentBlock();
            var envPtr = GCHandle.Alloc(envBlock, GCHandleType.Pinned);
            try
            {
                if (!NativeMethods.CreateProcessW(
                        null,
                        commandLine,
                        IntPtr.Zero, IntPtr.Zero,
                        false, // 伪控制台经属性表移交，无需句柄继承（node-pty 同款）
                        EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT,
                        envPtr.AddrOfPinnedObject(),
                        workingDirectory,
                        ref siex,
                        out var pi))
                {
                    var err = Marshal.GetLastWin32Error();
                    // 尽量杀掉可能已启动一半的伪控制台
                    NativeMethods.ClosePseudoConsole(hPty);
                    hPty = IntPtr.Zero;
                    inputWrite.Dispose();
                    outputRead.Dispose();
                    throw new Win32Exception(err, $"ConPTY 子进程启动失败：{fileName}（Win32Error={err}）");
                }

                CloseThreadHandle(pi.hThread);
                var process = new SafeProcessHandle(pi.hProcess, true);
                var input = new FileStream(inputWrite, FileAccess.Write);
                var output = new FileStream(outputRead, FileAccess.Read);
                return new ConPtyProcess(hPty, process, input, output, pi.dwProcessId, ResolveKillPseudoConsole());
            }
            finally
            {
                envPtr.Free();
            }
        }
        catch
        {
            if (hPty != IntPtr.Zero) NativeMethods.ClosePseudoConsole(hPty);
            inputWrite.Dispose();
            outputRead.Dispose();
            throw;
        }
        finally
        {
            if (attrList != IntPtr.Zero)
            {
                NativeMethods.DeleteProcThreadAttributeList(attrList);
                Marshal.FreeHGlobal(attrList);
            }
        }
    }

    /// <summary>调整伪终端窗口尺寸（子进程内 TUI 会收到窗口变化并重绘）。</summary>
    public void Resize(int cols, int rows)
    {
        if (cols is < 1 or > 500 || rows is < 1 or > 200) return;
        var hr = NativeMethods.ResizePseudoConsole(_hPty, new NativeMethods.COORD { X = (short)cols, Y = (short)rows });
        if (hr != 0) throw new Win32Exception(hr, "ResizePseudoConsole 失败");
    }

    /// <summary>写输入字节（按键流），同步短写。</summary>
    /// <remarks>
    /// 原样透传字节流（node-pty 式基线），不对 0x03(ETX/Ctrl+C) 做进程级特殊处理。
    /// 已实测：跨进程 AttachConsole(child)+GenerateConsoleCtrlEvent 既不能可靠打断 ConPTY
    /// 前台命令，又会把宿主自身控制台 FreeConsole 掉（无同控制台进程可回附，无法恢复），
    /// 危及运行实例 :51888（AGENTS §5 红线），故不引入该侧信道。Ctrl+C 语义限制见
    /// PtySession.WriteInput 注释与 05-evidence 走查记录。
    /// </remarks>
    public void WriteInput(byte[] data, int count)
    {
        _input.Write(data, 0, count);
        _input.Flush();
    }

    public bool HasExited
    {
        get
        {
            if (_disposed) return true;
            return !IsProcessActive();
        }
    }

    public int ExitCode
    {
        get
        {
            if (NativeMethods.GetExitCodeProcess(_process, out var code))
                return unchecked((int)code);
            return -1;
        }
    }

    /// <summary>阻塞等待子进程退出（后台线程用）。</summary>
    public bool WaitForExit(int millisecondsTimeout)
        => NativeMethods.WaitForSingleObject(_process, (uint)millisecondsTimeout) == 0;

    /// <summary>终止进程树：优先 KillPseudoConsole（Win11 22H2+），否则强杀直接子进程。</summary>
    public void Kill()
    {
        try
        {
            if (_killPseudoConsole != null)
            {
                _killPseudoConsole(_hPty);
                // KillPseudoConsole 只杀树，不关句柄；再兜底确保直接子进程退出
                NativeMethods.TerminateProcess(_process, 1);
                return;
            }
        }
        catch { /* 走兜底 */ }
        NativeMethods.TerminateProcess(_process, 1);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { Kill(); } catch { /* 尽力 */ }
        try { WaitForExit(1000); } catch { /* 尽力 */ }
        try
        {
            NativeMethods.ClosePseudoConsole(_hPty);
        }
        catch { /* 尽力 */ }
        _input.Dispose();
        _output.Dispose();
        _process.Dispose();
    }

    private bool IsProcessActive()
        => NativeMethods.GetExitCodeProcess(_process, out var code) && code == STILL_ACTIVE;

    private static Func<IntPtr, int>? ResolveKillPseudoConsole()
    {
        try
        {
            if (!NativeLibrary.TryGetExport(
                    NativeLibrary.Load("kernel32.dll", typeof(ConPtyProcess).Assembly, 0),
                    "KillPseudoConsole", out var addr))
                return null;
            var fn = Marshal.GetDelegateForFunctionPointer<KillPseudoConsoleDelegate>(addr);
            return ptr => fn(ptr);
        }
        catch
        {
            return null;
        }
    }

    private delegate int KillPseudoConsoleDelegate(IntPtr hPC);

    private static void CloseThreadHandle(IntPtr hThread)
    {
        try { NativeMethods.CloseHandle(hThread); } catch { /* 忽略 */ }
    }

    /// <summary>拼命令行：路径含空格时加引号（Windows CreateProcess 命令行解析约定）。</summary>
    internal static string BuildCommandLine(string fileName, string? arguments)
    {
        var exe = fileName.Contains(' ', StringComparison.Ordinal) && !fileName.StartsWith('"')
            ? $"\"{fileName}\""
            : fileName;
        return string.IsNullOrWhiteSpace(arguments) ? exe : $"{exe} {arguments}";
    }

    /// <summary>构造子进程环境块（继承当前进程环境 + 终端标记）。空串 = 数组，交由 CreateProcess 传 null 继承。</summary>
    private static byte[]? BuildEnvironmentBlock()
    {
        var dict = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            var key = (string)entry.Key;
            dict[key] = entry.Value as string ?? string.Empty;
        }
        // 让 TUI 程序按 xterm-256color 出控制序列，前端 xterm.js 原生支持。
        dict["TERM"] = "xterm-256color";
        dict["WT_SESSION"] = Guid.NewGuid().ToString("N");
        dict["FORGESELF_PTY"] = "1";

        var sb = new System.Text.StringBuilder();
        foreach (var kv in dict)
            sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
        sb.Append('\0');
        return System.Text.Encoding.Unicode.GetBytes(sb.ToString());
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct STARTUPINFOW
        {
            public int cb;
            public IntPtr lpReserved;
            public IntPtr lpDesktop;
            public IntPtr lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute;
            public int dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct STARTUPINFOEXW
        {
            public STARTUPINFOW StartupInfo;
            public IntPtr lpAttributeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CreatePipe(out SafeFileHandle hReadPipe, out SafeFileHandle hWritePipe, IntPtr lpPipeAttributes, int nSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern int CreatePseudoConsole(COORD size, SafeFileHandle hInput, SafeFileHandle hOutput, uint dwFlags, out IntPtr phPC);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern int ResizePseudoConsole(IntPtr hPC, COORD size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern int ClosePseudoConsole(IntPtr hPC);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, UIntPtr attribute, IntPtr lpValue, UIntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool CreateProcessW(
            string? lpApplicationName,
            string lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string? lpCurrentDirectory,
            ref STARTUPINFOEXW lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetExitCodeProcess(SafeProcessHandle hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateProcess(SafeProcessHandle hProcess, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(SafeHandle hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GenerateConsoleCtrlEvent(uint dwCtrlEvent, uint dwProcessGroupId);

        public delegate bool HandlerRoutine(uint ctrlType);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetConsoleCtrlHandler(HandlerRoutine? handlerRoutine, bool add);
    }
}
