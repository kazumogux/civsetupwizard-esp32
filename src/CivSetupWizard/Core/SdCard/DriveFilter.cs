namespace CivSetup.Core.SdCard;

/// <summary>ドライブ一覧での分類（表示の絞り込みと選択可否の判定に使う）。</summary>
public enum DriveCategory
{
    /// <summary>SD カード候補: リムーバブル・メディアあり・容量あり。</summary>
    Candidate,

    /// <summary>固定ドライブ（SD リーダーが固定として見える環境がある）。</summary>
    Fixed,

    /// <summary>システムドライブ（OS が入っている）。選択不可。</summary>
    System,

    /// <summary>ネットワークドライブ（NAS 等）。選択不可。</summary>
    Network,

    /// <summary>メディアなし・容量 0。選択不可。</summary>
    NoMedia,

    /// <summary>CD-ROM 等その他の種類。選択不可。</summary>
    Other,
}

/// <summary>
/// SD ドライブ一覧の絞り込み（純粋ロジック）。
/// 既定では SD カード候補（リムーバブル）だけを表示し、
/// 「すべてのドライブを表示」時のみ固定ドライブ等も出す。
/// システム/ネットワーク/メディアなしは表示しても選択できない。
/// </summary>
public static class DriveFilter
{
    public static DriveCategory Classify(DriveCandidate drive, string? systemRootPath)
    {
        if (!string.IsNullOrEmpty(systemRootPath) &&
            string.Equals(
                NormalizeRoot(drive.RootPath),
                NormalizeRoot(systemRootPath),
                StringComparison.OrdinalIgnoreCase))
        {
            return DriveCategory.System;
        }

        if (string.Equals(drive.DriveTypeName, "Network", StringComparison.OrdinalIgnoreCase))
        {
            return DriveCategory.Network;
        }

        if (!drive.IsReady || drive.TotalSize <= 0)
        {
            return DriveCategory.NoMedia;
        }

        if (string.Equals(drive.DriveTypeName, "Removable", StringComparison.OrdinalIgnoreCase))
        {
            return DriveCategory.Candidate;
        }

        if (string.Equals(drive.DriveTypeName, "Fixed", StringComparison.OrdinalIgnoreCase))
        {
            return DriveCategory.Fixed;
        }

        return DriveCategory.Other;
    }

    /// <summary>一覧で選択できるか（候補と、明示表示時の固定ドライブのみ）。</summary>
    public static bool IsSelectable(DriveCandidate drive, string? systemRootPath) =>
        Classify(drive, systemRootPath) is DriveCategory.Candidate or DriveCategory.Fixed;

    /// <summary>
    /// 表示するドライブを絞り込み、候補 → 固定 → その他の順に並べる。
    /// showAll=false では SD カード候補のみ。
    /// </summary>
    public static IReadOnlyList<DriveCandidate> Filter(
        IEnumerable<DriveCandidate> drives, string? systemRootPath, bool showAll)
    {
        return drives
            .Where(d => showAll || Classify(d, systemRootPath) == DriveCategory.Candidate)
            .OrderBy(d => Rank(Classify(d, systemRootPath)))
            .ThenBy(d => d.RootPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// 絞り込み適用後の選択位置を決める（純粋ロジック）。
    /// - 選択中ドライブ（preserveRootPath）が一覧に残っていればそれを維持する
    ///   （「すべてのドライブを表示」の ON/OFF で選択が勝手に変わらない）。
    /// - 選択中ドライブが絞り込みで消えた場合は未選択（-1）。別のドライブを
    ///   勝手に選ばない（固定ドライブ等への誤選択防止）。
    /// - 未選択のときだけ、SD カード候補（リムーバブル）を自動選択する。
    ///   固定/システム/ネットワークドライブは自動選択しない。
    /// </summary>
    public static int ResolveSelection(
        IReadOnlyList<DriveCandidate> visibleDrives,
        string? systemRootPath,
        string? preserveRootPath)
    {
        if (!string.IsNullOrEmpty(preserveRootPath))
        {
            for (var i = 0; i < visibleDrives.Count; i++)
            {
                if (string.Equals(
                        visibleDrives[i].RootPath, preserveRootPath,
                        StringComparison.OrdinalIgnoreCase) &&
                    IsSelectable(visibleDrives[i], systemRootPath))
                {
                    return i;
                }
            }

            return -1;
        }

        for (var i = 0; i < visibleDrives.Count; i++)
        {
            if (Classify(visibleDrives[i], systemRootPath) == DriveCategory.Candidate)
            {
                return i;
            }
        }

        return -1;
    }

    private static int Rank(DriveCategory category) => category switch
    {
        DriveCategory.Candidate => 0,
        DriveCategory.Fixed => 1,
        DriveCategory.NoMedia => 2,
        DriveCategory.Other => 3,
        DriveCategory.Network => 4,
        DriveCategory.System => 5,
        _ => 6,
    };

    private static string NormalizeRoot(string path) =>
        path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
}
