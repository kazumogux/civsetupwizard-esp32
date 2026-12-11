using CivSetup.Core.ExFat;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Placement;

/// <summary>
/// ソフト（.nro）と exFAT インストーラーの配置経路。
/// 本体はオフライン前提のため、既定は SD カード経由
/// （SD が PC に挿さっている「5 SD card」〜「6 exFATファイル」で /switch/ へ配置）。
/// FTP 経由は kaiHEN 起動後に「8 アプリ」/「9 exFAT」で送信する従来方式で、
/// N-Hole（本体と PC の両方を接続）か家の LAN（90DNS）が前提になる。
/// </summary>
public enum PlacementRoute
{
    SdCard = 0,
    Ftp = 1,
}

public static class PlacementRoutes
{
    /// <summary>未保存・不明な値のときの既定（オフラインで完結する SD 経由）。</summary>
    public const PlacementRoute Default = PlacementRoute.SdCard;

    /// <summary>設定ファイルに書く値。</summary>
    public static string Code(PlacementRoute route) => route switch
    {
        PlacementRoute.Ftp => "ftp",
        _ => "sd",
    };

    /// <summary>設定ファイルの値を読む。不明なら null（既定に倒すのは呼び出し側）。</summary>
    public static PlacementRoute? Parse(string? code) => code?.Trim().ToLowerInvariant() switch
    {
        "sd" => PlacementRoute.SdCard,
        "ftp" => PlacementRoute.Ftp,
        _ => null,
    };

    /// <summary>
    /// 「Install finished」後に ESP32 の USB を抜いてよいか。
    /// SD 経由はもう使わないので抜いてよい。FTP 経由で N-Hole を使う場合は
    /// 送信が終わるまで電源を入れたままにする必要があるため、抜けない。
    /// </summary>
    public static bool CanUnplugEsp32AfterInstall(PlacementRoute route) =>
        route == PlacementRoute.SdCard;

    /// <summary>
    /// 「9 exFAT」で次へ進めるか。
    /// SD 経由はインストーラーを「6 exFATファイル」で配置済みか、飛ばす場合だけ進める。
    /// FTP 経由は従来どおり送信完了か飛ばす場合（判定は ExFatPlan 側）。
    /// </summary>
    public static bool CanAdvanceExFatSdRoute(bool installerPlaced, bool skipped) =>
        installerPlaced || skipped;

    /// <summary>
    /// 「6 exFATファイル」で次へ進めるか。「exFATを有効化する」が
    /// チェックされている場合は、選択中カードを読み直した実地確認で
    /// ファイル一式が揃っているときだけ進める（前回の配置記録だけでは
    /// 進めない。別カード・空カードに差し替わっている可能性があるため）。
    /// チェックを外した場合はそのまま進める。
    /// </summary>
    public static bool CanAdvanceExFatFilesPage(bool enabled, bool cardComplete) =>
        !enabled || cardComplete;

    /// <summary>
    /// 「5 SD準備」で次へ進めるか。kaiHEN 配置の確認は、選択中カードの
    /// 実地確認で必須ファイルが揃っているか、ユーザーがこのセッションで
    /// 手動確認チェックを入れた場合だけ満たす。バージョン確認は、
    /// このセッションで配置した（同梱版を置いた）か手動チェックで満たす。
    /// 前回の記録や自動で入ったチェックだけでは進めない。
    /// </summary>
    public static bool CanAdvanceSdPreparation(
        bool cardKaihenComplete,
        bool manualPlacedCheck,
        bool installedThisSession,
        bool manualVersionCheck) =>
        (cardKaihenComplete || manualPlacedCheck) &&
        (installedThisSession || manualVersionCheck);
}

/// <summary>
/// ウィザード内で共有する配置経路と、SD に配置したファイルの記録。
/// 経路の永続化は SettingsStore が行い、ここは実行中の状態だけを持つ。
/// </summary>
public static class PlacementSession
{
    private static readonly object Gate = new();
    private static readonly List<string> Placed = new();
    private static readonly List<ExFatCompanionKind> Companions = new();

    public static PlacementRoute Route { get; private set; } = PlacementRoutes.Default;

    public static bool IsSdRoute => Route == PlacementRoute.SdCard;

    /// <summary>「5 SD card」で SD の /switch/ に配置したファイル名（配置順）。</summary>
    public static IReadOnlyList<string> PlacedFiles
    {
        get
        {
            lock (Gate)
            {
                return Placed.ToList();
            }
        }
    }

    /// <summary>exFAT インストーラーを「6 exFATファイル」で配置済みか。</summary>
    public static bool ExFatInstallerPlaced { get; private set; }

    /// <summary>「6 exFATファイル」で配置済みの付随ファイル種別（prod.keys / nx1_fw/ / firmwares/）。</summary>
    public static IReadOnlyList<ExFatCompanionKind> PlacedCompanions
    {
        get
        {
            lock (Gate)
            {
                return Companions.ToList();
            }
        }
    }

    /// <summary>付随ファイルが揃っているか（3 種別すべて配置済み）。</summary>
    public static bool CompanionsComplete =>
        ExFatCompanions.All.All(kind => PlacedCompanions.Contains(kind));

    public static void SetRoute(PlacementRoute route) => Route = route;

