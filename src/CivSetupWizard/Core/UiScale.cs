namespace CivSetup.Core;

/// <summary>
/// 表示倍率（100 / 125 / 150 / 200%）。純粋ロジックとして切り出し、
/// UI 側（Theme / UiLayout）は Factor を掛けるだけにする。
/// </summary>
public static class UiScale
{
    public static readonly IReadOnlyList<int> AllowedPercents = [100, 125, 150, 200];

    public const int DefaultPercent = 100;

    /// <summary>許可値以外は既定（100%）に倒す。</summary>
    public static int Normalize(int percent) =>
        AllowedPercents.Contains(percent) ? percent : DefaultPercent;

    public static double Factor(int percent) => Normalize(percent) / 100.0;

    /// <summary>設定ファイルの文字列を読む。読めなければ既定。</summary>
    public static int Parse(string? text) =>
        int.TryParse(text?.Trim().TrimEnd('%'), out var percent)
            ? Normalize(percent)
            : DefaultPercent;

    /// <summary>次の倍率（末尾の次は先頭へ戻る。ボタンでの循環用）。</summary>
    public static int Next(int percent)
    {
        var index = IndexOf(percent);
        return AllowedPercents[(index + 1) % AllowedPercents.Count];
    }

    /// <summary>1 段階拡大（上限で止まる。Ctrl++ 用）。</summary>
    public static int StepUp(int percent) =>
        AllowedPercents[Math.Min(IndexOf(percent) + 1, AllowedPercents.Count - 1)];

    /// <summary>1 段階縮小（下限で止まる。Ctrl+- 用）。</summary>
    public static int StepDown(int percent) =>
        AllowedPercents[Math.Max(IndexOf(percent) - 1, 0)];

    /// <summary>
    /// 実寸（ピクセル）を 100% 相当の論理サイズへ換算する。
    /// ウィンドウサイズは論理サイズで覚えておき、倍率変更時は
    /// 論理サイズ × 新倍率で決定的に決める。実寸同士の比率で
    /// リサイズすると、作業領域へのクランプや最大化で膨らんだ分が
    /// 残り、200% → 100% で元の大きさに戻らなくなる。
    /// </summary>
    public static (double Width, double Height) ToLogical(
        int actualWidth, int actualHeight, int percent)
    {
        var factor = Factor(percent);
        return (actualWidth / factor, actualHeight / factor);
    }

    /// <summary>
    /// 論理サイズ（100% 相当）を指定倍率の実寸へ換算する。
    /// 最小サイズ（倍率適用済み）と作業領域でクランプするが、
    /// クランプは表示上の実寸だけに掛かり、論理サイズ自体は
    /// 呼び出し側で保持されるため、倍率を戻せば元の大きさに戻る。
    /// maxWidth / maxHeight が 0 以下なら上限なし。
    /// </summary>
    public static (int Width, int Height) ToActual(
        double logicalWidth, double logicalHeight, int percent,
        int minWidth, int minHeight, int maxWidth, int maxHeight)
    {
        var factor = Factor(percent);
        return (
            Clamp((int)Math.Round(logicalWidth * factor), minWidth, maxWidth),
            Clamp((int)Math.Round(logicalHeight * factor), minHeight, maxHeight));
    }

    private static int Clamp(int value, int min, int max)
    {
        var result = Math.Max(min, value);
        return max > 0 ? Math.Min(max, result) : result;
    }

    private static int IndexOf(int percent)
    {
        var normalized = Normalize(percent);
        for (var i = 0; i < AllowedPercents.Count; i++)
        {
            if (AllowedPercents[i] == normalized)
            {
                return i;
            }
        }

        return 0;
    }
}
