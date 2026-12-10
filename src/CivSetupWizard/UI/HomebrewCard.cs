using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CivSetupWizard.UI;

/// <summary>
/// 一覧の 1 件分の枠。角丸の淡い面に、名前・カテゴリ・配布元・状態・ボタンを置く。
/// 座標は AppsPage のカード寸法（312 x 118）を前提にしている。
/// </summary>
internal sealed class HomebrewCard : Control
{
    public HomebrewCard()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = CardPanel.Rounded(rect, 10);
        using var fill = new SolidBrush(Theme.Subtle);
        g.FillPath(fill, path);
        using var pen = new Pen(Theme.Border, 1f);
        g.DrawPath(pen, path);
    }
}