    /// <summary>配置結果をまとめて記録する（設定復元用。再配置時は置き換える）。</summary>
    public static void MarkPlaced(
        IEnumerable<string> fileNames,
        bool exFatInstallerPlaced,
        IEnumerable<ExFatCompanionKind>? placedCompanions = null)
    {
        lock (Gate)
        {
            Placed.Clear();
            foreach (var name in fileNames)
            {
                if (!string.IsNullOrWhiteSpace(name) &&
                    !Placed.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    Placed.Add(name);
                }
            }

            ExFatInstallerPlaced = exFatInstallerPlaced;
            Companions.Clear();
            if (placedCompanions is not null)
            {
                foreach (var kind in placedCompanions)
                {
                    if (!Companions.Contains(kind))
                    {
                        Companions.Add(kind);
                    }
                }
            }
        }
    }

    /// <summary>
    /// 「5 SD card」の配置結果だけを記録する（exFAT の記録は消さない）。
    /// exFAT ファイルは「6 exFATファイル」で別に配置するため、互いに独立させる。
    /// </summary>
    public static void MarkSdFilesPlaced(IEnumerable<string> fileNames)
    {
        lock (Gate)
        {
            Placed.Clear();
            foreach (var name in fileNames)
            {
                if (!string.IsNullOrWhiteSpace(name) &&
                    !Placed.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    Placed.Add(name);
                }
            }
        }
    }

    /// <summary>
    /// 「6 exFATファイル」の配置結果だけを記録する（SD 配置の記録は消さない）。
    /// カード実地確認（ExFatFilesInstaller.CheckCard）の結果をそのまま渡す想定。
    /// </summary>
    public static void MarkExFatPlaced(
        bool exFatInstallerPlaced,
        IEnumerable<ExFatCompanionKind> placedCompanions)
    {
        lock (Gate)
        {
            ExFatInstallerPlaced = exFatInstallerPlaced;
            Companions.Clear();
            foreach (var kind in placedCompanions)
            {
                if (!Companions.Contains(kind))
                {
                    Companions.Add(kind);
                }
            }
        }
    }

    /// <summary>「5 SD card」の選択変更で、その配置記録だけを無効化する。</summary>
    public static void InvalidateSdFilesPlaced()
    {
        lock (Gate)
        {
            Placed.Clear();
        }
    }

    /// <summary>「6 exFATファイル」の選択変更で、その配置記録だけを無効化する。</summary>
    public static void InvalidateExFatPlaced()
    {
        lock (Gate)
        {
            Companions.Clear();
            ExFatInstallerPlaced = false;
        }
    }

    /// <summary>
    /// 選択変更で配置記録を無効化する（選択済みだが未配置の状態に戻す）。
    /// 配置成功時のみ MarkPlaced で記録し直す。
    /// </summary>
    public static void InvalidatePlaced() => ClearPlaced();

    public static void ClearPlaced()
    {
        lock (Gate)
        {
            Placed.Clear();
            Companions.Clear();
            ExFatInstallerPlaced = false;
        }
    }
}

/// <summary>
/// SD へ一緒に配置する 1 ファイル（手元またはキャッシュの .nro）。
/// 配置先は通常 switch/&lt;ファイル名&gt;、exFAT インストーラーは
/// 付随ファイル（prod.keys / nx1_fw/ / firmwares/）と同じ
/// switch/nx2-exfat-installer/ フォルダの中に置く。
/// </summary>
public sealed record SdExtraFile(string SourcePath, string FileName, long Size, bool IsExFatInstaller)
{
    /// <summary>SD ルート相対の配置先（'/' 区切り）。</summary>
    public string RelativePath => IsExFatInstaller
        ? "switch/nx2-exfat-installer/" + FileName
        : "switch/" + FileName;
}

/// <summary>
/// SD へ一緒に配置する追加ファイル（選んだソフト＋exFAT インストーラー）の計画。
/// ファイル名の安全化・重複・存在・サイズ上限をここで判定する純粋ロジック。
/// </summary>
public static class SdExtraPlan
{
    /// <summary>1 ファイルの上限（FTP 送信と同じ 512MB）。</summary>
    public const long MaxFileBytes = 512L * 1024 * 1024;

    /// <summary>
    /// 候補（元パス＋exFAT インストーラーかどうか）から計画を作る。
    /// 同名は後勝ちにせず重複として止める（どちらを置くか曖昧なため）。
    /// </summary>
    public static IReadOnlyList<SdExtraFile>? TryPlan(
        IEnumerable<(string SourcePath, bool IsExFatInstaller)> candidates,
        out Msg error)
    {
        error = default;
        var files = new List<SdExtraFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (sourcePath, isExFatInstaller) in candidates)
        {
            var fileName = HomebrewAssetSelector.SanitizeFileName(sourcePath);
            if (fileName is null ||
                !fileName.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
            {
                error = Msg.Of("sd.extra.notNro", Path.GetFileName(sourcePath));
                return null;
            }

            if (!seen.Add(fileName))
            {
                error = Msg.Of("sd.extra.duplicate", fileName);
                return null;
            }

            var info = new FileInfo(sourcePath);
            if (!info.Exists)
            {
                error = Msg.Of("sd.extra.notFound", fileName);
                return null;
            }

            if (info.Length <= 0 || info.Length > MaxFileBytes)
            {
                error = Msg.Of("sd.extra.tooLarge", fileName);
                return null;
            }

            files.Add(new SdExtraFile(sourcePath, fileName, info.Length, isExFatInstaller));
        }

        return files;
    }
}
