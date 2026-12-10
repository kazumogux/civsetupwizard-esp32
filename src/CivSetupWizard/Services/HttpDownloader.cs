using System.Net.Http;
using CivSetup.Core;
using CivSetup.Core.Localization;

namespace CivSetupWizard.Services;

public sealed record DownloadProgress(long Received, long Total)
{
    public int Percent => Total > 0 ? (int)Math.Clamp(Received * 100 / Total, 0, 100) : 0;

    public string Text => Total > 0
        ? $"{ReleaseSource.FormatBytes(Received)} / {ReleaseSource.FormatBytes(Total)} ({Percent}%)"
        : $"{ReleaseSource.FormatBytes(Received)}";
}

/// <summary>GitHub API での最新リリース解決と、進捗付きダウンロード。</summary>
public sealed class HttpDownloader
{
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        // User-Agent が無いと GitHub API が 403 を返す
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CivSetupWizard-ESP32/v0.1.0-pre");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// 任意のリポジトリ（owner/name）の最新リリースを取得する。
    /// 404（配布物なし）や解析失敗は null を返し、例外は投げない。
    /// </summary>
    public async Task<ReleaseInfo?> GetLatestReleaseAsync(
        string ownerRepo,
        Action<Msg>? log,
        CancellationToken cancellationToken)
    {
        var apiUrl = $"https://api.github.com/repos/{ownerRepo}/releases/latest";
        try
        {
            using var response = await Client.GetAsync(apiUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                log?.Invoke(Msg.Of("net.latestHttp", (int)response.StatusCode));
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!GitHubReleaseParser.TryParse(json, out var release, out var error) || release is null)
            {
                log?.Invoke(Msg.Of("net.latestParse", error ?? string.Empty));
                return null;
            }

            return release;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            log?.Invoke(Msg.Of("net.latestError", ex.GetType().Name));
            return null;
        }
    }

    public async Task DownloadFileAsync(
        string url,
        string destinationPath,
        IProgress<DownloadProgress>? progress,
        CancellationToken cancellationToken,
        string? referer = null)
    {
        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // リダイレクト追従は HttpClient 既定。配布元が Referer を見る場合に備え、
        // 正規の範囲で配布元ページを Referer として付け、Accept は汎用にする
        // （既定の GitHub API 用 Accept を添付取得に持ち込まない）。
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("*/*");
        if (!string.IsNullOrEmpty(referer))
        {
            request.Headers.Referrer = new Uri(referer);
        }

        using var response = await Client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var total = response.Content.Headers.ContentLength ?? -1;

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var target = new FileStream(
            destinationPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true);

        var buffer = new byte[81920];
        long received = 0;
        progress?.Report(new DownloadProgress(0, total));

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            received += read;
            progress?.Report(new DownloadProgress(received, total));
        }

        await target.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
