using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace ForgeSelf.Api.Plugins.SmartTerminal.Services;

/// <summary>
/// PTY WebSocket 泵：ttyd 风格协议——
/// 二进制帧 = 终端原始字节流（双向：客户→壳为输入，壳→客户为输出）；
/// 文本帧 = JSON 控制消息（客户：{"type":"resize","cols":n,"rows":n}；服务：{"type":"ready"…}/{"type":"exit"…}）。
/// 连接断开仅 detach，会话进程保留（重连回放环形缓冲尾部）。
/// </summary>
public static class PtyWebSocketPump
{
    private const int ReceiveChunk = 16 * 1024;
    private const int MaxControlBytes = 64 * 1024;
    private const int MaxInputBytes = 1024 * 1024;

    public static async Task RunAsync(PtySession session, WebSocket ws, CancellationToken ct)
    {
        var sink = new WebSocketSink(ws);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var replay = session.Attach(sink, out var alreadyExited, out var exitCode);
        try
        {
            if (alreadyExited)
            {
                await sink.SendTextAsync(new JsonObject
                {
                    ["type"] = "exit",
                    ["code"] = exitCode,
                }.ToJsonString(), lifetime.Token).ConfigureAwait(false);
                await CloseQuietly(ws, lifetime.Token).ConfigureAwait(false);
                return;
            }

            await sink.SendTextAsync(new JsonObject
            {
                ["type"] = "ready",
                ["cols"] = session.Cols,
                ["rows"] = session.Rows,
            }.ToJsonString(), lifetime.Token).ConfigureAwait(false);

            if (replay.Length > 0)
                await sink.SendOutputAsync(replay, replay.Length, lifetime.Token).ConfigureAwait(false);

            var buffer = new byte[ReceiveChunk];
            var message = new MemoryStream();
            while (ws.State == WebSocketState.Open && !lifetime.IsCancellationRequested)
            {
                WebSocketReceiveResult result;
                try
                {
                    result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), lifetime.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { break; }
                catch (WebSocketException) { break; }

                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                message.Write(buffer, 0, result.Count);
                if (message.Length > MaxInputBytes)
                {
                    message.SetLength(0);
                    await CloseQuietly(ws, lifetime.Token).ConfigureAwait(false);
                    break;
                }
                if (!result.EndOfMessage) continue;

                var payload = message.ToArray();
                message.SetLength(0);
                try
                {
                    if (result.MessageType == WebSocketMessageType.Text)
                        HandleControl(session, Encoding.UTF8.GetString(payload));
                    else
                        session.WriteInput(payload, payload.Length);
                }
                catch (InvalidOperationException)
                {
                    // 进程刚退出：提示后收尾
                    await sink.SendExitAsync(session.ExitCode, CancellationToken.None).ConfigureAwait(false);
                    break;
                }
            }

            if (ws.State == WebSocketState.Open || ws.State == WebSocketState.CloseReceived)
                await CloseQuietly(ws, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            session.Detach(sink);
        }
    }

    private static void HandleControl(PtySession session, string json)
    {
        if (json.Length > MaxControlBytes) return;
        JsonNode? node;
        try { node = JsonNode.Parse(json); } catch { return; }
        var type = node?["type"]?.GetValue<string>();
        switch (type)
        {
            case "resize":
            {
                var cols = node?["cols"]?.GetValue<int>() ?? 0;
                var rows = node?["rows"]?.GetValue<int>() ?? 0;
                if (cols > 0 && rows > 0) session.Resize(cols, rows);
                break;
            }
            case "ping":
                break; // keep-alive，无需回包（WS 协议层自带 ping）
        }
    }

    private static async Task CloseQuietly(WebSocket ws, CancellationToken ct)
    {
        try
        {
            if (ws.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "pty detached", ct).ConfigureAwait(false);
        }
        catch { /* 断线即终态 */ }
    }

    /// <summary>单连接的 WS 投递器：写锁串行化（WebSocket 不允许多任务并发写）。</summary>
    private sealed class WebSocketSink : IPtySink
    {
        private readonly WebSocket _ws;
        private readonly SemaphoreSlim _writeLock = new(1, 1);
        private int _broken;

        public WebSocketSink(WebSocket ws) => _ws = ws;

        public Task SendOutputAsync(byte[] data, int count, CancellationToken ct)
            => SendAsync(new ArraySegment<byte>(data, 0, count), WebSocketMessageType.Binary, true, ct);

        public Task SendTextAsync(string json, CancellationToken ct)
            => SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct);

        public async Task SendExitAsync(int exitCode, CancellationToken ct)
        {
            var json = new JsonObject { ["type"] = "exit", ["code"] = exitCode }.ToJsonString();
            await SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);
            await CloseQuietly(_ws, ct).ConfigureAwait(false);
        }

        private async Task SendAsync(ArraySegment<byte> payload, WebSocketMessageType type, bool endOfMessage, CancellationToken ct)
        {
            if (Volatile.Read(ref _broken) != 0) return;
            if (_ws.State != WebSocketState.Open) { Volatile.Write(ref _broken, 1); return; }
            await _writeLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_ws.State == WebSocketState.Open)
                    await _ws.SendAsync(payload, type, endOfMessage, ct).ConfigureAwait(false);
            }
            catch
            {
                Volatile.Write(ref _broken, 1);
            }
            finally
            {
                _writeLock.Release();
            }
        }
    }
}
