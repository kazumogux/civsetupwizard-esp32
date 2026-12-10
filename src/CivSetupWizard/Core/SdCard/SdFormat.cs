namespace CivSetup.Core.SdCard;

/// <summary>FAT32 フォーマットの可否判定（破壊的操作のため安全側）。</summary>
public enum SdFormatVerdict
{
    /// <summary>リムーバブルで FAT32 化できる。</summary>
    Allowed,

    /// <summary>既に FAT32。フォーマット不要。</summary>
    AlreadyFat32,

    /// <summary>固定/システム/不明ドライブ: ブロック。</summary>
    Blocked,

    /// <summary>未準備（メディアなし等）。</summary>
    NotReady,
}

/// <summary>
/// SD カード FAT32 フォーマットの純粋ロジック（対象判定・確認入力・コマンド生成）。
/// 実際のフォーマット実行は Services 側。ここでは一切書き込まない。
/// </summary>
public static class SdFormat
{
    /// <summary>Windows の旧 FAT32 フォーマット上限（これを超えると Windows の版により失敗し得る）。</summary>
    public const long LegacyFat32LimitBytes = 32L * 1024 * 1024 * 1024;

    public const string VolumeLabel = "SWITCH";

    public static SdFormatVerdict Evaluate(DriveCandidate drive, string? systemRootPath)
    {
        var verdict = DriveSafety.Evaluate(drive, systemRootPath);
        return verdict switch
        {
            DriveVerdict.NotReady => SdFormatVerdict.NotReady,
            DriveVerdict.Blocked => SdFormatVerdict.Blocked,
            _ when DriveSafety.IsFat32(drive) => SdFormatVerdict.AlreadyFat32,
            _ => SdFormatVerdict.Allowed,
        };
    }

    /// <summary>32GB 超か（Windows の版によっては format.com が拒否する）。</summary>
    public static bool IsLargeCard(DriveCandidate drive) => drive.TotalSize > LegacyFat32LimitBytes;

    /// <summary>ルートパスからドライブ文字（"E:"）を取り出す。不正なら null。</summary>
    public static string? DriveLetter(string? rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || rootPath.Length < 2 ||
            !char.IsLetter(rootPath[0]) || rootPath[1] != ':')
        {
            return null;
        }

        return char.ToUpperInvariant(rootPath[0]) + ":";
    }

    /// <summary>
    /// 明示確認の入力が対象ドライブ文字と一致するか。
    /// "E" / "E:" / "e:" を許容し、それ以外（パス等）は不一致。
    /// </summary>
    public static bool ConfirmationMatches(string? input, string? rootPath)
    {
        var letter = DriveLetter(rootPath);
        if (letter is null || string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var normalized = input.Trim().ToUpperInvariant();
        return normalized == letter || normalized == letter[..1];
    }

    /// <summary>
    /// format.com の引数。クイックフォーマット、確認プロンプト抑制、ラベル固定。
    /// ドライブ文字が取れない場合は例外（呼び出し側は事前に判定すること）。
    /// </summary>
    public static IReadOnlyList<string> FormatArguments(string rootPath)
    {
        var letter = DriveLetter(rootPath)
            ?? throw new ArgumentException("Drive letter required.", nameof(rootPath));
        return [letter, "/FS:FAT32", "/Q", "/Y", "/V:" + VolumeLabel];
    }
}
