using System.Drawing;
using System.Windows.Forms;

namespace CivSetupWizard.UI;

/// <summary>
/// 画面寸法の基準値。プレビューや微調整のときはここだけ見ればよい。
/// </summary>
internal static class UiLayout
{
    public const int WindowWidth = 1000;
    public const int WindowHeight = 700;

    public const int TopBarHeight = 64;
    public const int ChipsHeight = 54;
    public const int FooterHeight = 84;

    /// <summary>中央寄せする単一カラムの幅。</summary>
    public const int ContentWidth = 720;
    public const int CardRadius = 14;
    public const int CardPadding = 32;

    public const int ContentTop = TopBarHeight + ChipsHeight;

    public static int CardLeft => (WindowWidth - ContentWidth) / 2;

    public static int CardHeight => WindowHeight - ContentTop - FooterHeight;

    /// <summary>カード内側の幅（左右パディングを引いたもの）。</summary>
    public const int InnerWidth = ContentWidth - CardPadding * 2;

    /// <summary>
    /// 縦スクロールバーが出ても横スクロールバーが出ないようにするための余白。
    /// </summary>
    public const int ScrollGutter = 18;

    public const int StackWidth = InnerWidth - ScrollGutter;

    // フッタ
    public const int FooterButtonTop = WindowHeight - FooterHeight + 22;
    public const int BackWidth = 110;
    public const int NextWidth = 150;
    public const int ButtonHeight = 40;
    public const int Margin = 40;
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
    public static readonly Color Border = Color.FromArgb(0xE4, 0xDE, 0xD2);
    public static readonly Color Subtle = Color.FromArgb(0xF1, 0xED, 0xE4);

    private const string Family = "Yu Gothic UI";

    /// <summary>pt 指定を px に直す（DPI 非依存のアプリなので常に 96dpi 基準）。</summary>
    public static float Px(float points) => points * 96f / 72f;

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
