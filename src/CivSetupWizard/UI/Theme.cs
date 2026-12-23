using System.Drawing;
using System.Windows.Forms;

namespace CivSetupWizard.UI;

/// <summary>
/// 画面寸法の基準値。プレビューや微調整のときはここだけ見ればよい。
/// </summary>
internal static class UiLayout
{
    // 基準値は 100% のときの寸法。表示倍率（Theme.ScalePercent）で拡大する。
    // 100% では従来とまったく同じ値になる。
    public static int WindowWidth => Theme.S(1000);

    // 起動直後の「1 注意事項」がスクロールなしで下まで（同意＋Express
    // ショートカットの両チェックまで）見える高さ。700 では本文が数十 px
    // あふれてスクロールバーが出ていた。小さい画面では MainForm が
    // 作業領域にクランプするので、はみ出すことはない。
    public static int WindowHeight => Theme.S(770);

    public static int TopBarHeight => Theme.S(64);
    public static int ChipsHeight => Theme.S(54);
    public static int FooterHeight => Theme.S(84);

    /// <summary>中央寄せする単一カラムの幅。</summary>
    public static int ContentWidth => Theme.S(720);
    public static int CardRadius => Theme.S(14);
    public static int CardPadding => Theme.S(32);

    public static int ContentTop => TopBarHeight + ChipsHeight;

    public static int CardLeft => (WindowWidth - ContentWidth) / 2;

    public static int CardHeight => WindowHeight - ContentTop - FooterHeight;

    /// <summary>カード内側の幅（左右パディングを引いたもの）。</summary>
    public static int InnerWidth => ContentWidth - CardPadding * 2;

    /// <summary>
    /// 縦スクロールバーが出ても横スクロールバーが出ないようにするための余白。
    /// </summary>
    public static int ScrollGutter => Theme.S(18);

    public static int StackWidth => InnerWidth - ScrollGutter;

    // フッタ
    public static int BackWidth => Theme.S(110);
    public static int NextWidth => Theme.S(150);
    public static int ButtonHeight => Theme.S(40);
    public static int Margin => Theme.S(40);
}

