using System.IO.Compression;
using CivSetup.Core.ExFat;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetup.Core.SdCard;

/// <summary>SD 配置先候補（DriveInfo から UI が詰める。判定は純粋関数）。</summary>
public sealed record DriveCandidate(
    string RootPath,
    string Label,
    string DriveTypeName,
    string FileSystem,
    long TotalSize,
    long FreeSpace,
    bool IsReady);

public enum DriveVerdict
{
    /// <summary>リムーバブルで書き込み可。</summary>
    Ok,

    /// <summary>exFAT: 本体が exFAT 有効化済みか確認が要る。</summary>
    NeedsExFatConfirmation,

    /// <summary>固定/システム/不明ドライブ: ブロック。</summary>
    Blocked,

    /// <summary>未準備（メディアなし等）。</summary>
    NotReady,
}

public static class DriveSafety
{
    /// <summary>
    /// 配置先として安全か判定する。
    /// システム/ネットワークドライブは理由を問わずブロックする。
    /// 固定ドライブは既定でブロックし、「すべてのドライブを表示」で
    /// ユーザーが明示的に選んだ場合（allowFixedDrive）だけ配置を許す
    /// （SD リーダーが固定ドライブとして見える環境向け）。
    /// フォーマット側（SdFormat）は常に既定のまま＝リムーバブルのみ。
    /// </summary>
    public static DriveVerdict Evaluate(
        DriveCandidate drive, string? systemRootPath, bool allowFixedDrive = false)
    {
        if (!drive.IsReady || drive.TotalSize <= 0)
        {
            return DriveVerdict.NotReady;
        }

        if (!string.IsNullOrEmpty(systemRootPath) &&
            string.Equals(
                NormalizeRoot(drive.RootPath),
                NormalizeRoot(systemRootPath),
                StringComparison.OrdinalIgnoreCase))
        {
            return DriveVerdict.Blocked;
        }

        var removable = string.Equals(
            drive.DriveTypeName, "Removable", StringComparison.OrdinalIgnoreCase);
        var fixedDrive = string.Equals(
            drive.DriveTypeName, "Fixed", StringComparison.OrdinalIgnoreCase);
        if (!removable && !(allowFixedDrive && fixedDrive))
        {
            return DriveVerdict.Blocked;
        }

        if (string.Equals(drive.FileSystem, "exFAT", StringComparison.OrdinalIgnoreCase))
        {
            return DriveVerdict.NeedsExFatConfirmation;
        }

        return DriveVerdict.Ok;
    }

