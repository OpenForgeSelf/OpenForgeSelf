using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ForgeSelf.Abstractions;

namespace ForgeSelf.Api.Plugins.Dev;

/// <summary>
/// dev-only shadow-copy 装载：把插件产物复制到 <c>%TEMP%/forge-dev-shadow/&lt;pluginId&gt;/&lt;contentHash&gt;/</c>，
/// ALC 从副本加载 —— 源 DLL 不被进程 mmap 锁定，因此可反复「重新编译 → 同版本热重载」，
/// 彻底绕开 <c>PluginVersionService.UpdatePlugin</c> 的版本严格递增校验与 DLL 独占锁。
/// </summary>
/// <remarks>
/// 关键约束：
/// 1. <b>排除宿主共享程序集</b>（ForgeSelf.* / NewLife.* / XCode / MX 的 dll+pdb，名单与
///    <c>scripts/publish-plugin.ps1:145-149</c> 一致）—— 它们由宿主默认 ALC 加载，混入副本会造成类型身份分裂
///    （packaging-upgrade-backup.md R8②：宿主启动即崩）。
/// 2. <c>AssemblyDependencyResolver</c> 依赖入口旁的 <c>.deps.json</c> 解析私有依赖 → 必须<b>整目录复制</b>
///    （含 deps.json 与全部私有依赖），否则插件 NuGet 依赖解析失败。
/// 3. <b>npm 依赖树不参与 shadow</b>：<c>node_modules</c> 目录（任意层级）整棵子树排除。
///    理由：shadow 只需「可被 ALC 装载的程序集 + 其私有依赖」，而 npm 依赖树动辄十万级文件
///    （实测 AgentHub bin 95,539 文件 / 541 MB，其中 node_modules 占 95,500 文件），
///    全量哈希 + 全量复制会把宿主启动拖成 ~10 分钟（2026-12-13 P0：宿主绑定端口前挂起）。
///    <b>只排目录名，不排 dll / deps.json / json</b>——NuGet 私有依赖必须照旧整目录复制。
///    依赖运行时不在副本里的插件（如 AgentHub 的 OAR Worker）走<b>源码树</b>入口，
///    见 <c>AgentHubPlugin.ResolveOarWorkerOptions</c>（按 <c>AppContext.BaseDirectory</c> 向上探测
///    <c>Plugins/AgentHub/RuntimeWorker/dist/index.js</c>），与 shadow 副本无关。
/// 4. 目录名 = 内容哈希：产物变化自然产生新目录；旧目录在旧 ALC 卸载后于下次 Prepare 时尽力删除
///    （仍被锁的跳过，不阻塞），dev 宿主启动时全量清扫，保证无泄漏（AC-6）。
/// 5. 仅 dev 总闸下使用；Production 调用方不触碰本类。
/// </remarks>
public static class PluginShadowCopy
{
    /// <summary>shadow 根目录名（%TEMP% 下）。</summary>
    public const string RootFolderName = "forge-dev-shadow";

    /// <summary>宿主共享程序集文件名匹配（与 publish-plugin.ps1 排除名单一致；dll 与 pdb 同名单）。</summary>
    private static readonly Func<string, bool> IsHostSharedAssembly = fileName =>
        Regex.IsMatch(fileName, @"^ForgeSelf\..*\.(dll|pdb)$", RegexOptions.IgnoreCase) ||
        Regex.IsMatch(fileName, @"^NewLife\..*\.(dll|pdb)$", RegexOptions.IgnoreCase) ||
        Regex.IsMatch(fileName, @"^(XCode|MX)\.(dll|pdb)$", RegexOptions.IgnoreCase);

