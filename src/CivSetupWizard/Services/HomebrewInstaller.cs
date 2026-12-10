using System.IO.Compression;
using CivSetup.Core;
using CivSetup.Core.Downloads;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;

namespace CivSetupWizard.Services;

/// <summary>FTP の接続先（Switch の ounceshell）。パスワードは保存しない。</summary>
public sealed record FtpEndpoint(string Host, int Port, string User, string Password)
{
    public string Display => $"{Host}:{Port}";
}

public enum HomebrewPhase
{
    Idle = 0,
    Resolving = 1,
    Downloading = 2,
    Verifying = 3,
    Extracting = 4,
    Uploading = 5,
    Done = 6,
}

/// <summary>ダウンロード % と送信 % を別々に持つ進捗。</summary>
public sealed record HomebrewProgress(HomebrewPhase Phase, int Percent)
{
    public bool Indeterminate => Phase is HomebrewPhase.Resolving or HomebrewPhase.Verifying or HomebrewPhase.Extracting;
}

/// <summary>導入 1 回分の結果。失敗理由はキー（Msg）で返す。</summary>
public sealed record HomebrewInstallOutcome(
    bool Ok,
    Msg? Error,
    string? FileName,
    string? RemotePath,
    long Bytes)
{
    public static HomebrewInstallOutcome Fail(string key, params object[] args) =>
        new(false, Msg.Of(key, args), null, null, 0);
}

/// <summary>FTP の接続確認と、リリース取得 → ダウンロード → （必要なら zip 展開）→ 送信。</summary>
public static class HomebrewInstaller
{
    private const long MaxNroBytes = 512L * 1024 * 1024;

    public sealed record ConnectionResult(
        bool Ok,
        Msg Message,
        string? Directory,
        IReadOnlyList<string> Names,
        IReadOnlyList<FtpEntry> Entries);