/// <summary>配色とフォント。ウォームな紙色 + 深いティール + 墨色。</summary>
internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(0xF7, 0xF4, 0xEF);
    public static readonly Color Card = Color.FromArgb(0xFF, 0xFD, 0xF9);
    public static readonly Color TopBar = Color.FromArgb(0xFF, 0xFD, 0xF9);
    public static readonly Color Ink = Color.FromArgb(0x1F, 0x23, 0x28);
    public static readonly Color Muted = Color.FromArgb(0x6E, 0x6A, 0x63);
    public static readonly Color Accent = Color.FromArgb(0x0F, 0x76, 0x6E);
    public static readonly Color AccentDark = Color.FromArgb(0x0B, 0x5D, 0x57);
    public static readonly Color AccentSoft = Color.FromArgb(0xE6, 0xF2, 0xF0);
    public static readonly Color Danger = Color.FromArgb(0xB4, 0x34, 0x2A);
    public static readonly Color DangerSoft = Color.FromArgb(0xFB, 0xED, 0xEA);
    public static readonly Color WarnBorder = Color.FromArgb(0xC9, 0x6A, 0x1B);
    public static readonly Color WarnSoft = Color.FromArgb(0xFD, 0xF3, 0xE7);
    public static readonly Color WarnText = Color.FromArgb(0x8A, 0x42, 0x09);
    public static readonly Color Border = Color.FromArgb(0xE4, 0xDE, 0xD2);
    public static readonly Color Subtle = Color.FromArgb(0xF1, 0xED, 0xE4);

    private const string Family = "Yu Gothic UI";

    /// <summary>
    /// 表示倍率（100 / 125 / 150 / 200%）。本文（WizardPage.Body）は
    /// 100% の論理座標・論理フォントで組み立ててから ScaleBodyControl で
    /// 一括拡大するため、Px（本文用フォント）は倍率を含まない。外枠
    /// （タイトルバー・チップ・フッタ・ページ見出し）は S() / PxScaled()
    /// で直接拡大する。
    /// </summary>
    public static int ScalePercent { get; set; } = CivSetup.Core.UiScale.DefaultPercent;

    public static float ScaleFactor =>
        (float)CivSetup.Core.UiScale.Factor(ScalePercent);

    /// <summary>論理 px を表示倍率で拡大した px。</summary>
    public static int S(int value) =>
        (int)Math.Round(value * ScaleFactor, MidpointRounding.AwayFromZero);

    /// <summary>pt 指定を px に直す（DPI 非依存のアプリなので常に 96dpi 基準）。</summary>
    public static float Px(float points) => points * 96f / 72f;

    /// <summary>外枠用: pt 指定を表示倍率込みで px に直す。</summary>
    public static float PxScaled(float points) => Px(points) * ScaleFactor;

    public static Font BodyScaled(float size = 9.8f) =>
        new(Family, PxScaled(size), FontStyle.Regular, GraphicsUnit.Pixel);

    public static Font BoldScaled(float size = 9.8f) =>
        new(Family, PxScaled(size), FontStyle.Bold, GraphicsUnit.Pixel);

    /// <summary>
    /// 論理座標で組み立てた本文コントロールを表示倍率で一括拡大する。
    /// Control.Scale は位置・寸法（子コントロール含む）しか拡大せず、
    /// フォントは拡大しない。そのため寸法だけ倍率ぶん大きくなり、文字は
    /// 100% のまま相対的に小さく見え、段落下に大きな空白ができていた
    /// （200% で顕著）。ここでツリー全体のフォントと、寸法ではない
    /// ComboBox.ItemHeight も同じ倍率で拡大する。
    /// 高さ測定は論理座標のまま（論理幅＋論理フォント）で済んでいるので、
    /// 拡大後の実寸は測定値×倍率と一致し、折り返し・余白は崩れない。
    /// 100% では何もしない（従来と同一）。
    /// </summary>
    public static void ScaleBodyControl(Control control)
    {
        var factor = ScaleFactor;
        if (Math.Abs(factor - 1f) <= 0.001f)
        {
            return;
        }

        control.Scale(new SizeF(factor, factor));
        ScaleFontsRecursive(control, factor);
    }

    private static void ScaleFontsRecursive(Control control, float factor)
    {
        var font = control.Font;
        control.Font = new Font(font.FontFamily, font.Size * factor, font.Style, font.Unit);
        if (control is ComboBox combo)
        {
            combo.ItemHeight = Math.Max(1, (int)Math.Round(combo.ItemHeight * factor));
        }

        foreach (Control child in control.Controls)
        {
            ScaleFontsRecursive(child, factor);
        }
    }

    public static Font Body(float size = 9.8f) => new(Family, Px(size), FontStyle.Regular, GraphicsUnit.Pixel);

    public static Font Bold(float size = 9.8f) => new(Family, Px(size), FontStyle.Bold, GraphicsUnit.Pixel);

    public static Font PageTitle() => new(Family, Px(21f), FontStyle.Bold, GraphicsUnit.Pixel);

    public static Font SectionTitle() => new(Family, Px(12f), FontStyle.Bold, GraphicsUnit.Pixel);

    public static Label Label(string text, float size = 9.8f, FontStyle style = FontStyle.Regular, Color? color = null)
        => new()
        {
            Text = text,
            AutoSize = false,
            Font = new Font(Family, Px(size), style, GraphicsUnit.Pixel),
            ForeColor = color ?? Ink,
            BackColor = Color.Transparent,
            UseCompatibleTextRendering = false,
            UseMnemonic = false,
        };

    public static Button PrimaryButton(string text) => new()
    {
        Text = text,
        Height = UiLayout.ButtonHeight,
        FlatStyle = FlatStyle.Flat,
        BackColor = Accent,
        ForeColor = Color.White,
        Font = Bold(10f),
        Cursor = Cursors.Hand,
        FlatAppearance = { BorderSize = 0 },
        UseVisualStyleBackColor = false,
    };

    public static Button SecondaryButton(string text) => new()
    {
        Text = text,
        Height = 32,
        FlatStyle = FlatStyle.Flat,
        BackColor = Card,
        ForeColor = Ink,
        Font = Body(9.8f),
        Cursor = Cursors.Hand,
        FlatAppearance = { BorderSize = 1, BorderColor = Border },
        UseVisualStyleBackColor = false,
    };

    public static LinkLabel Link(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Body(9.2f),
        LinkColor = AccentDark,
        ActiveLinkColor = Accent,
        VisitedLinkColor = AccentDark,
        LinkBehavior = LinkBehavior.AlwaysUnderline,
        BackColor = Color.Transparent,
        Cursor = Cursors.Hand,
    };

    public static TextBox TextBox(int height = 28, bool readOnly = false, bool multiline = false) => new()
    {
        Font = Body(9.8f),
        BorderStyle = BorderStyle.FixedSingle,
        ReadOnly = readOnly,
        Multiline = multiline,
        BackColor = readOnly ? Subtle : Card,
        ForeColor = Ink,
        Height = height,
    };

    public static CheckBox CheckBox(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Body(9.8f),
        ForeColor = Ink,
        BackColor = Color.Transparent,
        Cursor = Cursors.Hand,
    };

    public static RadioButton RadioButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = Body(9.8f),
        ForeColor = Ink,
        BackColor = Color.Transparent,
        Cursor = Cursors.Hand,
    };

    public static ComboBox Combo() => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Font = Body(9.5f),
    };

    public static ProgressBar Progress() => new()
    {
        Height = 16,
        Style = ProgressBarStyle.Continuous,
    };

    public static readonly Color LogBackground = Color.FromArgb(0xFA, 0xF6, 0xEE);
}
