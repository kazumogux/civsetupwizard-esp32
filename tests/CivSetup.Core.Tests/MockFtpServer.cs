using System.Net;
using System.Net.Sockets;
using System.Text;

namespace CivSetup.Core.Tests;

/// <summary>
/// ループバックで動く擬似 FTP サーバー（PASV / TYPE I / LIST / STOR / MKD）。
/// 応答コードを差し替えて、異常系（ログイン失敗・PASV 不正・550・226 欠落）も再現できる。
/// </summary>
internal sealed class MockFtpServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly Task _acceptLoop;
    private readonly object _gate = new();
    private volatile bool _stopping;

    public MockFtpServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    public int Port { get; }

    public string Greeting { get; set; } = "220 mock ftp ready";

    public string UserReply { get; set; } = "331 password required";

    public string PassReply { get; set; } = "230 logged in";

    public string TypeReply { get; set; } = "200 type set to I";

    /// <summary>LIST / STOR の応答本文（既定は 150 → 226）。</summary>
    public Dictionary<string, string> CommandReplies { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>LIST で返す本文。</summary>
    public string ListingText { get; set; } =
        "-rw-r--r-- 1 user group 12345 Jan 01 12:34 existing.nro\r\n" +
        "drwxr-xr-x 1 user group 0 Jan 01 12:34 saves\r\n";

    /// <summary>true なら 226 を返さずに制御接続を閉じる（応答異常の再現）。</summary>
    public bool OmitFinalReply { get; set; }

    /// <summary>227 の本文を差し替える（PASV 不正の再現）。</summary>
    public string? PasvReplyOverride { get; set; }

    public List<string> ListedPaths { get; } = new();

    public List<string> StoredPaths { get; } = new();

    public List<byte[]> StoredPayloads { get; } = new();

    public List<string> Commands { get; } = new();

    public int Accepted => Volatile.Read(ref _accepted);

    private int _accepted;

    public void Dispose()
    {
        _stopping = true;
        try
        {
            _listener.Stop();
        }
        catch (SocketException)
        {
            // 停止済み
        }

        try
        {
            _acceptLoop.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // 停止時の例外は無視する
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stopping)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            Interlocked.Increment(ref _accepted);
            _ = Task.Run(() => HandleAsync(client));
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            var stream = client.GetStream();
            var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
            TcpListener? passive = null;

            try
            {
                await WriteAsync(stream, Greeting).ConfigureAwait(false);

                while (true)
                {
                    var line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line is null)
                    {
                        return;
                    }

                    var trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }

                    var space = trimmed.IndexOf(' ');
                    var verb = (space < 0 ? trimmed : trimmed[..space]).ToUpperInvariant();
                    var argument = space < 0 ? string.Empty : trimmed[(space + 1)..];

                    lock (_gate)
                    {
                        Commands.Add(trimmed);
                    }

                    // 差し替えは「エラー応答を返して終わり」の用途だけに使う（例: 550）
                    if (CommandReplies.TryGetValue(verb, out var overrideReply))
                    {
                        await WriteAsync(stream, overrideReply).ConfigureAwait(false);
                        continue;
                    }

                    switch (verb)
                    {
                        case "USER":
                            await WriteAsync(stream, UserReply).ConfigureAwait(false);
                            break;

                        case "PASS":
                            await WriteAsync(stream, PassReply).ConfigureAwait(false);
                            break;

                        case "TYPE":
                            await WriteAsync(stream, TypeReply).ConfigureAwait(false);
                            break;

                        case "PASV":
                            passive?.Stop();
                            passive = new TcpListener(IPAddress.Loopback, 0);
                            passive.Start();
                            var port = ((IPEndPoint)passive.LocalEndpoint).Port;
                            var reply = PasvReplyOverride
                                        ?? $"227 Entering Passive Mode (127,0,0,1,{port / 256},{port % 256})";
                            await WriteAsync(stream, reply).ConfigureAwait(false);
                            break;

                        case "LIST":
                        {
                            lock (_gate)
                            {
                                ListedPaths.Add(argument);
                            }

                            await WriteAsync(stream, "150 opening data connection").ConfigureAwait(false);

                            using (var data = await AcceptAsync(passive).ConfigureAwait(false))
                            {
                                if (data is not null)
                                {
                                    var bytes = Encoding.UTF8.GetBytes(ListingText);
                                    await data.GetStream().WriteAsync(bytes).ConfigureAwait(false);
                                }
                            }

                            passive?.Stop();
                            passive = null;
                            await FinishAsync(stream).ConfigureAwait(false);
                            break;
                        }

                        case "STOR":
                        {
                            lock (_gate)
                            {
                                StoredPaths.Add(argument);
                            }

                            await WriteAsync(stream, "150 ready for data").ConfigureAwait(false);

                            using (var data = await AcceptAsync(passive).ConfigureAwait(false))
                            {
                                if (data is not null)
                                {
                                    using var memory = new MemoryStream();
                                    var buffer = new byte[16 * 1024];
                                    int read;
                                    while ((read = await data.GetStream().ReadAsync(buffer).ConfigureAwait(false)) > 0)
                                    {
                                        memory.Write(buffer, 0, read);
                                    }

                                    lock (_gate)
                                    {
                                        StoredPayloads.Add(memory.ToArray());
                                    }
                                }
                            }

                            passive?.Stop();
                            passive = null;
                            await FinishAsync(stream).ConfigureAwait(false);
                            break;
                        }

                        case "MKD":
                            await WriteAsync(stream, "257 directory created").ConfigureAwait(false);
                            break;

                        case "QUIT":
                            await WriteAsync(stream, "221 bye").ConfigureAwait(false);
                            return;

                        default:
                            await WriteAsync(stream, "502 not implemented").ConfigureAwait(false);
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // 切断は無視する
            }
            finally
            {
                passive?.Stop();
            }
        }
    }

    private async Task FinishAsync(NetworkStream stream)
    {
        if (OmitFinalReply)
        {
            // 応答を返さずに閉じる（実装側が「結果不明」として扱うべきケース）
            stream.Close();
            return;
        }

        await WriteAsync(stream, "226 transfer complete").ConfigureAwait(false);
    }

    private static async Task<TcpClient?> AcceptAsync(TcpListener? listener)
    {
        if (listener is null)
        {
            return null;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await listener.AcceptTcpClientAsync(timeout.Token).ConfigureAwait(false);
    }

    private static async Task WriteAsync(NetworkStream stream, string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\r\n");
        await stream.WriteAsync(bytes).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
    }
}
