using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Homebrew;

/// <summary>FTP の 1 行（LIST の結果）。</summary>
public sealed record FtpEntry(string Name, bool IsDirectory, long Size);

/// <summary>FTP のエラー。画面に出す文言はキーで持つ。</summary>
public sealed class FtpException : Exception
{
    public FtpException(Msg reason, string? detail = null, int code = 0)
        : base(detail ?? reason.Key)
    {
        Reason = reason;
        Detail = detail;
        Code = code;
    }

    public Msg Reason { get; }

    public string? Detail { get; }

    /// <summary>FTP の応答コード（接続前の失敗は 0）。</summary>
    public int Code { get; }
}

/// <summary>LIST の応答（Unix 形式 / DOS 形式）を読む純粋ロジック。</summary>
public static class FtpListParser
{
    private static readonly Regex UnixFull = new(
        @"^(?<type>[-dl])[rwxsStT-]{9}[+@.]?\s+\d+\s+\S+\s+\S+\s+(?<size>\d+)\s+[A-Za-z]{3}\s+\d{1,2}\s+[\d:]{4,5}\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex UnixNoGroup = new(
        @"^(?<type>[-dl])[rwxsStT-]{9}[+@.]?\s+\d+\s+\S+\s+(?<size>\d+)\s+[A-Za-z]{3}\s+\d{1,2}\s+[\d:]{4,5}\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex UnixWithYear = new(
        @"^(?<type>[-dl])[rwxsStT-]{9}[+@.]?\s+\d+\s+\S+\s+\S+\s+(?<size>\d+)\s+[A-Za-z]{3}\s+\d{1,2}\s+\d{4}\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Dos = new(
        @"^(?<dir><DIR>|\d+)\s+\d{2}[-/]\d{2}[-/]\d{2,4}\s+\d{1,2}:\d{2}\s*(?:AM|PM)?\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex DosLong = new(
        @"^\d{2}[-/]\d{2}[-/]\d{2,4}\s+\d{1,2}:\d{2}\s*(?:AM|PM)?\s+(?<dir><DIR>|\d+)\s+(?<name>.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static IReadOnlyList<FtpEntry> Parse(string? text)
    {
        var entries = new List<FtpEntry>();
        if (string.IsNullOrEmpty(text))
        {
            return entries;
        }

        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("total ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var entry = ParseLine(line);
            if (entry is not null && !string.IsNullOrWhiteSpace(entry.Name) && entry.Name is not "." and not "..")
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private static FtpEntry? ParseLine(string line)
    {
        var match = UnixFull.Match(line) is { Success: true } full ? full
            : UnixWithYear.Match(line) is { Success: true } withYear ? withYear
            : UnixNoGroup.Match(line);

        if (match.Success)
        {
            var isDirectory = match.Groups["type"].Value == "d";
            _ = long.TryParse(match.Groups["size"].Value, out var size);
            return new FtpEntry(Decode(match.Groups["name"].Value), isDirectory, isDirectory ? 0 : size);
        }

        match = DosLong.Match(line) is { Success: true } longFormat ? longFormat : Dos.Match(line);
        if (match.Success)
        {
            var dirCell = match.Groups["dir"].Value;
            var isDirectory = dirCell.Equals("<DIR>", StringComparison.OrdinalIgnoreCase);
            _ = long.TryParse(dirCell, out var size);
            return new FtpEntry(Decode(match.Groups["name"].Value), isDirectory, isDirectory ? 0 : size);
        }

        // 余計な列が付いた形式（日付の書式が違うサーバー向け）。最後のフィールドを名前とみなす。
        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
        {
            var name = parts[^1];
            if (name.Contains('.') && !name.StartsWith('-'))
            {
                return new FtpEntry(name, IsDirectory: false, Size: 0);
            }
        }

        return null;
    }

    private static string Decode(string name) => System.Net.WebUtility.HtmlDecode(name).Trim();
}

/// <summary>
/// 必要最小限の FTP クライアント（PASV / TYPE I / LIST / STOR）。
/// 応答コードは厳密に確認し、想定外は FtpException にする（黙って成功扱いにしない）。
/// </summary>
public sealed class FtpClient : IAsyncDisposable
{
    private const int MaxListingBytes = 2 * 1024 * 1024;

    private readonly TcpClient _control;
    private readonly NetworkStream _stream;
    private readonly StreamReader _reader;
    private readonly string _host;
    private bool _closed;

    private FtpClient(TcpClient control, string host)
    {
        _control = control;
        _host = host;
        _stream = control.GetStream();
        _reader = new StreamReader(_stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, 1024, leaveOpen: true);
    }

    /// <summary>1 応答あたりの待ち時間。既定 15 秒。</summary>
    public int TimeoutMs { get; set; } = 15000;

    public static async Task<FtpClient> ConnectAsync(
        string host,
        int port,
        string? user,
        string? password,
        CancellationToken cancellationToken,
        int timeoutMs = 15000)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);
            await tcp.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            tcp.Dispose();
            throw new FtpException(Msg.Of("ftp.timeout", $"{host}:{port}"));
        }
        catch (SocketException ex)
        {
            tcp.Dispose();
            throw new FtpException(Msg.Of("ftp.connect", ex.SocketErrorCode), ex.Message);
        }
        catch (Exception ex)
        {
            tcp.Dispose();
            throw new FtpException(Msg.Of("ftp.connect", ex.GetType().Name), ex.Message);
        }

        var client = new FtpClient(tcp, host) { TimeoutMs = timeoutMs };
        try
        {
            var greeting = await client.ReadResponseAsync(cancellationToken).ConfigureAwait(false);
            if (greeting.Code is 120)
            {
                greeting = await client.ReadResponseAsync(cancellationToken).ConfigureAwait(false);
            }

            if (greeting.Code != 220)
            {
                throw new FtpException(Msg.Of("ftp.greeting", greeting.Code), greeting.Text, greeting.Code);
            }

            var userReply = await client.CommandAsync($"USER {user ?? "anonymous"}", cancellationToken).ConfigureAwait(false);
            if (userReply.Code == 331)
            {
                var passReply = await client.CommandAsync($"PASS {password ?? string.Empty}", cancellationToken).ConfigureAwait(false);
                if (passReply.Code is not (230 or 202))
                {
                    throw new FtpException(Msg.Of("ftp.login", passReply.Code), passReply.Text, passReply.Code);
                }
            }
            else if (userReply.Code is not (230 or 202))
            {
                throw new FtpException(Msg.Of("ftp.login", userReply.Code), userReply.Text, userReply.Code);
            }

            var typeReply = await client.CommandAsync("TYPE I", cancellationToken).ConfigureAwait(false);
            if (typeReply.Code != 200)
            {
                throw new FtpException(Msg.Of("ftp.command", "TYPE I", typeReply.Code), typeReply.Text, typeReply.Code);
            }

            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IReadOnlyList<FtpEntry>> ListAsync(string? path, CancellationToken cancellationToken)
    {
        var endpoint = await EnterPassiveAsync(cancellationToken).ConfigureAwait(false);

        var command = string.IsNullOrWhiteSpace(path) ? "LIST" : $"LIST {path}";
        var reply = await CommandAsync(command, cancellationToken).ConfigureAwait(false);
        if (reply.Code is not (125 or 150))
        {
            throw new FtpException(Msg.Of("ftp.command", "LIST", reply.Code), reply.Text, reply.Code);
        }

        var bytes = Array.Empty<byte>();
        using (var data = await OpenDataAsync(endpoint, cancellationToken).ConfigureAwait(false))
        {
            bytes = await ReadAllAsync(data.GetStream(), cancellationToken).ConfigureAwait(false);
        }

        var final = await ReadResponseAsync(cancellationToken).ConfigureAwait(false);
        if (final.Code is not (225 or 226 or 250))
        {
            throw new FtpException(Msg.Of("ftp.command", "LIST", final.Code), final.Text, final.Code);
        }

        return FtpListParser.Parse(Encoding.UTF8.GetString(bytes));
    }

    /// <summary>
    /// リモートフォルダを作る。既にある場合（550 等）は成功として扱う
    /// （ounceshell FTP は既存フォルダへの MKD に 550 を返すことがある）。
    /// </summary>
    public async Task MakeDirectoryAsync(string remotePath, CancellationToken cancellationToken)
    {
        var reply = await CommandAsync($"MKD {remotePath}", cancellationToken).ConfigureAwait(false);
        if (reply.Code is not (257 or 550))
        {
            throw new FtpException(Msg.Of("ftp.command", "MKD", reply.Code), reply.Text, reply.Code);
        }
    }

    public async Task<long> UploadAsync(
        string remotePath,
        Stream source,
        long? expectedSize,
        IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        var endpoint = await EnterPassiveAsync(cancellationToken).ConfigureAwait(false);

        var reply = await CommandAsync($"STOR {remotePath}", cancellationToken).ConfigureAwait(false);
        if (reply.Code is not (125 or 150))
        {
            throw new FtpException(Msg.Of("ftp.command", "STOR", reply.Code), reply.Text, reply.Code);
        }

        long written;
        try
        {
            using var data = await OpenDataAsync(endpoint, cancellationToken).ConfigureAwait(false);
            written = await CopyAsync(source, data.GetStream(), progress, cancellationToken).ConfigureAwait(false);
            // データ接続は先に閉じる（閉じてから 226 が来る）
        }
        catch
        {
            // 失敗したら制御接続は使わない（呼び出し側が切断する）
            _closed = true;
            throw;
        }

        var final = await ReadResponseAsync(cancellationToken).ConfigureAwait(false);
        if (final.Code is not (226 or 250))
        {
            throw new FtpException(Msg.Of("ftp.command", "STOR", final.Code), final.Text, final.Code);
        }

        if (expectedSize is > 0 && written != expectedSize)
        {
            throw new FtpException(
                Msg.Of("ftp.size", ReleaseSource.FormatBytes(expectedSize.Value), ReleaseSource.FormatBytes(written)),
                $"{written} != {expectedSize}");
        }

        return written;
    }

    public async Task QuitAsync()
    {
        if (_closed)
        {
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(2000);
            await SendLineAsync("QUIT", cts.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // QUIT の失敗は無視する（もう用は無い）
        }

        _closed = true;
    }

    public async ValueTask DisposeAsync()
    {
        _closed = true;
        try
        {
            _reader.Dispose();
        }
        catch (Exception)
        {
            // 破棄時の失敗は無視する
        }

        try
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 同上
        }

        _control.Dispose();
    }

    private async Task<IPEndPoint> EnterPassiveAsync(CancellationToken cancellationToken)
    {
        var reply = await CommandAsync("PASV", cancellationToken).ConfigureAwait(false);
        if (reply.Code != 227)
        {
            throw new FtpException(Msg.Of("ftp.pasv", reply.Code), reply.Text, reply.Code);
        }

        var numbers = Regex.Match(reply.Text, @"(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})\s*,\s*(\d{1,3})");
        if (!numbers.Success)
        {
            throw new FtpException(Msg.Of("ftp.pasv", reply.Text), reply.Text, reply.Code);
        }

        var octets = new int[6];
        for (var i = 0; i < 6; i++)
        {
            if (!int.TryParse(numbers.Groups[i + 1].Value, out octets[i]))
            {
                throw new FtpException(Msg.Of("ftp.pasv", reply.Text), reply.Text, reply.Code);
            }
        }

        // 5 番目がポート上位、6 番目が下位
        var port = octets[4] * 256 + octets[5];
        if (port <= 0 || port > 65535)
        {
            throw new FtpException(Msg.Of("ftp.pasv", reply.Text), reply.Text, reply.Code);
        }

        var address = new IPAddress([(byte)octets[0], (byte)octets[1], (byte)octets[2], (byte)octets[3]]);

        // サーバーが 0.0.0.0 を返す場合は制御接続のホストを使う
        if (address.Equals(IPAddress.Any) && IPAddress.TryParse(_host, out var control) && !control.Equals(IPAddress.Any))
        {
            address = control;
        }

        return new IPEndPoint(address, port);
    }

    private async Task<TcpClient> OpenDataAsync(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        var data = new TcpClient();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeoutMs);
            await data.ConnectAsync(endpoint.Address.ToString(), endpoint.Port, cts.Token).ConfigureAwait(false);
            return data;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            data.Dispose();
            throw new FtpException(Msg.Of("ftp.data", "timeout"));
        }
        catch (SocketException ex)
        {
            data.Dispose();
            throw new FtpException(Msg.Of("ftp.data", ex.SocketErrorCode), ex.Message);
        }
    }

