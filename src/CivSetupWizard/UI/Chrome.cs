using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI;

/// <summary>上部の横並びステップチップ（1〜9）。現在地を塗りで強調する。</summary>
internal sealed class StepChips : Control
{
    private readonly List<string> _labels = new();

    public static int ChipWidth => Theme.S(94);
    public static int ChipHeight => Theme.S(30);
    public static int ChipGap => Theme.S(8);

    public StepChips()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.Background;
    }

    public int CurrentIndex { get; private set; } = -1;

    public void SetLabels(IEnumerable<string> labels)
    {
        _labels.Clear();
        _labels.AddRange(labels);
        Invalidate();
    }

    public void SetCurrent(int index)
    {
        CurrentIndex = index;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        var count = _labels.Count;
        if (count == 0)
        {
            return;
        }

        // 狭いウィンドウではチップ幅を縮めて全ステップが収まるようにする。
        var chipWidth = Math.Min(
            ChipWidth, Math.Max(Theme.S(48), (Width - 16 - (count - 1) * ChipGap) / count));
        var total = count * chipWidth + (count - 1) * ChipGap;
        var x = Math.Max(0, (Width - total) / 2);
        var y = (Height - ChipHeight) / 2;

        for (var i = 0; i < count; i++)
        {
            var rect = new Rectangle(x + i * (chipWidth + ChipGap), y, chipWidth, ChipHeight);
            var isCurrent = i == CurrentIndex;
            var isDone = CurrentIndex >= 0 && i < CurrentIndex;

            using var path = CardPanel.Rounded(rect, ChipHeight / 2);

            if (isCurrent)
            {
                using var fill = new SolidBrush(Theme.Accent);
                g.FillPath(fill, path);
            }
            else if (isDone)
            {
                using var fill = new SolidBrush(Theme.AccentSoft);
                g.FillPath(fill, path);
            }
            else
            {
                using var fill = new SolidBrush(Color.FromArgb(60, Theme.Card));
                g.FillPath(fill, path);
                using var border = new Pen(Theme.Border, 1f);
                g.DrawPath(border, path);
            }

            var color = isCurrent ? Color.White : isDone ? Theme.AccentDark : Theme.Muted;
            var text = $"{i + 1}  {_labels[i]}";
            using var font = isCurrent ? Theme.BoldScaled(8.6f) : Theme.BodyScaled(8.6f);
            TextRenderer.DrawText(
                g,
                text,
                font,
                rect,
                color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }
}

/// <summary>右上の言語切替（日本語 / English / Español / 中文 / Português / 한국어）。</summary>
internal sealed class LanguageSwitch : Control
{
    private static readonly AppLanguage[] Languages =
        { AppLanguage.Japanese, AppLanguage.English, AppLanguage.Spanish, AppLanguage.Chinese, AppLanguage.Portuguese, AppLanguage.Korean };


    public LanguageSwitch()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,
            true);
        BackColor = Theme.Background;
        Cursor = Cursors.Hand;
        Height = Theme.S(30);
        Width = Theme.S(504);
    }

    public AppLanguage Value { get; private set; } = AppLanguage.Japanese;

    public event EventHandler? ValueChanged;

    public void SetValue(AppLanguage language)
    {
        Value = language;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        var outer = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = CardPanel.Rounded(outer, Height / 2))
        {
            using var fill = new SolidBrush(Theme.Subtle);
            g.FillPath(fill, path);
            using var border = new Pen(Theme.Border, 1f);
            g.DrawPath(border, path);
        }

        var segment = Width / Languages.Length;
        for (var i = 0; i < Languages.Length; i++)
        {
            DrawSegment(
                g,
                new Rectangle(i * segment + 2, 3, segment - 4, Height - 6),
                Languages[i].DisplayName(),
                Value == Languages[i]);
        }
    }

    private void DrawSegment(Graphics g, Rectangle rect, string text, bool active)
    {
        if (active)
        {
            using var path = CardPanel.Rounded(rect, rect.Height / 2);
            using var fill = new SolidBrush(Theme.Accent);
            g.FillPath(fill, path);
        }

        using var font = active ? Theme.BoldScaled(8.8f) : Theme.BodyScaled(8.8f);
        TextRenderer.DrawText(
            g,
            text,
            font,
            rect,
            active ? Color.White : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var index = Math.Clamp(e.X / Math.Max(1, Width / Languages.Length), 0, Languages.Length - 1);
        var target = Languages[index];

        if (target == Value)
        {
            return;
        }

        Value = target;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>ページ切り替え時のちらつきを抑えるためのダブルバッファ Panel。</summary>
internal sealed class BufferedPanel : Panel
{
    public BufferedPanel()
    {
        DoubleBuffered = true;
    }
}
