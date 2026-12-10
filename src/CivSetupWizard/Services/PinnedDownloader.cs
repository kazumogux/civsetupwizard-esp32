using CivSetup.Core.Downloads;
using CivSetup.Core.Localization;

namespace CivSetupWizard.Services;

/// <summary>ピン留めアセットの自動ダウンロード（キャッシュ再利用・SHA 照合）。</summary>
public sealed class PinnedDownloader
{
    private readonly PinnedDownloadCache _cache;

    public PinnedDownloader()
        : this(PinnedDownloadCache.DefaultCacheDirectory(), PinnedDownloadCache.LegacyCacheDirectory())
    {
    }

    public PinnedDownloader(string cacheDirectory, string? legacyCacheDirectory = null)
    {
        var downloader = new HttpDownloader();
        _cache = new PinnedDownloadCache(
            cacheDirectory,
            (url, path, progress, ct) => downloader.DownloadFileAsync(
                url,
                path,
                progress is null
                    ? null
                    : new Progress<DownloadProgress>(p => progress(p.Received, p.Total)),
                ct),
            legacyCacheDirectory);
    }

    public string CacheDirectory => _cache.CacheDirectory;

    public bool TryGetCached(PinnedAsset asset, out string path) =>
        _cache.TryGetCached(asset, out path);

    public Task<string> GetAsync(
        PinnedAsset asset,
        Action<long, long>? progress,
        Action<Msg>? log,
        CancellationToken cancellationToken,
        bool forceRefresh = false) =>
        _cache.GetAsync(asset, progress, log, cancellationToken, forceRefresh);

    /// <summary>キャッシュ保存先フォルダをエクスプローラーで開く。</summary>
    public void OpenCacheFolder()
    {
        Directory.CreateDirectory(CacheDirectory);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = "\"" + CacheDirectory + "\"",
            UseShellExecute = true,
        });
    }
}