    public static bool IsFat32(DriveCandidate drive) =>
        string.Equals(drive.FileSystem, "FAT32", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeRoot(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}

/// <summary>配置する 1 ファイル（zip 内エントリ → SD 上の相対パス）。</summary>
public sealed record SdFileEntry(string ZipEntryName, string RelativePath, long Size, bool ExistsOnTarget);

/// <summary>kaiHEN zip から作る SD 配置計画。</summary>
public sealed record SdInstallPlan(
    IReadOnlyList<SdFileEntry> Files,
    long TotalBytes,
    IReadOnlyList<string> OverwritePaths,
    bool KaihenFolderExists)
{
    public int FileCount => Files.Count;
}

public static class KaihenPackage
{
    /// <summary>配置後に必ず存在すべきファイル（SD ルート相対、'/' 区切り）。</summary>
    public static readonly IReadOnlyList<string> RequiredFiles =
    [
        "hbmenu.nro",
        "kaihen/bin/hen/main",
        "kaihen/bin/ro/main",
        "kaihen/bin/game/main",
    ];

    /// <summary>
    /// bootstrap.bin の配置先候補（新配置→旧配置の順）。
    /// 20261219.1 からは kaihen/bin/bootstrap.bin、旧配布物は
    /// kaihen/bootstrap.bin。Civ-Autoloader は両方読めるので、
    /// どちらか一方にあればよい。
    /// </summary>
    public static readonly IReadOnlyList<string> BootstrapPaths =
    [
        "kaihen/bin/bootstrap.bin",
        "kaihen/bootstrap.bin",
    ];

    /// <summary>相対パス集合に bootstrap.bin（どちらかの配置）が含まれるか。</summary>
    public static bool HasBootstrap(IReadOnlyCollection<string> relativePaths) =>
        BootstrapPaths.Any(p => relativePaths.Contains(p, StringComparer.OrdinalIgnoreCase));

    public const long MaxZipSize = 128L * 1024 * 1024;
    public const long MaxEntrySize = 64L * 1024 * 1024;
    public const long MaxTotalSize = 256L * 1024 * 1024;
    public const int MaxEntries = 4096;

    /// <summary>
    /// kaiHEN zip を読み、sdcard/ の中身を SD ルートへ置く計画を作る。
    /// sdcard/ が無い配布物はルート直下を対象にする。zip ルートの
    /// bootstrap.bin だけがあって kaihen/bootstrap.bin が無い場合は
    /// kaihen/ へ寄せる（上流の旧配布物対策）。
    /// </summary>
    public static SdInstallPlan? TryPlan(string zipPath, string targetRoot, out Msg error)
    {
        error = default;
        var info = new FileInfo(zipPath);
        if (!info.Exists)
        {
            error = Msg.Of("sd.pkg.notFound", Path.GetFileName(zipPath));
            return null;
        }

        if (info.Length > MaxZipSize)
        {
            error = Msg.Of("sd.pkg.tooLarge", ReleaseSource.FormatBytes(info.Length));
            return null;
        }

        List<(string Name, long Size)> entries;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            if (archive.Entries.Count > MaxEntries)
            {
                error = Msg.Of("sd.pkg.tooMany");
                return null;
            }

            entries = archive.Entries
                .Where(e => !e.FullName.EndsWith('/') && !e.FullName.EndsWith('\\'))
                .Select(e => (e.FullName.Replace('\\', '/'), e.Length))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            error = Msg.Of("sd.pkg.readFailed", Path.GetFileName(zipPath), ex.GetType().Name);
            return null;
        }

        foreach (var (name, _) in entries)
        {
            if (!IsSafeRelativePath(name))
            {
                error = Msg.Of("sd.pkg.unsafePath", name);
                return null;
            }
        }

        var hasSdcard = entries.Any(e => e.Name.StartsWith("sdcard/", StringComparison.OrdinalIgnoreCase));
        var files = new List<SdFileEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;

        foreach (var (name, size) in entries)
        {
            string? relative = null;
            if (hasSdcard)
            {
                if (name.StartsWith("sdcard/", StringComparison.OrdinalIgnoreCase))
                {
                    relative = name["sdcard/".Length..];
                }
                else if (string.Equals(name, "bootstrap.bin", StringComparison.OrdinalIgnoreCase))
                {
                    // sdcard 側に bootstrap.bin（新旧どちらの配置も）が無い旧配布物だけ寄せる。
                    var inSdcard = entries.Any(e =>
                        string.Equals(e.Name, "sdcard/kaihen/bootstrap.bin", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(e.Name, "sdcard/kaihen/bin/bootstrap.bin", StringComparison.OrdinalIgnoreCase));
                    if (!inSdcard)
                    {
                        relative = "kaihen/bootstrap.bin";
                    }
                }
            }
            else
            {
                relative = name;
            }

            if (string.IsNullOrEmpty(relative))
            {
                continue;
            }

            if (!IsSafeRelativePath(relative))
            {
                error = Msg.Of("sd.pkg.unsafePath", name);
                return null;
            }

            if (size > MaxEntrySize)
            {
                error = Msg.Of("sd.pkg.entryTooLarge", relative);
                return null;
            }

            if (!seen.Add(relative))
            {
                error = Msg.Of("sd.pkg.duplicate", relative);
                return null;
            }

            total += size;
            if (total > MaxTotalSize)
            {
                error = Msg.Of("sd.pkg.totalTooLarge");
                return null;
            }

            var targetPath = Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            files.Add(new SdFileEntry(name, relative, size, File.Exists(targetPath)));
        }

        var present = new HashSet<string>(files.Select(f => f.RelativePath), StringComparer.OrdinalIgnoreCase);
        var missing = RequiredFiles.Where(r => !present.Contains(r)).ToList();
        if (!HasBootstrap(present))
        {
            missing.Add(BootstrapPaths[0]);
        }

        if (missing.Count > 0)
        {
            error = Msg.Of("sd.pkg.missingRequired", string.Join(", ", missing));
            return null;
        }

        return new SdInstallPlan(
            files,
            total,
            files.Where(f => f.ExistsOnTarget).Select(f => f.RelativePath).ToArray(),
            Directory.Exists(Path.Combine(targetRoot, "kaihen")));
    }

    /// <summary>相対パスとして安全か（絶対パス・..・ドライブ指定を弾く）。</summary>
    public static bool IsSafeRelativePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('/') || path.StartsWith('\\'))
        {
            return false;
        }

        if (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
        {
            return false;
        }

        return path.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != "..");
    }
}

