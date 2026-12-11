using CivSetup.Core.Localization;

namespace CivSetup.Core.ExFat;

/// <summary>exFAT インストーラー実行に必要な付随ファイルの種別。</summary>
public enum ExFatCompanionKind
{
    ProdKeys = 0,
    Nx1Firmware = 1,
    Nx2Firmware = 2,
}

/// <summary>
/// 付随ファイル 1 種別の選択状態チェック（存在・件数・合計サイズのみ）。
/// prod.keys は存在とサイズだけを見て中身は開かない。
/// </summary>
public sealed record ExFatCompanionCheck(
    ExFatCompanionKind Kind,
    string? SourcePath,
    bool Exists,
    int FileCount,
    long TotalBytes,
    int NcaCount)
{
    /// <summary>選択されていて、中身（ファイル）が 1 つ以上あるか。</summary>
    public bool Ok => Exists && FileCount > 0 && TotalBytes > 0;

    /// <summary>SD ルート相対の配置先（'/' 区切り、フォルダは末尾 '/'）。</summary>
    public string RelativePath => ExFatCompanions.RelativePath(Kind);
}

/// <summary>SD / FTP へ送る付随ファイル 1 件（元パス → 配置先相対パス）。</summary>
public sealed record ExFatCompanionFile(
    ExFatCompanionKind Kind,
    string SourcePath,
    string RelativePath,
    long Size);

/// <summary>付随ファイルの配置計画（選択された分だけ）と不足種別。</summary>
public sealed record ExFatCompanionPlan(
    IReadOnlyList<ExFatCompanionFile> Files,
    IReadOnlyList<ExFatCompanionKind> IncludedKinds,
    IReadOnlyList<ExFatCompanionKind> MissingKinds,
    long TotalBytes)
{
    public bool Complete => MissingKinds.Count == 0;
}

/// <summary>
/// exFAT インストーラーの付随ファイル
/// （prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/）の純粋ロジック。
///
/// SD が PC に挿さっている「6 exFATファイル」で選択・配置するのが基本で、FTP 経由でも
/// 同じ選択を「9 exFAT」で送信対象に含める。prod.keys の中身は一切読まず、
/// 存在とサイズだけを確認する（コピーはファイル単位の複製のみ）。
/// フォルダ内ファイルも中身は読まない（件数・合計サイズ・.nca 数だけ）。
/// </summary>
public static class ExFatCompanions
{
    /// <summary>配置先フォルダ（SD ルート相対）。インストーラーと同じ場所。</summary>
    public const string BaseRelativeDir = "switch/nx2-exfat-installer";

    public static readonly IReadOnlyList<ExFatCompanionKind> All =
    [
        ExFatCompanionKind.ProdKeys,
        ExFatCompanionKind.Nx1Firmware,
        ExFatCompanionKind.Nx2Firmware,
    ];

    /// <summary>種別ごとの SD ルート相対の配置先（フォルダは末尾 '/'）。</summary>
    public static string RelativePath(ExFatCompanionKind kind) => kind switch
    {
        ExFatCompanionKind.ProdKeys => BaseRelativeDir + "/prod.keys",
        ExFatCompanionKind.Nx1Firmware => BaseRelativeDir + "/nx1_fw/",
        _ => BaseRelativeDir + "/firmwares/NX2_23_0_1/",
    };

    /// <summary>表示名（文言キーではなく固定の技術名）。</summary>
    public static string DisplayName(ExFatCompanionKind kind) => kind switch
    {
        ExFatCompanionKind.ProdKeys => "prod.keys",
        ExFatCompanionKind.Nx1Firmware => "nx1_fw/",
        _ => "firmwares/NX2_23_0_1/",
    };

    public static bool IsDirectory(ExFatCompanionKind kind) =>
        kind != ExFatCompanionKind.ProdKeys;

    /// <summary>
    /// 選択パスをチェックする。未選択・存在しない場合は Exists=false。
    /// フォルダは再帰的に件数・合計サイズ・.nca 数だけを数える。
    /// </summary>
    public static ExFatCompanionCheck Check(ExFatCompanionKind kind, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return new ExFatCompanionCheck(kind, null, false, 0, 0, 0);
        }

        try
        {
            if (!IsDirectory(kind))
            {
                var info = new FileInfo(sourcePath);
                return info.Exists
                    ? new ExFatCompanionCheck(kind, sourcePath, true, 1, info.Length, 0)
                    : new ExFatCompanionCheck(kind, sourcePath, false, 0, 0, 0);
            }

            if (!Directory.Exists(sourcePath))
            {
                return new ExFatCompanionCheck(kind, sourcePath, false, 0, 0, 0);
            }

            var count = 0;
            var nca = 0;
            long total = 0;
            foreach (var file in EnumerateFiles(sourcePath))
            {
                count++;
                total += new FileInfo(file).Length;
                if (file.EndsWith(".nca", StringComparison.OrdinalIgnoreCase))
                {
                    nca++;
                }
            }

            return new ExFatCompanionCheck(kind, sourcePath, true, count, total, nca);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ExFatCompanionCheck(kind, sourcePath, false, 0, 0, 0);
        }
    }

    /// <summary>
    /// 選択（種別 → 元パス、null は未選択）から配置計画を作る。
    /// 選択されていてチェック OK の種別だけをファイル単位に展開し、
    /// 未選択・不足の種別は MissingKinds に残す（インストーラーだけの
    /// 配置も可能にし、不足は呼び出し側が明示する）。
    /// 選択されているのに読めない種別がある場合は error で止める
    /// （黙って欠けたまま配置しないため。未選択は止めない）。
    /// </summary>
    public static ExFatCompanionPlan? TryPlan(
        IReadOnlyDictionary<ExFatCompanionKind, string?> selections,
        out Msg error)
    {
        error = default;
        var files = new List<ExFatCompanionFile>();
        var included = new List<ExFatCompanionKind>();
        var missing = new List<ExFatCompanionKind>();
        long total = 0;

        foreach (var kind in All)
        {
            selections.TryGetValue(kind, out var sourcePath);
            if (string.IsNullOrWhiteSpace(sourcePath))
            {
                missing.Add(kind);
                continue;
            }

            var check = Check(kind, sourcePath);
            if (!check.Ok)
            {
                error = Msg.Of("sd.companion.invalid", DisplayName(kind));
                return null;
            }

            included.Add(kind);
            if (!IsDirectory(kind))
            {
                files.Add(new ExFatCompanionFile(kind, sourcePath, RelativePath(kind), check.TotalBytes));
                total += check.TotalBytes;
                continue;
            }

            var baseDir = RelativePath(kind).TrimEnd('/');
            foreach (var file in EnumerateFiles(sourcePath).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var relative = Path.GetRelativePath(sourcePath, file)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                if (!SdCard.KaihenPackage.IsSafeRelativePath(relative))
                {
                    error = Msg.Of("sd.companion.invalid", DisplayName(kind));
                    return null;
                }

                var size = new FileInfo(file).Length;
                files.Add(new ExFatCompanionFile(kind, file, baseDir + "/" + relative, size));
                total += size;
            }
        }

        return new ExFatCompanionPlan(files, included, missing, total);
    }

    private static IEnumerable<string> EnumerateFiles(string root)
    {
        // リンク先を辿って想定外の場所までコピーしないよう、再解析ポイントは除外する。
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true,
        };
        return Directory.EnumerateFiles(root, "*", options);
    }
}
