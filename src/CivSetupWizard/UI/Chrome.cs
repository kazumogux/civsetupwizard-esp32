using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI;

/// <summary>
/// 上部の横並びステップチップ（動的ステップ数に対応）。
/// 現在地を塗りで強調し、到達済みのステップはクリックして直接戻れる。
/// </summary>
internal sealed class StepChips : Control
{
    private readonly List<string> _labels = new();
    private readonly List<Rectangle> _chipRects = new();
    private int _hoverIndex = -1;

    public static int ChipMaxWidth => Theme.S(118);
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

    public int MaxReachedIndex { get; private set; }

    public bool Interactive { get; set; } = true;

    public event EventHandler<int>? StepClicked;

    public void SetLabels(IEnumerable<string> labels)
    {
        _labels.Clear();
        _labels.AddRange(labels);
        _hoverIndex = -1;
        Invalidate();
    }

    public void SetCurrent(int index, int maxReachedIndex = -1)
    {
        CurrentIndex = index;
        MaxReachedIndex = maxReachedIndex < 0 ? index : Math.Max(index, maxReachedIndex);
        Invalidate();
    }

    private bool CanClick(int index) =>
        Interactive &&
        index >= 0 &&
        index < _labels.Count &&
        index != CurrentIndex &&
        index <= MaxReachedIndex;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Background);

        _chipRects.Clear();
        var count = _labels.Count;
        if (count == 0)
        {
            return;
        }

        // ステップ数に応じてチップ幅を自然に調整（少ないときはゆったり表示）。
        var chipWidth = Math.Min(
            ChipMaxWidth, Math.Max(Theme.S(56), (Width - 24 - (count - 1) * ChipGap) / count));
        var total = count * chipWidth + (count - 1) * ChipGap;
        var x = Math.Max(0, (Width - total) / 2);
        var y = (Height - ChipHeight) / 2;

        for (var i = 0; i < count; i++)
        {
            var rect = new Rectangle(x + i * (chipWidth + ChipGap), y, chipWidth, ChipHeight);
            _chipRects.Add(rect);

            var isCurrent = i == CurrentIndex;
            var isDone = CurrentIndex >= 0 && i < CurrentIndex;
            var isReachedLater = i > CurrentIndex && i <= MaxReachedIndex;
            var isHover = i == _hoverIndex && CanClick(i);

            using var path = CardPanel.Rounded(rect, ChipHeight / 2);

            if (isCurrent)
            {
                using var fill = new SolidBrush(Theme.Accent);
                g.FillPath(fill, path);
            }
            else if (isDone || isReachedLater)
            {
                using var fill = new SolidBrush(isHover ? Color.FromArgb(0xD2, 0xE8, 0xE4) : Theme.AccentSoft);
                g.FillPath(fill, path);
                if (isHover)
                {
                    using var border = new Pen(Theme.Accent, 1f);
                    g.DrawPath(border, path);
                }
            }
            else
            {
                using var fill = new SolidBrush(Color.FromArgb(60, Theme.Card));
                g.FillPath(fill, path);
                using var border = new Pen(Theme.Border, 1f);
                g.DrawPath(border, path);
            }

            var color = isCurrent ? Color.White : (isDone || isReachedLater) ? Theme.AccentDark : Theme.Muted;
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = HitTest(e.Location);
        var nextHover = CanClick(hit) ? hit : -1;
        Cursor = nextHover >= 0 ? Cursors.Hand : Cursors.Default;
        if (nextHover != _hoverIndex)
        {
            _hoverIndex = nextHover;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Cursor = Cursors.Default;
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        var hit = HitTest(e.Location);
        if (CanClick(hit))
        {
            StepClicked?.Invoke(this, hit);
        }
    }

    private int HitTest(Point location)
    {
        for (var i = 0; i < _chipRects.Count; i++)
        {
            if (_chipRects[i].Contains(location))
            {
                return i;
            }
        }

        return -1;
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