/// <summary>SD 配置の実行（バックアップ → 展開 → 検証）。無関係ファイルは触らない。</summary>
public static class SdCardInstaller
{
    /// <summary>バックアップ名: kaihen.bak-20261209-094500（衝突時は -2, -3…）。</summary>
    public static string BackupName(string baseName, DateTime timestamp, Func<string, bool> exists)
    {
        var stem = $"{baseName}.bak-{timestamp:yyyyMMdd-HHmmss}";
        var candidate = stem;
        var suffix = 2;
        while (exists(candidate))
        {
            candidate = $"{stem}-{suffix++}";
        }

        return candidate;
    }

    public sealed record Result(
        bool Ok,
        Msg Message,
        string? BackupFolderName,
        IReadOnlyList<string> MissingAfterInstall);

    /// <summary>
    /// 計画どおりに配置する。既存 kaihen/ はタイムスタンプ付きで退避してから書く。
    /// s2NroPath があれば switch/Civ-Autoloader-S2.nro へ置く（既存は退避）。
    /// </summary>
    public static Result Install(
        string kaihenZipPath,
        SdInstallPlan plan,
        string targetRoot,
        string? s2NroPath,
        DateTime timestamp,
        Action<int>? progressPercent,
        Action<Msg>? log,
        CancellationToken cancellationToken) =>
        Install(
            kaihenZipPath, plan, targetRoot, s2NroPath,
            Array.Empty<SdExtraFile>(), null, timestamp, progressPercent, log, cancellationToken);

