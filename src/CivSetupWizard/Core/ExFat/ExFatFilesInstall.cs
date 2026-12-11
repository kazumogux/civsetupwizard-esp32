using CivSetup.Core.Localization;
using CivSetup.Core.SdCard;

namespace CivSetup.Core.ExFat;

/// <summary>
/// SD カード上の exFAT ファイル一式の実地確認結果。
/// 「配置したつもり」と実カードの食い違い（フォルダ自体が無い等）を
/// 記録ではなくカードの中身で判定するために使う。
/// </summary>
public sealed record ExFatCardStatus(
    bool InstallerPresent,
    IReadOnlyList<ExFatCompanionKind> PresentCompanions,
    IReadOnlyList<ExFatCompanionKind> MissingCompanions)
{
    /// <summary>インストーラー＋付随ファイル 3 種がすべてカード上にあるか。</summary>
    public bool Complete => InstallerPresent && MissingCompanions.Count == 0;
}

/// <summary>
/// 「6 exFATファイル」ページ専用の配置・検証ロジック。
/// kaiHEN 配置（SdCardInstaller）とは分離し、インストーラーと付随ファイルだけを
/// /switch/nx2-exfat-installer/ へ置いて、置いた後にカードを読み直して検証する。
/// prod.keys の中身は読まない（存在・サイズとファイル複製のみ）。
/// </summary>
public static class ExFatFilesInstaller
{
    /// <summary>インストーラーの SD ルート相対配置先（付随ファイルと同じフォルダ）。</summary>
    public const string InstallerRelativePath =
        ExFatCompanions.BaseRelativeDir + "/" + ExFatPlan.ExpectedInstallerName;

    /// <summary>
    /// カード（targetRoot）上の exFAT ファイルの有無を実地確認する。
    /// - インストーラー: /switch/nx2-exfat-installer/nx2-exfat-installer.nro が非空で存在
    /// - prod.keys: 非空で存在
    /// - nx1_fw/: ファイルが 1 つ以上ある
    /// - firmwares/NX2_23_0_1/: .cnmt と .nca が両方ある
    ///   （フォルダが二重になっていて直下に無い場合は「無い」と判定する）
    /// </summary>
    public static ExFatCardStatus CheckCard(string targetRoot)
    {
        var present = new List<ExFatCompanionKind>();
        var missing = new List<ExFatCompanionKind>();
        foreach (var kind in ExFatCompanions.All)
        {
            (IsCompanionOnCard(targetRoot, kind) ? present : missing).Add(kind);
        }

        return new ExFatCardStatus(
            IsNonEmptyFile(ToFullPath(targetRoot, InstallerRelativePath)),
            present,
            missing);
    }

