using CivSetup.Core.Downloads;
using CivSetup.Core.ExFat;
using CivSetup.Core.Localization;

namespace CivSetupWizard.Services;

/// <summary>
/// nx2-exfat-installer.nro の自動ダウンロード。
/// 公式配布は GBAtemp 添付（AIO NX2 Local Updater v1.0.1）のみで
/// 公式チェックサムが公表されていないため、添付 ID 固定の公式 URL から取得し、
/// zip 内パスと NRO 検証を通ったものだけをキャッシュして使う。同梱・再配布はしない。
/// </summary>
public static class ExFatInstallerFetcher
{
    public sealed record Result(bool Ok, Msg? Error, string? Path, bool FromCache);

    /// <summary>キャッシュ先（%APPDATA%\CivSetupWizard\cache\exfat\）。</summary>
    public static string CacheDirectory(string? cacheDirectory = null) => Path.Combine(
        cacheDirectory ?? PinnedDownloadCache.DefaultCacheDirectory(), "exfat");

    public static string CachedInstallerPath(string? cacheDirectory = null) => Path.Combine(
        CacheDirectory(cacheDirectory), ExFatPlan.ExpectedInstallerName);

    /// <summary>キャッシュ済みで NRO 検証を通るインストーラーがあればそのパス。</summary>
    public static bool TryGetCached(out string path, string? cacheDirectory = null)
    {
        path = CachedInstallerPath(cacheDirectory);
        return File.Exists(path) && ExFatPlan.ValidateInstaller(path).Ok;
    }

    /// <summary>
    /// キャッシュがあれば再利用し、無ければ公式添付から AIO zip を取得して
    /// SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro だけを取り出す。
    /// </summary>
    public static async Task<Result> GetAsync(
        HttpDownloader downloader,
        Action<long, long>? progress,
        Action<Msg>? log,
        CancellationToken cancellationToken,
        string? cacheDirectory = null,
        bool forceRefresh = false)
    {
        var installerPath = CachedInstallerPath(cacheDirectory);
        if (!forceRefresh && TryGetCached(out var cached, cacheDirectory))
        {
            log?.Invoke(Msg.Of("exfat.fetch.cacheHit"));
            return new Result(true, null, cached, FromCache: true);
        }

        var directory = CacheDirectory(cacheDirectory);
        Directory.CreateDirectory(directory);
        var zipPath = Path.Combine(directory, ExFatInstallerSource.AioZipName);
        var partPath = zipPath + ".part";
        try
        {
            log?.Invoke(Msg.Of("exfat.fetch.downloading", ExFatInstallerSource.AioVersion));
            await downloader.DownloadFileAsync(
                ExFatInstallerSource.DownloadUrl,
                partPath,
                progress is null
                    ? null
                    : new Progress<DownloadProgress>(p => progress(p.Received, p.Total)),
                cancellationToken,
                referer: ExFatInstallerSource.ThreadUrl).ConfigureAwait(false);
            File.Move(partPath, zipPath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            TryDelete(partPath);
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            TryDelete(partPath);
            // HTTP ステータスが取れる場合は併記する（403/404 等で原因の見立てが付く）。
            var detail = ex is HttpRequestException { StatusCode: { } status }
                ? $"{ex.GetType().Name} / HTTP {(int)status}"
                : ex.GetType().Name;
            return new Result(false, Msg.Of("exfat.fetch.failed", detail), null, false);
        }

        if (!ExFatInstallerSource.TryExtractInstaller(zipPath, installerPath, out var error))
        {
            return new Result(false, error, null, false);
        }

        var check = ExFatPlan.ValidateInstaller(installerPath);
        if (!check.Ok)
        {
            return new Result(false, check.Error ?? Msg.Of("exfat.fetch.failed", "NRO"), null, false);
        }

        log?.Invoke(Msg.Of("exfat.fetch.done", ExFatInstallerSource.ZipEntryPath));
        return new Result(true, null, installerPath, FromCache: false);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // 掃除失敗は元の例外を優先する。
        }
    }
}
