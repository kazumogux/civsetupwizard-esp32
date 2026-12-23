using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI;

/// <summary>
/// 固定幅で折り返すテキストを縦に積むための簡易レイアウト。
/// 幅はカード内側（UiLayout.StackWidth）で決め打ちできる。
/// </summary>
internal sealed class StackLayout
{
    private readonly Control _host;
    private readonly int _left;
    private readonly int _width;

    public StackLayout(Control host, int left, int width, int top = 0)
    {
        _host = host;
        _left = left;
        _width = width;
        Y = top;
    }

    public int Y { get; private set; }

    public int Width => _width;

    public int Left => _left;

    /// <summary>小見出し（12pt 太字）。</summary>
    public Label AddSection(string text, int gapAfter = 8, int indent = 0)
    {
        var label = Theme.Label(text, 12f, FontStyle.Bold, Theme.Ink);
        Place(label, gapAfter, indent);
        return label;
    }

    /// <summary>本文（9.8pt）。</summary>
    public Label AddBody(string text, int gapAfter = 8)
    {
        var label = Theme.Label(text, 9.8f, FontStyle.Regular, Theme.Ink);
        Place(label, gapAfter);
        return label;
    }

    /// <summary>補足（8.6pt・控えめ）。</summary>
    public Label AddSmall(string text, int gapAfter = 6, int indent = 0)
    {
        var label = Theme.Label(text, 8.6f, FontStyle.Regular, Theme.Muted);
        Place(label, gapAfter, indent);
        return label;
    }

