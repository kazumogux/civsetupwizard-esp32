using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CivSetupWizard.UI;

/// <summary>角丸のカード。子コントロールは内側に置く前提。</summary>
internal sealed class CardPanel : Control
{
    public CardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.Background;
    }

    public int Radius { get; set; } = UiLayout.CardRadius;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Rounded(rect, Radius);
        using var fill = new SolidBrush(Theme.Card);
        g.FillPath(fill, path);
        using var pen = new Pen(Theme.Border, 1f);
        g.DrawPath(pen, path);
    }

    public static GraphicsPath Rounded(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = radius * 2;
        if (d <= 0 || rect.Width < d || rect.Height < d)
        {
            path.AddRectangle(rect);
            return path;
        }

        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