    /// <summary>接続して sdcard/switch（または switch）の一覧を取る。接続は毎回閉じる。</summary>
    public static async Task<ConnectionResult> TestAsync(FtpEndpoint endpoint, CancellationToken cancellationToken)
    {
        FtpClient? client = null;
        try
        {
            client = await FtpClient.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                endpoint.User,
                endpoint.Password,
                cancellationToken,
                timeoutMs: 8000).ConfigureAwait(false);

            var (directory, entries) = await FindDirectoryAsync(client, cancellationToken).ConfigureAwait(false);
            var names = entries.Where(entry => !entry.IsDirectory).Select(entry => entry.Name).ToList();
            var message = names.Count == 0
                ? Msg.Of("apps.ftp.empty")
                : Msg.Of("apps.ftp.ok", endpoint.Display, names.Count);

            return new ConnectionResult(true, message, directory, names, entries);
        }
        catch (FtpException ex)
        {
            return new ConnectionResult(false, ex.Reason, null, Array.Empty<string>(), Array.Empty<FtpEntry>());
        }
        finally
        {
            if (client is not null)
            {
                await client.QuitAsync().ConfigureAwait(false);
                await client.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>キャッシュへ取得した .nro（SD 配置と FTP 送信で共用する）。</summary>
    public sealed record FetchedNro(
        bool Ok,
        Msg? Error,
        string? Path,
        string? FileName,
        bool FromCache)
    {
        public static FetchedNro Fail(string key, params object[] args) =>
            new(false, Msg.Of(key, args), null, null, false);
    }

    /// <summary>ソフトのキャッシュ先（%APPDATA%\CivSetupWizard\cache\apps\&lt;id&gt;\）。</summary>
    public static string AppCacheDirectory(string appId, string? cacheDirectory = null) => Path.Combine(
        cacheDirectory ?? PinnedDownloadCache.DefaultCacheDirectory(),
        "apps",
        HomebrewAssetSelector.SanitizeFileName(appId) ?? "app");

    /// <summary>
    /// カタログの 1 項目を最新リリースから取得し、キャッシュに .nro を用意する。
    /// 同名・同サイズの配布物がキャッシュにあればダウンロードしない。
    /// </summary>
    public static async Task<FetchedNro> FetchNroAsync(
        HomebrewApp app,
        HttpDownloader downloader,
        Action<string> log,
        Action<HomebrewProgress> progress,
        CancellationToken cancellationToken,
        string? cacheDirectory = null)
    {
        try
        {
            progress(new HomebrewProgress(HomebrewPhase.Resolving, 0));
            log(L.F("apps.log.release", app.Repo));

            var release = await downloader
                .GetLatestReleaseAsync(app.Repo, message => log(L.Format(message)), cancellationToken)
                .ConfigureAwait(false);

            if (release is null || release.Assets.Count == 0)
            {
                return FetchedNro.Fail("apps.error.noRelease", app.Repo);
            }

            var selection = HomebrewAssetSelector.Select(release, app.Id);
            if (selection is null)
            {
                return FetchedNro.Fail("apps.error.noAsset", release.TagName);
            }

            log(L.F("apps.log.asset", selection.Asset.Name, ReleaseSource.FormatBytes(selection.Asset.Size)));
            var appDir = AppCacheDirectory(app.Id, cacheDirectory);
            Directory.CreateDirectory(appDir);
            var assetPath = Path.Combine(
                appDir, HomebrewAssetSelector.SanitizeFileName(selection.Asset.Name) ?? "asset.bin");

            var fromCache = File.Exists(assetPath) &&
                            new FileInfo(assetPath).Length == selection.Asset.Size &&
                            selection.Asset.Size > 0;
            if (fromCache)
            {
                log(L.F("apps.log.cacheHit", Path.GetFileName(assetPath)));
            }
            else
            {
                progress(new HomebrewProgress(HomebrewPhase.Downloading, 0));
                var partPath = assetPath + ".part";
                try
                {
                    await downloader.DownloadFileAsync(
                        selection.Asset.DownloadUrl,
                        partPath,
                        new Progress<DownloadProgress>(value =>
                        {
                            log(L.F("apps.log.download", value.Text));
                            progress(new HomebrewProgress(HomebrewPhase.Downloading, value.Percent));
                        }),
                        cancellationToken).ConfigureAwait(false);
                    File.Move(partPath, assetPath, overwrite: true);
                }
                catch
                {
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

            progress(new HomebrewProgress(HomebrewPhase.Verifying, 0));
            var actualSize = new FileInfo(assetPath).Length;
            var verification = DownloadVerifier.Verify(selection.Asset.Size, actualSize);
            if (!verification.Ok)
            {
                return FetchedNro.Fail(
                    "apps.error.size",
                    ReleaseSource.FormatBytes(selection.Asset.Size),
                    ReleaseSource.FormatBytes(actualSize));
            }

            log(L.Format(verification.Message));

            string nroPath;
            string fileName;
            if (selection.IsZip)
            {
                progress(new HomebrewProgress(HomebrewPhase.Extracting, 0));
                var outcome = ExtractNro(assetPath, appDir, out var extractedPath, out var extractedName);
                if (outcome == ExtractOutcome.NoNro)
                {
                    return FetchedNro.Fail("apps.error.noNroInZip");
                }

                if (outcome == ExtractOutcome.TooLarge)
                {
                    return FetchedNro.Fail("apps.error.tooLarge", ReleaseSource.FormatBytes(MaxNroBytes));
                }

                nroPath = extractedPath!;
                fileName = extractedName!;
            }
            else
            {
                fileName = HomebrewAssetSelector.SanitizeFileName(selection.Asset.Name) ?? "app.nro";
                nroPath = assetPath;
            }

            log(L.F("apps.log.nro", fileName, ReleaseSource.FormatBytes(new FileInfo(nroPath).Length)));
            return new FetchedNro(true, null, nroPath, fileName, fromCache);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            log(ex.Message);
            return FetchedNro.Fail("apps.error.download", ex.GetType().Name);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            log(ex.Message);
            return FetchedNro.Fail("apps.error.io", ex.Message);
        }
    }

    /// <summary>カタログの 1 項目を入れる（最新リリース → キャッシュ → .nro → FTP 送信）。</summary>
    public static async Task<HomebrewInstallOutcome> InstallAsync(
        HomebrewApp app,
        FtpEndpoint endpoint,
        HttpDownloader downloader,
        Action<string> log,
        Action<HomebrewProgress> progress,
        CancellationToken cancellationToken)
    {
        var fetched = await FetchNroAsync(app, downloader, log, progress, cancellationToken)
            .ConfigureAwait(false);
        if (!fetched.Ok || fetched.Path is null || fetched.FileName is null)
        {
            return new HomebrewInstallOutcome(false, fetched.Error, null, null, 0);
        }

        try
        {
            return await UploadAsync(
                app.Id,
                fetched.Path,
                fetched.FileName,
                endpoint,
                log,
                progress,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (FtpException ex)
        {
            log(L.Format(ex.Reason));
            return new HomebrewInstallOutcome(false, ex.Reason, null, null, 0);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            log(ex.Message);
            return HomebrewInstallOutcome.Fail("apps.error.io", ex.Message);
        }
    }

    /// <summary>手元の .nro をそのまま送る。</summary>
    public static async Task<HomebrewInstallOutcome> InstallLocalAsync(
        string localPath,
        FtpEndpoint endpoint,
        Action<string> log,
        Action<HomebrewProgress> progress,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(localPath))
            {
                return HomebrewInstallOutcome.Fail("apps.error.io", localPath);
            }

            var fileName = HomebrewAssetSelector.SanitizeFileName(localPath);
            if (fileName is null)
            {
                return HomebrewInstallOutcome.Fail("apps.error.io", localPath);
            }

            return await UploadAsync(
                null,
                localPath,
                fileName,
                endpoint,
                log,
                progress,
                cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (FtpException ex)
        {
            log(L.Format(ex.Reason));
            return new HomebrewInstallOutcome(false, ex.Reason, null, null, 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log(ex.Message);
            return HomebrewInstallOutcome.Fail("apps.error.io", ex.Message);
        }
    }

    /// <summary>
    /// 複数ファイルを switch/ 配下の相対パスへ FTP 送信する
    /// （exFAT インストーラー＋付随ファイル用）。途中のフォルダは MKD で作る。
    /// 進捗は合計バイトに対する割合。1 件でも失敗したら全体を失敗にする。
    /// </summary>
    public static async Task<HomebrewInstallOutcome> UploadFilesAsync(
        IReadOnlyList<(string LocalPath, string RelativePath)> files,
        FtpEndpoint endpoint,
        Action<string> log,
        Action<HomebrewProgress> progress,
        CancellationToken cancellationToken)
    {
        FtpClient? client = null;
        try
        {
            foreach (var (localPath, _) in files)
            {
                if (!File.Exists(localPath))
                {
                    return HomebrewInstallOutcome.Fail("apps.error.io", localPath);
                }
            }

            client = await FtpClient.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                endpoint.User,
                endpoint.Password,
                cancellationToken).ConfigureAwait(false);

            var (directory, _) = await FindDirectoryAsync(client, cancellationToken).ConfigureAwait(false);
            var totalBytes = Math.Max(1, files.Sum(f => new FileInfo(f.LocalPath).Length));
            long doneBytes = 0;
            progress(new HomebrewProgress(HomebrewPhase.Uploading, 0));

            var madeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? lastRemote = null;
            foreach (var (localPath, relativePath) in files)
            {
                var parts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                var current = directory;
                foreach (var part in parts[..^1])
                {
                    current = HomebrewRemotePaths.Combine(current, part);
                    if (madeDirs.Add(current))
                    {
                        await client.MakeDirectoryAsync(current, cancellationToken).ConfigureAwait(false);
                    }
                }

                var remotePath = HomebrewRemotePaths.Combine(directory, relativePath);
                var size = new FileInfo(localPath).Length;
                log(L.F("apps.log.stor", remotePath));
                await using var stream = File.OpenRead(localPath);
                var before = doneBytes;
                var written = await client.UploadAsync(
                    remotePath,
                    stream,
                    expectedSize: size,
                    progress: new Progress<long>(value =>
                    {
                        var percent = (int)Math.Clamp((before + value) * 100 / totalBytes, 0, 100);
                        progress(new HomebrewProgress(HomebrewPhase.Uploading, percent));
                    }),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                doneBytes += written;
                lastRemote = remotePath;
                log(L.F("apps.log.storOk", written));
            }

            progress(new HomebrewProgress(HomebrewPhase.Done, 100));
            return new HomebrewInstallOutcome(
                true, null, files.Count > 0 ? Path.GetFileName(files[0].LocalPath) : null,
                lastRemote, doneBytes);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (FtpException ex)
        {
            log(L.Format(ex.Reason));
            return new HomebrewInstallOutcome(false, ex.Reason, null, null, 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log(ex.Message);
            return HomebrewInstallOutcome.Fail("apps.error.io", ex.Message);
        }
        finally
        {
            if (client is not null)
            {
                await client.QuitAsync().ConfigureAwait(false);
                await client.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static async Task<HomebrewInstallOutcome> UploadAsync(
        string? appId,
        string nroPath,
        string fileName,
        FtpEndpoint endpoint,
        Action<string> log,
        Action<HomebrewProgress> progress,
        CancellationToken cancellationToken)
    {
        FtpClient? client = null;
        try
        {
            client = await FtpClient.ConnectAsync(
                endpoint.Host,
                endpoint.Port,
                endpoint.User,
                endpoint.Password,
                cancellationToken).ConfigureAwait(false);

            var (directory, _) = await FindDirectoryAsync(client, cancellationToken).ConfigureAwait(false);
            var remotePath = HomebrewRemotePaths.Combine(directory, fileName);
            var size = new FileInfo(nroPath).Length;

            progress(new HomebrewProgress(HomebrewPhase.Uploading, 0));
            log(L.F("apps.log.stor", remotePath));

            await using var stream = File.OpenRead(nroPath);
            var written = await client.UploadAsync(
                remotePath,
                stream,
                expectedSize: size,
                progress: new Progress<long>(value =>
                {
                    var percent = size <= 0 ? 0 : (int)Math.Clamp(value * 100 / size, 0, 100);
                    progress(new HomebrewProgress(HomebrewPhase.Uploading, percent));
                }),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            log(L.F("apps.log.storOk", written));

            if (appId is not null)
            {
                HomebrewSession.MarkInstalled(appId, fileName);
            }

            progress(new HomebrewProgress(HomebrewPhase.Done, 100));
            return new HomebrewInstallOutcome(true, null, fileName, remotePath, written);
        }
        finally
        {
            if (client is not null)
            {
                await client.QuitAsync().ConfigureAwait(false);
                await client.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static async Task<(string Directory, IReadOnlyList<FtpEntry> Entries)> FindDirectoryAsync(
        FtpClient client,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in HomebrewRemotePaths.Candidates)
        {
            try
            {
                var entries = await client.ListAsync(candidate, cancellationToken).ConfigureAwait(false);
                return (candidate, entries);
            }
            catch (FtpException ex) when (ex.Code is >= 500 and < 600)
            {
                // ルートの見え方が違う（switch/ が直下）だけかもしれないので次を試す
            }
        }

        throw new FtpException(Msg.Of("ftp.dir", string.Join(" / ", HomebrewRemotePaths.Candidates)));
    }

    private enum ExtractOutcome
    {
        Ok,
        NoNro,
        TooLarge,
    }

    private static ExtractOutcome ExtractNro(string zipPath, string workDir, out string? nroPath, out string? fileName)
    {
        nroPath = null;
        fileName = null;

        using var stream = File.OpenRead(zipPath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var entryName = HomebrewAssetSelector.PickNroEntry(archive.Entries.Select(entry => entry.FullName));
        if (entryName is null)
        {
            return ExtractOutcome.NoNro;
        }

        var entry = archive.GetEntry(entryName);
        if (entry is null)
        {
            return ExtractOutcome.NoNro;
        }

        if (entry.Length > MaxNroBytes)
        {
            return ExtractOutcome.TooLarge;
        }

        var safeName = HomebrewAssetSelector.SanitizeFileName(entryName);
        if (safeName is null)
        {
            return ExtractOutcome.NoNro;
        }

        var target = Path.Combine(workDir, safeName);
        using (var input = entry.Open())
        using (var output = File.Create(target))
        {
            input.CopyTo(output);
        }

        nroPath = target;
        fileName = safeName;
        return ExtractOutcome.Ok;
    }
}
