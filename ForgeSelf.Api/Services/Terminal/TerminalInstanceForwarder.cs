using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ForgeSelf.Api.Models;
using ForgeSelf.Api.Security;
using Microsoft.Extensions.Configuration;

namespace ForgeSelf.Api.Services.Terminal;

/// <summary>
/// 第二个宿主进程把原始启动参数交给已经在听的实例，然后退出。
/// 不识别参数、不建会话；只解密已有令牌，解密失败不重新生成，避免换掉运行实例的密钥。
/// </summary>
public static class TerminalInstanceForwarder
{
    /// <summary>
    /// 转交原始参数。
    /// </summary>
    /// <param name="args">原始启动参数。</param>
    /// <param name="handled">常驻实例是否有插件协议命中。</param>
    /// <returns>true 已送达（无论是否命中）；false 未送达。</returns>
    public static bool TryForward(string[] args, out bool handled)
    {
        handled = false;
        if (args is null || args.Length == 0) return false;
        if (!TryReadCredential(out var port, out var token))
            return false;

        using var handler = new HttpClientHandler { UseProxy = false };
        // 建 SSH 会话实测约 2.2 秒，2 秒超时会把已命中的请求误判为"没送达"。
        // 端口未监听时连接被拒是瞬时失败，不消耗这个预算，故放宽到 30 秒不影响探活速度。
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        var payload = JsonSerializer.Serialize(new
        {
            args,
            source = "forward"
        });

        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(
                    HttpMethod.Post,
                    $"http://127.0.0.1:{port}/api/protocol/inbound")
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var res = http.Send(req);
                if ((int)res.StatusCode is 200 or 202)
                {
                    TryReadHandled(res, out handled);
                    return true;
                }
            }
            catch
            {
                // 实例刚占住互斥量、端口尚未开始听
            }

            Thread.Sleep(300);
        }

        return false;
    }

    private static void TryReadHandled(HttpResponseMessage response, out bool handled)
    {
        handled = false;
        try
        {
            var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("handled", out var flag))
                handled = flag.GetBoolean();
        }
        catch
        {
            // 响应体不可解析时按未命中处理，不影响“已送达”判定。
        }
    }

    internal static bool TryReadCredential(out int port, out string token)
    {
        port = 0;
        token = "";
        try
        {
            port = ForgeSetting.Current.PortNumber;
            if (port <= 0) return false;

            var cipher = ForgeSetting.Current.ApiToken;
            if (String.IsNullOrEmpty(cipher)) return false;

            var config = new ConfigurationBuilder()
                .SetBasePath(Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location)
                             ?? AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables()
                .Build();
            var encryption = new AesSecretEncryptionService(config, new MachineKeyProvider());
            if (!encryption.TryDecrypt(cipher, out var plain) || String.IsNullOrEmpty(plain))
                return false;
            token = plain;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
