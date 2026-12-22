using System.Security.Cryptography;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Downloads;

/// <summary>
/// 自動ダウンロード対象の固定ピン（バージョン・URL・サイズ・SHA-256）。
/// latest には追従しない: 上流が差し替わっても、検証済みの組み合わせ
/// （Civ-Autoloader v1.7.0-beta × kaiHEN fork 20261219.1）だけを使う。
/// 更新するときは GitHub API の digest を確認してここを書き換える。
/// </summary>
public sealed record PinnedAsset(
    string Id,
    string FileName,
    string Version,
    string Url,
    long Size,
    string Sha256)
{
    public string SizeText => ReleaseSource.FormatBytes(Size);
}

public static class PinnedAssets
{
    /// <summary>Civ-Autoloader ESP32 パッケージ（公式 v1.7.0-beta、コンパクト配置）。</summary>
    public static readonly PinnedAsset Esp32Package = new(
        "esp32-package",
        "Civ-Autoloader-esp32-1.7.0-beta.zip",
        "1.7.0-beta",
        "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.0-beta/Civ-Autoloader-esp32-1.7.0-beta.zip",
        1_777_317,
        "9abb6414eaadec281a3131b7b99a193823b563041a9b75d6a280e4e3d13e020b");

    /// <summary>セーブ更新用 NRO（同じ v1.7.0-beta リリース）。</summary>
    public static readonly PinnedAsset AutoloaderS2 = new(
        "autoloader-s2",
        "Civ-Autoloader-S2.nro",
        "1.7.0-beta",
        "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.0-beta/Civ-Autoloader-S2.nro",
        3_355_404,
        "2f747c9c4c4a2c2e915560ced47334390365dfba697d228930809a1128b489c5");

    /// <summary>
    /// kaiHEN（SeanHeuc fork、Civ-Autoloader 推奨）。sdcard/ の中に
    /// kaihen/bin/bootstrap.bin を含む配布物（20261219.1 から新配置。
    /// Civ-Autoloader は旧配置 kaihen/bootstrap.bin も読める）。
    /// 20261127.1 以上を満たす。
    /// </summary>
    public static readonly PinnedAsset Kaihen = new(
        "kaihen",
        "kaiHEN-20261219.1.zip",
        "20261219.1",
        "https://github.com/SeanHeuc/kaihen/releases/download/20261219.1/kaiHEN-20261219.1.zip",
        21_005_617,
        "8ca005f6e496b94eed6293eba591dc8fcd667289fcc6f699f90019db43a3cd68");

    public static readonly IReadOnlyList<PinnedAsset> All = [Esp32Package, AutoloaderS2, Kaihen];
}

/// <summary>ファイルの SHA-256 計算とピン照合（値そのものはログに出さない）。</summary>
public static class Sha256Verifier
{
    public static string ComputeFileHex(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static bool Matches(string path, PinnedAsset asset, out Msg error)
    {
        error = default;
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != asset.Size)
        {
            error = Msg.Of("dl.pin.sizeMismatch", asset.FileName);
            return false;
        }

        string actual;
        try
        {
            actual = ComputeFileHex(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = Msg.Of("dl.pin.readFailed", asset.FileName, ex.GetType().Name);
            return false;
        }

        if (!string.Equals(actual, asset.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            error = Msg.Of("dl.pin.shaMismatch", asset.FileName);
            return false;
        }

        return true;
    }
}

/// <summary>
/// ピン留めダウンロードのキャッシュ管理。実ダウンロードは delegate で注入し、
/// テストではネットワークなしに検証できる。
/// </summary>
public sealed class PinnedDownloadCache
{
    /// <summary>(url, 保存先パス, 進捗(received,total), ct) → 完了。</summary>
    public delegate Task DownloadFunc(
        string url,
        string destinationPath,
        Action<long, long>? progress,
        CancellationToken cancellationToken);

    private readonly string _cacheDirectory;
    private readonly string? _legacyCacheDirectory;
    private readonly DownloadFunc _download;

    public PinnedDownloadCache(
        string cacheDirectory, DownloadFunc download, string? legacyCacheDirectory = null)
    {
        _cacheDirectory = cacheDirectory;
        _download = download;
        _legacyCacheDirectory = legacyCacheDirectory;
    }

    /// <summary>
    /// 既定キャッシュ: %APPDATA%\CivSetupWizard\cache（Roaming。設定と同じフォルダ配下）。
    /// 旧 %LOCALAPPDATA% 側のキャッシュは移行して再利用する。
    /// </summary>
    public static string DefaultCacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CivSetupWizard",
        "cache");

    public static string LegacyCacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CivSetupWizard",
        "cache");

