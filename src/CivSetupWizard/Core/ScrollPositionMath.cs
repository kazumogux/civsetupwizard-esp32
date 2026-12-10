namespace CivSetup.Core;

/// <summary>スクロール位置のクランプ計算（純粋ロジック）。</summary>
public static class ScrollPositionMath
{
    /// <summary>コンテンツ高さと表示高さから、スクロール量を有効範囲に収める。</summary>
    public static int Clamp(int scrollY, int contentHeight, int viewportHeight)
    {
        var max = Math.Max(0, contentHeight - Math.Max(0, viewportHeight));
        return Math.Clamp(scrollY, 0, max);
    }

    /// <summary>一番下までスクロールする量。</summary>
    public static int Bottom(int contentHeight, int viewportHeight) =>
        Math.Max(0, contentHeight - Math.Max(0, viewportHeight));
}