    /// <summary>
    /// kaiHEN 配置に加えて、選んだソフトと exFAT インストーラー（extraFiles）と
    /// 付随ファイル（companionPlan: prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/）も
    /// 一緒に配置する（SD カード経由）。既存ファイル・フォルダは退避してから置く。
    /// 進捗は全ファイルの合計バイトに対する割合。
    /// </summary>
    public static Result Install(
        string kaihenZipPath,
        SdInstallPlan plan,
        string targetRoot,
        string? s2NroPath,
        IReadOnlyList<SdExtraFile> extraFiles,
        ExFatCompanionPlan? companionPlan,
        DateTime timestamp,
        Action<int>? progressPercent,
        Action<Msg>? log,
        CancellationToken cancellationToken)
    {
        string? backupName = null;
        try
        {
            var kaihenDir = Path.Combine(targetRoot, "kaihen");
            if (Directory.Exists(kaihenDir))
            {
                backupName = BackupName(
                    "kaihen", timestamp,
                    name => Directory.Exists(Path.Combine(targetRoot, name)) ||
                            File.Exists(Path.Combine(targetRoot, name)));
                Directory.Move(kaihenDir, Path.Combine(targetRoot, backupName));
                log?.Invoke(Msg.Of("sd.install.backup", backupName));
            }

            var companionFiles = companionPlan?.Files ?? Array.Empty<ExFatCompanionFile>();
            var totalBytes = Math.Max(
                1,
                plan.TotalBytes + extraFiles.Sum(f => f.Size) +
                companionFiles.Sum(f => f.Size) +
                (string.IsNullOrEmpty(s2NroPath) ? 0 : new FileInfo(s2NroPath).Length));
            long doneBytes = 0;
            void Report(long add)
            {
                doneBytes += add;
                progressPercent?.Invoke((int)Math.Clamp(doneBytes * 100 / totalBytes, 0, 100));
            }

            using (var archive = ZipFile.OpenRead(kaihenZipPath))
            {
                var byName = archive.Entries.ToDictionary(
                    e => e.FullName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
                foreach (var file in plan.Files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!byName.TryGetValue(file.ZipEntryName, out var entry))
                    {
                        return new Result(false, Msg.Of("sd.pkg.readFailed", file.ZipEntryName, "missing"), backupName, []);
                    }

                    var destination = Path.Combine(
                        targetRoot, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);
                    Report(file.Size);
                }
            }

            if (!string.IsNullOrEmpty(s2NroPath))
            {
                var switchDir = Path.Combine(targetRoot, "switch");
                Directory.CreateDirectory(switchDir);
                var destination = Path.Combine(switchDir, "Civ-Autoloader-S2.nro");
                if (File.Exists(destination))
                {
                    var oldName = BackupName(
                        "Civ-Autoloader-S2.nro", timestamp,
                        name => File.Exists(Path.Combine(switchDir, name)));
                    File.Move(destination, Path.Combine(switchDir, oldName));
                    log?.Invoke(Msg.Of("sd.install.backupFile", oldName));
                }

                CopyWithProgress(s2NroPath, destination, Report, cancellationToken);
                log?.Invoke(Msg.Of("sd.install.s2Done"));
            }

            foreach (var extra in extraFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = Path.Combine(
                    targetRoot, extra.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                var destinationDir = Path.GetDirectoryName(destination)!;
                Directory.CreateDirectory(destinationDir);
                if (File.Exists(destination))
                {
                    var oldName = BackupName(
                        extra.FileName, timestamp,
                        name => File.Exists(Path.Combine(destinationDir, name)));
                    File.Move(destination, Path.Combine(destinationDir, oldName));
                    log?.Invoke(Msg.Of("sd.install.backupFile", oldName));
                }

                CopyWithProgress(extra.SourcePath, destination, Report, cancellationToken);
                log?.Invoke(Msg.Of("sd.install.extraDone", extra.RelativePath));
            }

            // 付随ファイル: 既存の同名フォルダ/ファイルは丸ごと退避してから置く。
            foreach (var kind in companionPlan?.IncludedKinds ?? Array.Empty<ExFatCompanionKind>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = ExFatCompanions.RelativePath(kind).TrimEnd('/');
                var destination = Path.Combine(
                    targetRoot, relative.Replace('/', Path.DirectorySeparatorChar));
                var parentDir = Path.GetDirectoryName(destination)!;
                Directory.CreateDirectory(parentDir);
                if (Directory.Exists(destination) || File.Exists(destination))
                {
                    var baseName = Path.GetFileName(destination);
                    var oldName = BackupName(
                        baseName, timestamp,
                        name => Directory.Exists(Path.Combine(parentDir, name)) ||
                                File.Exists(Path.Combine(parentDir, name)));
                    if (Directory.Exists(destination))
                    {
                        Directory.Move(destination, Path.Combine(parentDir, oldName));
                    }
                    else
                    {
                        File.Move(destination, Path.Combine(parentDir, oldName));
                    }

                    log?.Invoke(Msg.Of("sd.install.backupFile", oldName));
                }
            }

            foreach (var companion in companionFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = Path.Combine(
                    targetRoot, companion.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyWithProgress(companion.SourcePath, destination, Report, cancellationToken);
            }

            foreach (var kind in companionPlan?.IncludedKinds ?? Array.Empty<ExFatCompanionKind>())
            {
                log?.Invoke(Msg.Of(
                    "sd.install.companionDone", ExFatCompanions.RelativePath(kind)));
            }

            var missing = KaihenPackage.RequiredFiles
                .Where(r => !File.Exists(Path.Combine(
                    targetRoot, r.Replace('/', Path.DirectorySeparatorChar))))
                .Concat(extraFiles
                    .Where(e => !File.Exists(Path.Combine(
                        targetRoot, e.RelativePath.Replace('/', Path.DirectorySeparatorChar))))
                    .Select(e => e.RelativePath))
                .Concat(companionFiles
                    .Where(e => !File.Exists(Path.Combine(
                        targetRoot, e.RelativePath.Replace('/', Path.DirectorySeparatorChar))))
                    .Select(e => e.RelativePath))
                .ToList();
            if (!KaihenPackage.BootstrapPaths.Any(p => File.Exists(Path.Combine(
                    targetRoot, p.Replace('/', Path.DirectorySeparatorChar)))))
            {
                missing.Add(KaihenPackage.BootstrapPaths[0]);
            }

            if (missing.Count > 0)
            {
                return new Result(
                    false,
                    Msg.Of("sd.install.verifyFailed", string.Join(", ", missing)),
                    backupName,
                    missing);
            }

            progressPercent?.Invoke(100);
            return new Result(true, Msg.Of("sd.install.done", plan.FileCount), backupName, []);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new Result(
                false,
                Msg.Of("sd.install.failed", ex.GetType().Name, ex.Message),
                backupName,
                []);
        }
    }

    /// <summary>チャンクコピーで進捗（バイト加算）を報告する。</summary>
    private static void CopyWithProgress(
        string sourcePath,
        string destinationPath,
        Action<long> reportBytes,
        CancellationToken cancellationToken)
    {
        using var source = File.OpenRead(sourcePath);
        using var destination = File.Create(destinationPath);
        var buffer = new byte[1024 * 1024];
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            destination.Write(buffer, 0, read);
            reportBytes(read);
        }
    }
}

/// <summary>SD カード上の kaiHEN 必須ファイルの実地確認結果。</summary>
public sealed record KaihenCardStatus(
    IReadOnlyList<string> PresentFiles,
    IReadOnlyList<string> MissingFiles)
{
    public bool Complete => MissingFiles.Count == 0;
}

public static class KaihenCardCheck
{
    /// <summary>
    /// カード（targetRoot）上に kaiHEN の必須ファイルが非空で揃っているか
    /// 読み直して確認する。配置記録ではなくカードの中身で判定する。
    /// </summary>
    public static KaihenCardStatus CheckCard(string targetRoot)
    {
        var present = new List<string>();
        var missing = new List<string>();
        foreach (var relative in KaihenPackage.RequiredFiles)
        {
            var full = Path.Combine(
                targetRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            var ok = false;
            try
            {
                var info = new FileInfo(full);
                ok = info.Exists && info.Length > 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ok = false;
            }

            (ok ? present : missing).Add(relative);
        }

        // bootstrap.bin は新配置・旧配置のどちらかにあればよい。
        var bootstrapFound = KaihenPackage.BootstrapPaths.FirstOrDefault(p =>
        {
            try
            {
                var info = new FileInfo(Path.Combine(
                    targetRoot, p.Replace('/', Path.DirectorySeparatorChar)));
                return info.Exists && info.Length > 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        });
        if (bootstrapFound is not null)
        {
            present.Add(bootstrapFound);
        }
        else
        {
            missing.Add(KaihenPackage.BootstrapPaths[0]);
        }

        return new KaihenCardStatus(present, missing);
    }
}