    private static bool IsCompanionOnCard(string targetRoot, ExFatCompanionKind kind)
    {
        try
        {
            var relative = ExFatCompanions.RelativePath(kind).TrimEnd('/');
            var full = ToFullPath(targetRoot, relative);
            if (!ExFatCompanions.IsDirectory(kind))
            {
                return IsNonEmptyFile(full);
            }

            if (!Directory.Exists(full))
            {
                return false;
            }

            if (kind == ExFatCompanionKind.Nx2Firmware)
            {
                // インストーラーが探すのはこのフォルダ直下の .cnmt + .nca。
                var hasCnmt = Directory.EnumerateFiles(full, "*.cnmt").Any();
                var hasNca = Directory.EnumerateFiles(full, "*.nca").Any();
                return hasCnmt && hasNca;
            }

            return Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsNonEmptyFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string ToFullPath(string targetRoot, string relativePath) =>
        Path.Combine(targetRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public sealed record Result(
        bool Ok,
        Msg Message,
        ExFatCardStatus StatusAfter);

    /// <summary>
    /// インストーラー（installerPath、null なら置かない）と付随ファイル計画を
    /// カードへ配置し、最後に CheckCard で読み直して検証する。
    /// 既存の同名ファイル・フォルダはタイムスタンプ付きで退避してから置く
    /// （SdCardInstaller と同じ作法）。検証で置いたはずのものが無ければ失敗にする。
    /// </summary>
    public static Result Install(
        string targetRoot,
        string? installerPath,
        ExFatCompanionPlan companionPlan,
        DateTime timestamp,
        Action<int>? progressPercent,
        Action<Msg>? log,
        CancellationToken cancellationToken)
    {
        try
        {
            var installerSize = string.IsNullOrEmpty(installerPath)
                ? 0
                : new FileInfo(installerPath).Length;
            var totalBytes = Math.Max(1, installerSize + companionPlan.TotalBytes);
            long doneBytes = 0;
            void Report(long add)
            {
                doneBytes += add;
                progressPercent?.Invoke((int)Math.Clamp(doneBytes * 100 / totalBytes, 0, 100));
            }

            if (!string.IsNullOrEmpty(installerPath))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = ToFullPath(targetRoot, InstallerRelativePath);
                var destinationDir = Path.GetDirectoryName(destination)!;
                Directory.CreateDirectory(destinationDir);
                BackupIfExists(destination, timestamp, log);
                CopyWithProgress(installerPath, destination, Report, cancellationToken);
                log?.Invoke(Msg.Of("sd.install.extraDone", InstallerRelativePath));
            }

            // 付随ファイル: 既存の同名フォルダ/ファイルは丸ごと退避してから置く。
            foreach (var kind in companionPlan.IncludedKinds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = ExFatCompanions.RelativePath(kind).TrimEnd('/');
                var destination = ToFullPath(targetRoot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                BackupIfExists(destination, timestamp, log);
            }

            foreach (var companion in companionPlan.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var destination = ToFullPath(targetRoot, companion.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                CopyWithProgress(companion.SourcePath, destination, Report, cancellationToken);
            }

            foreach (var kind in companionPlan.IncludedKinds)
            {
                log?.Invoke(Msg.Of(
                    "sd.install.companionDone", ExFatCompanions.RelativePath(kind)));
            }

            // 配置記録ではなくカードを読み直して検証する。
            var status = CheckCard(targetRoot);
            var missingPlaced = new List<string>();
            if (!string.IsNullOrEmpty(installerPath) && !status.InstallerPresent)
            {
                missingPlaced.Add(InstallerRelativePath);
            }

            missingPlaced.AddRange(companionPlan.IncludedKinds
                .Where(kind => status.MissingCompanions.Contains(kind))
                .Select(kind => ExFatCompanions.RelativePath(kind)));
            if (missingPlaced.Count > 0)
            {
                return new Result(
                    false,
                    Msg.Of("sd.install.verifyFailed", string.Join(", ", missingPlaced)),
                    status);
            }

            progressPercent?.Invoke(100);
            return new Result(true, Msg.Of("exfatfiles.install.done"), status);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Result(
                false,
                Msg.Of("sd.install.failed", ex.GetType().Name, ex.Message),
                CheckCard(targetRoot));
        }
    }

    /// <summary>既存ファイル・フォルダをタイムスタンプ付き名へ退避する（無ければ何もしない）。</summary>
    private static void BackupIfExists(string destination, DateTime timestamp, Action<Msg>? log)
    {
        var isDirectory = Directory.Exists(destination);
        if (!isDirectory && !File.Exists(destination))
        {
            return;
        }

        var parentDir = Path.GetDirectoryName(destination)!;
        var oldName = SdCardInstaller.BackupName(
            Path.GetFileName(destination), timestamp,
            name => Directory.Exists(Path.Combine(parentDir, name)) ||
                    File.Exists(Path.Combine(parentDir, name)));
        if (isDirectory)
        {
            Directory.Move(destination, Path.Combine(parentDir, oldName));
        }
        else
        {
            File.Move(destination, Path.Combine(parentDir, oldName));
        }

        log?.Invoke(Msg.Of("sd.install.backupFile", oldName));
    }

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
