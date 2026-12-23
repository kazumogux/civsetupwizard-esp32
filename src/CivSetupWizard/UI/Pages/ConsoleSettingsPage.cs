using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI.Pages;

/// <summary>S4: 本体設定（90DNS・自動更新・エラー送信）。</summary>
internal sealed class ConsoleSettingsPage : WizardPage
{
    public override string ChipKey => "chip.console";

    public override WizardStepId StepId => WizardStepId.ConsoleSettings;

    public override string TitleKey => "s4.title";

    public override string DescriptionKey => "s4.desc";

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddNumbered("1", L.T("s4.step1.title"), L.T("s4.step1.body"), 14);
        stack.AddNumbered("2", L.T("s4.step2.title"), L.T("s4.step2.body"), 14);
        stack.AddNumbered("3", L.T("s4.step3.title"), L.T("s4.step3.body"), 16);

        stack.AddSeparator(14);
        stack.AddSection(L.T("s4.dns.heading"), 10);

        AddDnsRow(stack, "s4.dns.primary", NetworkDefaults.PrimaryDns);
        AddDnsRow(stack, "s4.dns.secondary", NetworkDefaults.SecondaryDns);

        stack.AddSmall(L.T("s4.note"), 14);

        stack.AddSeparator(14);
        stack.AddSection(L.T("s4.nhole.title"), 4);
        stack.AddSmall(L.T("s4.nhole.body"), 0);
    }

    private void AddDnsRow(StackLayout stack, string captionKey, string value)
    {
        var y = stack.Y;

        var caption = Theme.Label(L.T(captionKey), 9.2f, FontStyle.Bold);
        caption.Bounds = new Rectangle(0, y + 7, 112, 22);
        stack.AddAt(caption, caption.Bounds, 0);

        var box = Theme.TextBox(readOnly: true);
        box.Text = value;
        box.Bounds = new Rectangle(116, y, 232, 28);
        stack.AddAt(box, box.Bounds, 0);

        var copy = Theme.SecondaryButton(L.T("s4.copy"));
        copy.Bounds = new Rectangle(356, y + 1, 88, 28);
        copy.Click += (_, _) => CopyToClipboard(box.Text);
        stack.AddAt(copy, copy.Bounds, 0);

        stack.Space(y + 40 - stack.Y);
    }

    private static void CopyToClipboard(string value)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                Clipboard.SetText(value.Trim());
            }
        }
        catch (Exception)
        {
            // クリップボードが使用中の場合など。値は画面に出ているので手入力できる。
        }
    }
}
