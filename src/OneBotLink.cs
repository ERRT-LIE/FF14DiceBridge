using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace FF14DiceBridge;

/// <summary>
/// OneBot v11 实现端的 WebSocket 客户端：主动连到海豹核心开的 /ws 端点，断线自动重连。
/// 帧由自己编解码（客户端发出的帧必须 mask，服务端帧不 mask）。
/// </summary>
public sealed class OneBotLink : IDisposable
{
    private const string WsGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
    private const int MaxFrameBytes = 8 * 1024 * 1024;

    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private TcpClient _tcp;
    private NetworkStream _stream;
    private CancellationTokenSource _cts;
    private volatile bool _connected;

    public event Action<string> OnLog;
    public event Action OnConnected;
    public event Action OnDisconnected;
    public event Action<string> OnText;

    public string Url { get; set; } = "ws://127.0.0.1:54131/ws";

    public long SelfId { get; set; } = 10000;

    public bool Connected => _connected;

    public void Start(string url, long selfId)
    {
        Url = url;
        SelfId = selfId;
        StopLoop();
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void StopLoop()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // ignore
        }

        _cts = null;
        CloseSocket();
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await ConnectAndPumpAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                OnLog?.Invoke("连接海豹失败: " + ex.Message);
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            OnLog?.Invoke("3 秒后重连 " + Url);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task ConnectAndPumpAsync(CancellationToken token)
    {
        var uri = new Uri(Url);
        var host = uri.Host;
        var port = uri.Port;
        var path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;

        var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port, token).ConfigureAwait(false);
        var stream = tcp.GetStream();

        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        var request = "GET " + path + " HTTP/1.1\r\n" +
                      "Host: " + host + ":" + port + "\r\n" +
                      "Upgrade: websocket\r\n" +
                      "Connection: Upgrade\r\n" +
                      "Sec-WebSocket-Key: " + key + "\r\n" +
                      "Sec-WebSocket-Version: 13\r\n" +
                      "X-Self-ID: " + SelfId + "\r\n" +
                      "X-Client-Role: Universal\r\n" +
                      "User-Agent: FF14DiceBridge/1.0\r\n" +
                      "\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(request), token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);

        var header = await ReadHeaderAsync(stream, token).ConfigureAwait(false);
        if (header == null || !header.Contains("101"))
        {
            tcp.Dispose();
            throw new InvalidOperationException("握手被拒绝: " + (header == null ? "(无响应)" : header.Split('\n')[0]));
        }