    public string CachePath(PinnedAsset asset) => Path.Combine(_cacheDirectory, asset.FileName);

    public string CacheDirectory => _cacheDirectory;

    /// <summary>
    /// キャッシュ済みでピンと一致すればそのパスを返す（ダウンロードしない）。
    /// 一致しないキャッシュはここでは消さず、GetAsync 側で取り直す。
    /// </summary>
    public bool TryGetCached(PinnedAsset asset, out string path)
    {
        path = CachePath(asset);
        if (File.Exists(path) && Sha256Verifier.Matches(path, asset, out _))
        {
            // 旧保存先に同じファイルが残っていると、新保存先を消しても
            // 移行で復活してしまうため、重複は掃除する。
            DeleteLegacyCopy(asset);
            return true;
        }

        // 旧保存先（%LOCALAPPDATA% 側）に一致するキャッシュがあれば移行する。
        // コピーではなく移動にして、後で新保存先を消したら復活しないようにする。
        if (_legacyCacheDirectory is not null)
        {
            var legacyPath = Path.Combine(_legacyCacheDirectory, asset.FileName);
            if (File.Exists(legacyPath) && Sha256Verifier.Matches(legacyPath, asset, out _))
            {
                try
                {
                    Directory.CreateDirectory(_cacheDirectory);
                    File.Copy(legacyPath, path, overwrite: true);
                    if (!Sha256Verifier.Matches(path, asset, out _))
                    {
                        return false;
                    }

                    DeleteLegacyCopy(asset);
                    return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return false;
                }
            }
        }

        return false;
    }

    private void DeleteLegacyCopy(PinnedAsset asset)
    {
        if (_legacyCacheDirectory is null)
        {
            return;
        }

        try
        {
            var legacyPath = Path.Combine(_legacyCacheDirectory, asset.FileName);
            if (File.Exists(legacyPath))
            {
                File.Delete(legacyPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 掃除失敗でキャッシュ判定自体は失敗させない。
        }
    }

    /// <summary>キャッシュがピンと一致すれば再利用し、無ければ取得して照合する。</summary>
    public async Task<string> GetAsync(
        PinnedAsset asset,
        Action<long, long>? progress,
        Action<Msg>? log,
        CancellationToken cancellationToken,
        bool forceRefresh = false)
    {
        Directory.CreateDirectory(_cacheDirectory);
        var finalPath = CachePath(asset);

        if (!forceRefresh && TryGetCached(asset, out _))
        {
            // キャッシュヒット時は進捗を出さない（ダウンロード中に見える誤解防止）。
            log?.Invoke(Msg.Of("dl.pin.cacheHit", asset.FileName, asset.Version));
            return finalPath;
        }

        if (File.Exists(finalPath))
        {
            // 壊れたキャッシュ（または明示的な再ダウンロード）は捨てて取り直す。
            if (!forceRefresh)
            {
                log?.Invoke(Msg.Of("dl.pin.cacheStale", asset.FileName));
            }

            File.Delete(finalPath);
        }

        var partPath = finalPath + ".part";
        try
        {
            log?.Invoke(Msg.Of("dl.pin.start", asset.FileName, asset.Version, asset.SizeText));
            await _download(asset.Url, partPath, progress, cancellationToken).ConfigureAwait(false);

            if (!Sha256Verifier.Matches(partPath, asset, out var error))
            {
                throw new PinnedDownloadException(error);
            }

            File.Move(partPath, finalPath, overwrite: true);
            log?.Invoke(Msg.Of("dl.pin.ok", asset.FileName));
            return finalPath;
        }
        catch
        {
            // 中断・不一致の .part は残さない（次回は最初から）。
            try
            {
                if (File.Exists(partPath))
                {
                    File.Delete(partPath);
                }
            }
            catch (IOException)
            {
                // 掃除失敗は元の例外を優先する。
            }

            throw;
        }
    }
}

public sealed class PinnedDownloadException(Msg userMessage) : Exception(userMessage.Key)
{
    public Msg UserMessage { get; } = userMessage;
}
