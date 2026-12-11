using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// NX2 アプリ（nx2-windows-esp32）の「ファイル / フォルダ」と同じ形の
/// パス選択行: 左にラベル、中央にパス入力欄、右に「参照…」ボタン。
/// パス欄は編集可能で、手入力・貼り付けしたパスはフォーカスが外れた
/// とき（または Enter）に対象へ反映する。欄を空にすると選択解除。
/// 反映後の検証・状態表示は呼び出し側が行う。
/// </summary>
internal static class PathPickerRow
{
    /// <summary>ラベル列の幅（全行で揃える）。</summary>
    public const int LabelWidth = 205;

    private const int BrowseWidth = 104;
    private const int Gap = 8;
    private const int RowHeight = 30;

    /// <param name="onCommit">
    /// パス欄の確定時に呼ばれる（空欄は null）。値が変わっていない場合は
    /// 呼び出し側で何もしないこと（再構築でフォーカスを奪わないため）。
    /// </param>
    public static void Add(
        StackLayout stack,
        string label,
        string? path,
        bool disabled,
        Action onBrowse,
        Action<string?> onCommit)
    {
        var rowY = stack.Y;

        var caption = Theme.Label(label, 9.5f);
        caption.Bounds = new Rectangle(0, rowY + 6, LabelWidth, 22);
        stack.AddAt(caption, caption.Bounds, 0);

        var boxX = LabelWidth + Gap;
        var boxWidth = Math.Max(160, stack.Width - boxX - Gap - BrowseWidth);
        var box = Theme.TextBox(RowHeight);
        box.Text = path ?? string.Empty;
        box.Enabled = !disabled;
        box.Bounds = new Rectangle(boxX, rowY, boxWidth, RowHeight);
        // 長いパスでも末尾（ファイル名）が見えるようにする。
        box.SelectionStart = box.Text.Length;
        box.Leave += (_, _) => onCommit(Normalize(box.Text));
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                onCommit(Normalize(box.Text));
            }
        };
        stack.AddAt(box, box.Bounds, 0);

        var browse = Theme.SecondaryButton(L.T("common.browse"));
        browse.Bounds = new Rectangle(boxX + boxWidth + Gap, rowY, BrowseWidth, RowHeight);
        browse.Enabled = !disabled;
        browse.Click += (_, _) => onBrowse();
        stack.AddAt(browse, browse.Bounds, 0);

        stack.Space(rowY + RowHeight + 6 - stack.Y);
    }

    /// <summary>前後の空白と引用符（「パスをコピー」の貼り付け）を取り除く。</summary>
    private static string? Normalize(string text)
    {
        var trimmed = text.Trim().Trim('"').Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