    /// <summary>
    /// 補足文（8.6pt）の中で linkText の部分だけをクリック可能なリンクにする。
    /// クリックで既定ブラウザが url を開く。linkText が見つからなければ通常文として表示。
    /// </summary>
    public LinkLabel AddLinkedSmall(string text, string linkText, string url, int gapAfter = 6)
    {
        var label = new LinkLabel
        {
            Text = text,
            AutoSize = false,
            Font = Theme.Body(8.6f),
            ForeColor = Theme.Muted,
            LinkColor = Theme.AccentDark,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.AccentDark,
            LinkBehavior = LinkBehavior.AlwaysUnderline,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
        };
        var index = text.IndexOf(linkText, StringComparison.Ordinal);
        label.LinkArea = index >= 0
            ? new LinkArea(index, linkText.Length)
            : new LinkArea(0, 0);
        label.LinkClicked += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true,
                });
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // ブラウザを開けなくてもウィザードは止めない。
            }
        };
        var height = Measure(text, _width, label.Font);
        label.Bounds = new Rectangle(_left, Y, _width, height);
        _host.Controls.Add(label);
        Y += height + gapAfter;
        return label;
    }

    public Label AddDanger(string text, int gapAfter = 8)
    {
        var label = Theme.Label(text, 9.8f, FontStyle.Bold, Theme.Danger);
        Place(label, gapAfter);
        return label;
    }

    /// <summary>朱色の注意ボックス。</summary>
    public Panel AddNotice(string text, int gapAfter = 12)
    {
        var label = Theme.Label(text, 9.2f, FontStyle.Regular, Theme.Ink);
        // フォールバックフォント（韓国語等）では実描画が測定よりわずかに
        // 高くなることがあるため、ラベルとボックスに数 px の余裕を持たせる
        // （最終行がボックス下端で切れないように）。
        var measured = Measure(text, _width - 32, label.Font) + 6;
        var box = new Panel
        {
            Bounds = new Rectangle(_left, Y, _width, measured + 26),
            BackColor = Theme.DangerSoft,
            Padding = new Padding(16, 12, 16, 12),
        };

        var bar = new Panel
        {
            Bounds = new Rectangle(0, 0, 3, box.Height),
            BackColor = Theme.Danger,
        };

        label.Bounds = new Rectangle(16, 13, _width - 32, measured);

        box.Controls.Add(bar);
        box.Controls.Add(label);
        _host.Controls.Add(box);
        Y = box.Bottom + gapAfter;
        return box;
    }

    /// <summary>
    /// 目立つ確認ボックス（アクセント色）: 太字チェックボックス＋補足文。
    /// 進むために必須の確認が、通常のチェックボックス並びに埋もれて
    /// 見逃されるのを防ぐ。返した CheckBox に呼び出し側で状態と
    /// ハンドラを設定する。
    /// </summary>
    public Panel AddCheckNotice(string checkText, string noteText, out CheckBox checkBox, int gapAfter = 12)
    {
        var note = Theme.Label(noteText, 8.9f, FontStyle.Regular, Theme.Ink);
        var noteHeight = Measure(noteText, _width - 32, note.Font) + 4;
        var box = new Panel
        {
            Bounds = new Rectangle(_left, Y, _width, 12 + 26 + noteHeight + 10),
            BackColor = Theme.AccentSoft,
        };

        var bar = new Panel
        {
            Bounds = new Rectangle(0, 0, 3, box.Height),
            BackColor = Theme.Accent,
        };

        checkBox = Theme.CheckBox(checkText);
        checkBox.Font = Theme.Bold(10.2f);
        checkBox.Location = new Point(16, 10);
        note.Bounds = new Rectangle(16, 40, _width - 32, noteHeight);

        box.Controls.Add(bar);
        box.Controls.Add(checkBox);
        box.Controls.Add(note);
        _host.Controls.Add(box);
        Y = box.Bottom + gapAfter;
        return box;
    }

    /// <summary>
    /// 次へ進むために必須のチェックボックスを強調枠で配置する。
    /// 未チェック時は温かみのあるアンバー枠＋[必須]表示、チェック済みは淡い緑枠＋✓に変化させ、
    /// 任意チェックと視覚的に明確に区別する。
    /// </summary>
    public Panel AddRequiredCheck(
        string checkText,
        bool isChecked,
        bool enabled,
        Action<bool> onChanged,
        out CheckBox checkBox,
        int gapAfter = 8,
        int indent = 0,
        string? noteText = null)
    {
        var boxWidth = _width - indent;
        var prefix = isChecked ? "✓ " : L.T("req.badge") + " ";
        var displayText = prefix + checkText;

        var check = new CheckBox
        {
            Text = displayText,
            Checked = isChecked,
            Enabled = enabled,
            AutoSize = false,
            Font = Theme.Bold(9.5f),
            ForeColor = isChecked ? Theme.AccentDark : Theme.WarnText,
            BackColor = isChecked ? Theme.AccentSoft : Theme.WarnSoft,
            Cursor = enabled ? Cursors.Hand : Cursors.Default,
        };
        var checkHeight = Math.Max(22, Measure(displayText, boxWidth - 44, check.Font) + 2);

        Label? note = null;
        var noteHeight = 0;
        if (!string.IsNullOrWhiteSpace(noteText))
        {
            note = Theme.Label(noteText, 8.4f, FontStyle.Regular, Theme.Muted);
            note.BackColor = isChecked ? Theme.AccentSoft : Theme.WarnSoft;
            noteHeight = Measure(noteText, boxWidth - 28, note.Font);
        }

        var boxHeight = 8 + checkHeight + (noteHeight > 0 ? 4 + noteHeight : 0) + 8;
        var box = new Panel
        {
            Bounds = new Rectangle(_left + indent, Y, boxWidth, boxHeight),
            BackColor = isChecked ? Theme.AccentSoft : Theme.WarnSoft,
        };

        var bar = new Panel
        {
            Bounds = new Rectangle(0, 0, 3, boxHeight),
            BackColor = isChecked ? Theme.Accent : Theme.WarnBorder,
        };

        check.Bounds = new Rectangle(12, 8, boxWidth - 20, checkHeight);
        check.CheckedChanged += (_, _) =>
        {
            var nowChecked = check.Checked;
            var bg = nowChecked ? Theme.AccentSoft : Theme.WarnSoft;
            box.BackColor = bg;
            bar.BackColor = nowChecked ? Theme.Accent : Theme.WarnBorder;
            check.BackColor = bg;
            check.ForeColor = nowChecked ? Theme.AccentDark : Theme.WarnText;
            check.Text = (nowChecked ? "✓ " : L.T("req.badge") + " ") + checkText;
            if (note is not null)
            {
                note.BackColor = bg;
            }

            onChanged(nowChecked);
        };

        box.Controls.Add(bar);
        box.Controls.Add(check);
        if (note is not null)
        {
            note.Bounds = new Rectangle(14, 8 + checkHeight + 4, boxWidth - 24, noteHeight);
            box.Controls.Add(note);
        }

        _host.Controls.Add(box);
        Y = box.Bottom + gapAfter;
        checkBox = check;
        return box;
    }

    public T Add<T>(T control, int height, int gapAfter = 8) where T : Control
    {
        control.Bounds = new Rectangle(_left, Y, _width, height);
        _host.Controls.Add(control);
        Y += height + gapAfter;
        return control;
    }

    public T AddAt<T>(T control, Rectangle bounds, int gapAfter = 0) where T : Control
    {
        control.Bounds = bounds;
        _host.Controls.Add(control);
        Y = Math.Max(Y, bounds.Bottom) + gapAfter;
        return control;
    }

    /// <summary>番号バッジ + 太字見出し + 補足の 1 項目。</summary>
    public void AddNumbered(string number, string title, string? detail, int gapAfter = 12)
    {
        var top = Y;
        const int badge = 24;

        var badgeLabel = Theme.Label(number, 9.5f, FontStyle.Bold, Theme.Accent);
        badgeLabel.TextAlign = ContentAlignment.MiddleCenter;
        badgeLabel.Bounds = new Rectangle(_left, top, badge, badge);
        _host.Controls.Add(badgeLabel);

        var titleWidth = _width - badge - 12;
        var titleLabel = Theme.Label(title, 10f, FontStyle.Bold, Theme.Ink);
        var titleHeight = Measure(title, titleWidth, titleLabel.Font);
        titleLabel.Bounds = new Rectangle(_left + badge + 12, top, titleWidth, titleHeight);
        _host.Controls.Add(titleLabel);

        var y = Math.Max(top + badge, titleLabel.Bounds.Bottom);

        if (!string.IsNullOrEmpty(detail))
        {
            var detailLabel = Theme.Label(detail, 8.8f, FontStyle.Regular, Theme.Muted);
            var detailHeight = Measure(detail, titleWidth, detailLabel.Font);
            detailLabel.Bounds = new Rectangle(_left + badge + 12, y + 2, titleWidth, detailHeight);
            _host.Controls.Add(detailLabel);
            y = detailLabel.Bounds.Bottom;
        }

        Y = y + gapAfter;
    }

    public void AddSeparator(int gapAfter = 12)
    {
        var line = new SeparatorLine { Bounds = new Rectangle(_left, Y, _width, 1) };
        _host.Controls.Add(line);
        Y += 1 + gapAfter;
    }

    /// <summary>折りたたみ見出しリンク（▸ / ▾）。クリックで開閉するセクション用。</summary>
    public LinkLabel AddToggleLink(string text, Action onToggle, int gapAfter = 6, int indent = 0)
    {
        var link = Theme.Link(text);
        link.Font = Theme.Bold(9.2f);
        link.LinkBehavior = LinkBehavior.HoverUnderline;
        link.AutoSize = false;
        var width = _width - indent;
        var height = Math.Max(22, Measure(text, width, link.Font));
        link.Bounds = new Rectangle(_left + indent, Y, width, height);
        link.LinkClicked += (_, _) => onToggle();
        _host.Controls.Add(link);
        Y += height + gapAfter;
        return link;
    }

    public void Space(int pixels) => Y += Math.Max(0, pixels);

    private void Place(Label label, int gapAfter, int indent = 0)
    {
        var height = Measure(label.Text, _width - indent, label.Font);
        label.Bounds = new Rectangle(_left + indent, Y, _width - indent, height);
        _host.Controls.Add(label);
        Y += height + gapAfter;
    }

    /// <summary>
    /// 指定幅で折り返したときの高さを、実際に表示するフォントで実測する
    /// （明示改行も 1 行ずつ数える）。フォントを省略して本文サイズで測ると、
    /// 補足（8.6pt）等の小さい文字で「行数が多い・行高が高い」と誤判定し、
    /// 段落の下に大きな空白ができてしまう（125% で目立った）。
    /// 幅とフォントは同じ座標系で渡すこと（論理座標なら論理幅+論理フォント、
    /// 実寸なら実幅+拡大済みフォント）。
    /// </summary>
    public static int Measure(string? text, int width, Font font)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var total = 0;
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            var size = TextRenderer.MeasureText(
                line.Length == 0 ? " " : line,
                font,
                new Size(Math.Max(width, 40), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            total += size.Height;
        }

        return total + 2;
    }
}

internal sealed class SeparatorLine : Control
{
    public SeparatorLine()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Theme.Border;
    }

    protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Theme.Border);
}