    /// <summary>
    /// 不参与 shadow 的<b>目录名</b>（任意层级，命中即整棵子树排除）。
    /// <para>
    /// <c>node_modules</c> —— npm/pnpm 依赖树。实测 AgentHub 构建产物 95,539 文件 / 541 MB，
    /// 其中 <c>RuntimeWorker/node_modules</c> 占 95,500 文件（<c>.pnpm</c> store 占 93,162）。
    /// shadow 只需 ALC 可装载的程序集及其私有依赖，npm 依赖树与装载无关，排除后副本从
    /// 95,539 文件降到 39 文件，宿主启动从 ~10 分钟回到秒级。
    /// </para>
    /// <para>
    /// <b>刻意不排</b>：<c>dist</c>（AgentHub 的 OAR Worker 入口 <c>RuntimeWorker/dist/index.js</c>）、
    /// 任何 <c>.dll</c> / <c>.deps.json</c> / <c>.json</c> —— 前者是 Worker 入口，后两者是
    /// <c>AssemblyDependencyResolver</c> 的硬需求。其它巨型目录按实测体积再议，不预置。
    /// </para>
    /// </summary>
    private static readonly HashSet<string> ExcludedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules"
    };

    /// <summary>该目录名是否整棵子树排除（不参与 hash 与 copy）。</summary>
    private static bool IsExcludedDirectory(string directoryName) =>
        ExcludedDirectoryNames.Contains(directoryName);

    /// <summary>已为各插件准备的 shadow 入口路径（diagnostics 用）。</summary>
    private static readonly ConcurrentDictionary<string, string> Prepared = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>shadow 根目录绝对路径。</summary>
    public static string ShadowRoot => Path.Combine(Path.GetTempPath(), RootFolderName);

    /// <summary>
    /// 解析插件的 shadow 入口程序集路径；无法解析源产物时返回 null（调用方回落原路径/内嵌逻辑）。
    /// </summary>
    /// <param name="metadata">插件元数据（PluginDirectory 必须已填充）。</param>
    /// <param name="resolvedPath">宿主常规解析得到的入口路径（可为 null —— 源码树布局下常规解析会失败）。</param>
    /// <returns>shadow 入口 DLL 绝对路径；无可用源产物时 null。</returns>
    public static string? Prepare(PluginMetadata metadata, string? resolvedPath)
    {
        var pluginDir = metadata.PluginDirectory;
        if (string.IsNullOrWhiteSpace(pluginDir) || string.IsNullOrWhiteSpace(metadata.EntryAssembly))
            return null;

        // 1. 定位源入口：常规解析结果 → 源码树 bin/<config>/<tfm> 回退。
        var sourceDir = resolvedPath != null
            ? Path.GetDirectoryName(resolvedPath)
            : ResolveSourceBinDirectory(pluginDir);
        if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
            return null;

        var sourceEntry = Path.Combine(sourceDir, metadata.EntryAssembly);
        if (!File.Exists(sourceEntry))
            return null;

        try
        {
            // 2. 内容寻址目录名：对（相对路径 + 文件内容哈希）全量聚合，产物任何变化 → 新目录。
            //    参与集合只枚举一次，哈希与复制共用同一份 → 两者集合必然一致。
            var files = EnumerateShadowFiles(sourceDir);
            var hash = ComputeDirectoryHash(sourceDir, files);
            var targetDir = Path.Combine(ShadowRoot, metadata.Id, hash);

            if (!Directory.Exists(targetDir))
            {
                CopyDirectory(sourceDir, targetDir, files);
            }

            var targetEntry = Path.Combine(targetDir, metadata.EntryAssembly);
            if (!File.Exists(targetEntry))
                return null;

            Prepared[metadata.Id] = targetEntry;

            // 3. 尽力清理同插件其它 hash 目录：旧 ALC 已卸载时其文件不再被锁，可删；
            //    仍被锁（并发实例/卸载失败）则跳过，不阻塞本次装载。
            PruneSiblings(metadata.Id, hash);
            return targetEntry;
        }
        catch (Exception ex)
        {
            // shadow 失败不致命：调用方回落原路径（行为等同改动前），仅记日志。
            NewLife.Log.XTrace.Log.Warn("dev shadow copy 失败（回落直接装载）[{0}]: {1}", metadata.Id, ex.Message);
            return null;
        }
    }

    /// <summary>获取指定插件最近一次准备的 shadow 入口路径；未准备过返回 null。</summary>
    public static string? GetShadowPath(string pluginId) =>
        Prepared.TryGetValue(pluginId, out var p) ? p : null;

    /// <summary>shadow 目录统计（diagnostics 用）：插件数 / 目录数 / 总字节数。</summary>
    public static (int PluginCount, int DirCount, long TotalBytes) GetStats()
    {
        var pluginCount = 0;
        var dirCount = 0;
        long total = 0;

        if (!Directory.Exists(ShadowRoot))
            return (0, 0, 0);

        foreach (var pluginDir in Directory.GetDirectories(ShadowRoot))
        {
            pluginCount++;
            foreach (var hashDir in Directory.GetDirectories(pluginDir))
            {
                dirCount++;
                total += SumSize(hashDir);
            }
        }

        return (pluginCount, dirCount, total);
    }

    /// <summary>dev 宿主启动清扫：删除所有「未被进程锁定」的 shadow 目录（活跃实例的目录被锁自动跳过）。</summary>
    public static void CleanupUnlocked()
    {
        if (!Directory.Exists(ShadowRoot))
            return;

        foreach (var pluginDir in Directory.GetDirectories(ShadowRoot))
        {
            foreach (var hashDir in Directory.GetDirectories(pluginDir))
            {
                TryDeleteDirectory(hashDir);
            }

            // 插件目录空了也一并删
            if (!Directory.EnumerateFileSystemEntries(pluginDir).Any())
            {
                TryDeleteDirectory(pluginDir);
            }
        }
    }

    /// <summary>
    /// 源码树布局解析：插件目录下 <c>bin/&lt;config&gt;/&lt;tfm&gt;</c>（DevMode.BuildConfiguration / TargetFramework，
    /// 可经 FORGESELF_DEV_CONFIG / FORGESELF_DEV_TFM 覆盖）。
    /// </summary>
    private static string? ResolveSourceBinDirectory(string pluginDir)
    {
        var bin = Path.Combine(pluginDir, "bin", DevMode.BuildConfiguration, DevMode.TargetFramework);
        return Directory.Exists(bin) ? bin : null;
    }

    private static long SumSize(string dir)
    {
        long sum = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try { sum += new FileInfo(f).Length; } catch { /* 文件被并发删除时忽略 */ }
            }
        }
        catch { /* 目录被并发删除时忽略 */ }

        return sum;
    }

    /// <summary>
    /// 枚举参与 shadow 的文件集合（相对路径，已排序）。
    /// <para>
    /// <b>唯一真源</b>：哈希与复制共用本结果 → 参与集合必然一致（不会出现「哈希算了却没复制」）。
    /// </para>
    /// <para>
    /// 过滤规则（两条）：
    /// ① 目录名命中 <see cref="ExcludedDirectoryNames"/>（<c>node_modules</c>）→ 整棵子树不进入集合；
    /// ② 文件名命中 <see cref="IsHostSharedAssembly"/> → 单文件不进入集合。
    /// 其余文件（dll / deps.json / json / pdb / 任意扩展名）一律保留。
    /// </para>
    /// </summary>
    /// <param name="sourceDir">插件源产物目录（bin/&lt;config&gt;/&lt;tfm&gt;）。</param>
    /// <returns>相对路径列表，按 OrdinalIgnoreCase 排序（保证 hash 稳定）。</returns>
    private static List<string> EnumerateShadowFiles(string sourceDir)
    {
        var results = new List<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(sourceDir);

        while (pending.Count > 0)
        {
            var dir = pending.Pop();

            // 防联接/符号链接成环：物理键相同即已访问过。
            var key = PhysicalKey(dir, out var unresolvable);
            if (unresolvable) continue;
            if (!visited.Add(key)) continue;

            string[] subDirs;
            try { subDirs = Directory.GetDirectories(dir); }
            catch { continue; } // 目录被并发删除 / 无权限 → 跳过，不阻塞装载

            foreach (var sub in subDirs)
            {
                // ① 排除目录整棵子树（node_modules 等）——遍历时不进入，天然不枚举、不哈希、不复制。
                if (IsExcludedDirectory(Path.GetFileName(sub))) continue;
                pending.Push(sub);
            }

            try
            {
                foreach (var file in Directory.GetFiles(dir))
                {
                    var rel = Path.GetRelativePath(sourceDir, file);
                    // ② 排除宿主共享程序集。
                    if (IsHostSharedAssembly(Path.GetFileName(rel))) continue;
                    results.Add(rel);
                }
            }
            catch { /* 目录被并发删除时忽略 */ }
        }

        results.Sort(StringComparer.OrdinalIgnoreCase);
        return results;
    }

    /// <summary>
    /// 取目录的物理标识：普通目录用其自身路径；联接/符号链接解析到最终目标。
    /// 解析不出最终目标（悬空链接）→ 判定为不可遍历，避免成环。
    /// </summary>
    private static string PhysicalKey(string dir, out bool unresolvable)
    {
        unresolvable = false;
        try
        {
            var info = new DirectoryInfo(dir);
            if ((info.Attributes & FileAttributes.ReparsePoint) == 0) return dir;

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            if (target == null)
            {
                unresolvable = true;
                return dir;
            }

            return target.FullName;
        }
        catch
        {
            unresolvable = true;
            return dir;
        }
    }

    /// <summary>
    /// 内容寻址哈希：对参与集合的（相对路径 + 文件内容哈希）聚合。
    /// 参与集合由调用方给出（与复制用的是同一份），故「产物变化 → 新目录名」的语义保持不变。
    /// </summary>
    private static string ComputeDirectoryHash(string sourceDir, IReadOnlyList<string> files)
    {
        using var sha = SHA256.Create();

        foreach (var rel in files)
        {
            var nameBytes = Encoding.UTF8.GetBytes(rel.ToLowerInvariant());
            sha.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);

            var content = SHA256.HashData(File.ReadAllBytes(Path.Combine(sourceDir, rel)));
            sha.TransformBlock(content, 0, content.Length, null, 0);
        }

        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant()[..12];
    }

    /// <summary>
    /// 整目录复制参与集合：入口 dll、<c>.deps.json</c> 与全部 NuGet 私有依赖 dll 都照旧复制
    /// （只排除宿主共享程序集与已排除的依赖目录）。
    /// </summary>
    private static void CopyDirectory(string sourceDir, string targetDir, IReadOnlyList<string> files)
    {
        Directory.CreateDirectory(targetDir);

        foreach (var rel in files)
        {
            var target = Path.Combine(targetDir, rel);
            var targetParent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(targetParent))
                Directory.CreateDirectory(targetParent);

            File.Copy(Path.Combine(sourceDir, rel), target, true);
        }
    }

    private static void PruneSiblings(string pluginId, string keepHash)
    {
        var pluginShadowDir = Path.Combine(ShadowRoot, pluginId);
        if (!Directory.Exists(pluginShadowDir))
            return;

        foreach (var dir in Directory.GetDirectories(pluginShadowDir))
        {
            if (string.Equals(Path.GetFileName(dir), keepHash, StringComparison.OrdinalIgnoreCase))
                continue;

            TryDeleteDirectory(dir);
        }
    }

    /// <summary>尽力删除：被锁（活跃 ALC 映射中）则跳过，绝不让清理阻塞装载。</summary>
    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // 被锁定/并发占用 → 保留，等下次清扫
        }
    }
}