    private async Task<long> CopyAsync(
        Stream source,
        Stream destination,
        IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        long written = 0;
        progress?.Report(0);

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeoutMs);
            try
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new FtpException(Msg.Of("ftp.timeout", "STOR"));
            }

            written += read;
            progress?.Report(written);
        }

        return written;
    }

    private async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeoutMs);
            int read;
            try
            {
                read = await stream.ReadAsync(buffer, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new FtpException(Msg.Of("ftp.timeout", "LIST"));
            }

            if (read <= 0)
            {
                break;
            }

            memory.Write(buffer, 0, read);
            if (memory.Length > MaxListingBytes)
            {
                throw new FtpException(Msg.Of("ftp.list"));
            }
        }

        return memory.ToArray();
    }

    private async Task<(int Code, string Text)> CommandAsync(string command, CancellationToken cancellationToken)
    {
        await SendLineAsync(command, cancellationToken).ConfigureAwait(false);
        return await ReadResponseAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task SendLineAsync(string command, CancellationToken cancellationToken)
    {
        if (_closed)
        {
            throw new FtpException(Msg.Of("ftp.closed"));
        }

        var bytes = Encoding.UTF8.GetBytes(command + "\r\n");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeoutMs);
        try
        {
            await _stream.WriteAsync(bytes, cts.Token).ConfigureAwait(false);
            await _stream.FlushAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FtpException(Msg.Of("ftp.timeout", command.Split(' ')[0]));
        }
        catch (IOException ex)
        {
            throw new FtpException(Msg.Of("ftp.closed"), ex.Message);
        }
        catch (ObjectDisposedException ex)
        {
            throw new FtpException(Msg.Of("ftp.closed"), ex.Message);
        }
    }

    private async Task<(int Code, string Text)> ReadResponseAsync(CancellationToken cancellationToken)
    {
        var first = await ReadLineAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new FtpException(Msg.Of("ftp.closed"));

        if (first.Length < 3 || !int.TryParse(first[..3], out var code))
        {
            throw new FtpException(Msg.Of("ftp.greeting", first), first);
        }

        if (first.Length > 3 && first[3] == '-')
        {
            var builder = new StringBuilder(first);
            while (true)
            {
                var line = await ReadLineAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new FtpException(Msg.Of("ftp.closed"));

                builder.Append('\n').Append(line);
                if (line.Length > 3 && line.StartsWith(code.ToString(), StringComparison.Ordinal) && line[3] == ' ')
                {
                    break;
                }

                if (builder.Length > 8192)
                {
                    throw new FtpException(Msg.Of("ftp.greeting", code.ToString()));
                }
            }

            return (code, builder.ToString());
        }

        return (code, first);
    }

    private async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeoutMs);
        try
        {
            return await _reader.ReadLineAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FtpException(Msg.Of("ftp.timeout", "reply"));
        }
        catch (IOException ex)
        {
            throw new FtpException(Msg.Of("ftp.closed"), ex.Message);
        }
        catch (ObjectDisposedException ex)
        {
            throw new FtpException(Msg.Of("ftp.closed"), ex.Message);
        }
    }
}
