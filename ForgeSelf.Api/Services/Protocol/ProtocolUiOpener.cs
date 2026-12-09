using System.Diagnostics;
using ForgeSelf.Abstractions;
using ForgeSelf.Api.Models;
using ForgeSelf.Api.Security;
using Microsoft.Extensions.Configuration;
using NewLife.Log;

namespace ForgeSelf.Api.Services.Protocol;

/// <summary>
/// 宿主通用浏览器 opener。协议结果带回路由与 query（不含口令），
/// 本类等宿主端口就绪后带 token 打开页面；不认识具体插件页面。
/// </summary>
public static class ProtocolUiOpener
{
    private static volatile ArgProtocolResult? _pending;

    /// <summary>登记一次打开请求；无路由或非交互环境直接忽略。</summary>
    public static void RequestOpen(ArgProtocolResult result)
    {
        if (result is not { Handled: true } || String.IsNullOrWhiteSpace(result.Route)) return;
        if (!Environment.UserInteractive) return;
        if (Environment.GetEnvironmentVariable("FORGESELF_NO_TRAY") == "1") return;
        _pending = result;
    }

    /// <summary>宿主 Web 启动后调用，取走待打开请求。</summary>
    public static void OpenIfRequested()
    {
        var result = Interlocked.Exchange(ref _pending, null);
        if (result is null) return;
        var port = ForgeSetting.Current.PortNumber;
        if (port <= 0) return;
        _ = Task.Run(() => WaitAndOpen(port, result));
    }

    private static void WaitAndOpen(int port, ArgProtocolResult result)
    {
        using var handler = new HttpClientHandler { UseProxy = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(1) };
        for (var i = 0; i < 40; i++)
        {
            try
            {
                using var res = http.GetAsync($"http://127.0.0.1:{port}/api/health").GetAwaiter().GetResult();
                if (res.IsSuccessStatusCode) break;
            }
            catch
            {
                // 端口尚未监听
            }
            Thread.Sleep(250);
        }

        var url = $"http://127.0.0.1:{port}{result.Route}";
        if (!String.IsNullOrWhiteSpace(result.Query))
            url += (result.Query.StartsWith('?') ? "" : "?") + result.Query;
        var token = ReadTokenWithoutRotate();
        if (!String.IsNullOrEmpty(token))
            url += "#token=" + Uri.EscapeDataString(token);

        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            XTrace.Log.Info("[arg-protocol] 已打开浏览器页面（handler={0}）。", result.HandlerId);
        }
        catch (Exception ex)
        {
            XTrace.Log.Warn("[arg-protocol] 打开浏览器失败: {0}", ex.Message);
        }
    }

    private static String? ReadTokenWithoutRotate()
    {
        try
        {
            var cipher = ForgeSetting.Current.ApiToken;
            if (String.IsNullOrEmpty(cipher)) return null;
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables()
                .Build();
            var encryption = new AesSecretEncryptionService(config, new MachineKeyProvider());
            return encryption.TryDecrypt(cipher, out var plain) ? plain : null;
        }
        catch
        {
            return null;
        }
    }
}