        var expected = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + WsGuid)));
        if (!header.Contains(expected, StringComparison.Ordinal))
        {
            tcp.Dispose();
            throw new InvalidOperationException("Sec-WebSocket-Accept 校验失败");
        }

        _tcp = tcp;
        _stream = stream;
        _connected = true;
        OnLog?.Invoke("已连上海豹核心 " + Url);
        OnConnected?.Invoke();

        try
        {
            await PumpAsync(stream, token).ConfigureAwait(false);
        }
        finally
        {
            _connected = false;
            CloseSocket();
            OnDisconnected?.Invoke();
        }
    }

    private static async Task<string> ReadHeaderAsync(NetworkStream stream, CancellationToken token)
    {
        var buffer = new List<byte>(1024);
        var one = new byte[1];
        while (buffer.Count < 16384)
        {
            if (await stream.ReadAsync(one.AsMemory(0, 1), token).ConfigureAwait(false) == 0)
            {
                return null;
            }

            buffer.Add(one[0]);
            var count = buffer.Count;
            if (count >= 4 && buffer[count - 1] == (byte)'\n' && buffer[count - 2] == (byte)'\r' &&
                buffer[count - 3] == (byte)'\n' && buffer[count - 4] == (byte)'\r')
            {
                break;
            }
        }

        return Encoding.ASCII.GetString(buffer.ToArray());
    }

    private async Task PumpAsync(NetworkStream stream, CancellationToken token)
    {
        var header = new byte[2];
        var pending = new MemoryStream();

        while (!token.IsCancellationRequested)
        {
            if (!await ReadExactAsync(stream, header, token).ConfigureAwait(false))
            {
                return;
            }

            var fin = (header[0] & 0x80) != 0;
            var opcode = header[0] & 0x0F;
            var masked = (header[1] & 0x80) != 0;
            long length = header[1] & 0x7F;

            if (length == 126)
            {
                var ext = new byte[2];
                if (!await ReadExactAsync(stream, ext, token).ConfigureAwait(false))
                {
                    return;
                }

                length = (ext[0] << 8) | ext[1];
            }
            else if (length == 127)
            {
                var ext = new byte[8];
                if (!await ReadExactAsync(stream, ext, token).ConfigureAwait(false))
                {
                    return;
                }

                length = 0;
                for (var i = 0; i < 8; i++)
                {
                    length = (length << 8) | ext[i];
                }
            }

            if (length < 0 || length > MaxFrameBytes)
            {
                return;
            }

            var mask = new byte[4];
            if (masked && !await ReadExactAsync(stream, mask, token).ConfigureAwait(false))
            {
                return;
            }

            var payload = new byte[length];
            if (length > 0 && !await ReadExactAsync(stream, payload, token).ConfigureAwait(false))
            {
                return;
            }

            if (masked)
            {
                for (var i = 0; i < payload.Length; i++)
                {
                    payload[i] ^= mask[i & 3];
                }
            }

            switch (opcode)
            {
                case 0x1:
                case 0x0:
                    pending.Write(payload, 0, payload.Length);
                    if (fin)
                    {
                        var text = Encoding.UTF8.GetString(pending.ToArray());
                        pending.SetLength(0);
                        OnText?.Invoke(text);
                    }

                    break;

                case 0x8:
                    await SendRawAsync(Array.Empty<byte>(), 0x8, token).ConfigureAwait(false);
                    return;

                case 0x9:
                    await SendRawAsync(payload, 0xA, token).ConfigureAwait(false);
                    break;

                case 0xA:
                    break;
            }
        }
    }

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken token)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), token)
                .ConfigureAwait(false);
            if (read == 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }

    /// <summary>线程安全地发一帧文本，失败返回 false（不抛异常）。</summary>
    public bool SendText(string text)
    {
        if (!_connected)
        {
            return false;
        }

        try
        {
            SendRawAsync(Encoding.UTF8.GetBytes(text), 0x1, CancellationToken.None).GetAwaiter().GetResult();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task SendRawAsync(byte[] payload, int opcode, CancellationToken token)
    {
        var stream = _stream;
        if (stream == null)
        {
            return;
        }

        var header = new List<byte>(14) { (byte)(0x80 | opcode) };
        var length = payload.Length;
        var masked = true;
        if (length < 126)
        {
            header.Add((byte)((masked ? 0x80 : 0) | length));
        }
        else if (length <= 0xFFFF)
        {
            header.Add((byte)((masked ? 0x80 : 0) | 126));
            header.Add((byte)(length >> 8));
            header.Add((byte)(length & 0xFF));
        }
        else
        {
            header.Add((byte)((masked ? 0x80 : 0) | 127));
            for (var i = 7; i >= 0; i--)
            {
                header.Add((byte)((length >> (8 * i)) & 0xFF));
            }
        }

        var maskKey = RandomNumberGenerator.GetBytes(4);
        header.AddRange(maskKey);

        var framed = new byte[payload.Length];
        for (var i = 0; i < payload.Length; i++)
        {
            framed[i] = (byte)(payload[i] ^ maskKey[i & 3]);
        }

        await _writeLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(header.ToArray(), token).ConfigureAwait(false);
            if (framed.Length > 0)
            {
                await stream.WriteAsync(framed, token).ConfigureAwait(false);
            }

            await stream.FlushAsync(token).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private void CloseSocket()
    {
        _connected = false;
        try
        {
            _stream?.Dispose();
        }
        catch
        {
            // ignore
        }

        try
        {
            _tcp?.Dispose();
        }
        catch
        {
            // ignore
        }

        _stream = null;
        _tcp = null;
    }

    public void Dispose()
    {
        StopLoop();
        _writeLock.Dispose();
    }
}
