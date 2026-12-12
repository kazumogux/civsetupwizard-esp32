using CivSetup.Core.SdCard;

namespace CivSetup.Core.Placement;

/// <summary>「10 Express」再配置先としてのドライブ判定。</summary>
public enum ExpressDriveVerdict
{
    /// <summary>exFAT のリムーバブル（Express カード想定）。そのまま配置可。</summary>
    OkExFat,

    /// <summary>FAT32: 配置はできるが Express カードではない可能性が高い。明示確認が要る。</summary>
    WarnFat32,

    /// <summary>exFAT / FAT32 以外（NTFS 等）: Switch 2 が読めないためブロック。</summary>
    BlockedOtherFs,

    /// <summary>固定/システム/ネットワーク等: ブロック。</summary>
    Blocked,

    /// <summary>未準備（メディアなし等）。</summary>
    NotReady,
}

/// <summary>
/// exFAT 有効化後に microSD Express（exFAT）へ一式を再配置する
/// 「10 Express」ページの純粋ロジック。フォーマットは行わない
/// （Express カードは exFAT のまま使う）。任意ステップなので
/// 配置しなくても次へ進める。
/// </summary>
public static class ExpressPlacement
{
    public static ExpressDriveVerdict Evaluate(
        DriveCandidate drive, string? systemRootPath, bool allowFixedDrive = false)
    {
        var safety = DriveSafety.Evaluate(drive, systemRootPath, allowFixedDrive);
        switch (safety)
        {
            case DriveVerdict.NotReady:
                return ExpressDriveVerdict.NotReady;
            case DriveVerdict.Blocked:
                return ExpressDriveVerdict.Blocked;
            case DriveVerdict.NeedsExFatConfirmation:
                // このページでは exFAT が正解（有効化済み前提）。
                return ExpressDriveVerdict.OkExFat;
            default:
                return DriveSafety.IsFat32(drive)
                    ? ExpressDriveVerdict.WarnFat32
                    : ExpressDriveVerdict.BlockedOtherFs;
        }
    }

    /// <summary>
    /// 「本体は exFAT 有効化済みです」の明示確認が要るか。
    /// 「6 exFATファイル」で「有効化する」/「有効化しない・有効化済み」の
    /// どちらかを選んでいれば要らない（後者は有効化済みとして記録される）。
    /// 未決定（途中から開いた場合）だけ確認する。配置 UI は隠さない。
    /// </summary>
    public static bool NeedsExFatConfirmation(ExFatChoice choice) =>
        choice == ExFatChoice.Undecided;

    /// <summary>
    /// 配置ボタンを有効にしてよいか。exFAT 有効化がセッションに記録済みか、
    /// ユーザーが有効化済みを確認した場合だけ配置できる。
    /// FAT32 はさらに明示確認チェックが要る。
    /// </summary>
    public static bool CanPlace(
        bool exFatEnabledOrConfirmed,
        bool busy,
        bool hasDrive,
        ExpressDriveVerdict verdict,
        bool fat32Confirmed) =>
        exFatEnabledOrConfirmed && !busy && hasDrive &&
        (verdict == ExpressDriveVerdict.OkExFat ||
         (verdict == ExpressDriveVerdict.WarnFat32 && fat32Confirmed));

    /// <summary>任意ステップ: 配置の有無にかかわらず次へ進める（配置中だけ止める）。</summary>
    public static bool CanAdvance(bool busy) => !busy;

    /// <summary>
    /// 再配置後の実地確認がすべて揃っているか。
    /// Express へ入れるのは kaiHEN 一式＋ソフトだけ（exFAT ファイルは不要）。
    /// </summary>
    public static bool IsComplete(bool kaihenComplete, bool appsAllPresent) =>
        kaihenComplete && appsAllPresent;
}
