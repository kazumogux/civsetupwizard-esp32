using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI.Pages;

/// <summary>S1: 注意事項と同意。</summary>
internal sealed class DisclaimerPage : WizardPage
{
    private CheckBox _agree = null!;
    private bool _accepted;

    public override string ChipKey => "chip.notice";

    public override string TitleKey => "s1.title";

    public override string DescriptionKey => "s1.desc";

    public override bool CanAdvance => _accepted;

    protected override void BuildUi(StackLayout stack)
    {
        // 先にツールの説明、後に警告と同意チェック（実機フィードバックで上下を入替）。
        // 同意チェックがスクロールなしで見えるよう余白は詰める。
        stack.AddSection(L.T("s1.about"), 6);
        stack.AddSmall(L.T("s1.note1"), 6);
        stack.AddSmall(L.T("s1.note2"), 10);

        stack.AddSeparator(10);
        stack.AddSection(L.T("s1.heading"), 8);
        stack.AddNotice(L.T("s1.notice"), 12);

        _agree = Theme.CheckBox(L.T("s1.agree"));
        _agree.Checked = _accepted;
        _agree.CheckedChanged += OnAgreeChanged;
        stack.Add(_agree, 26, 0);
    }

    private void OnAgreeChanged(object? sender, EventArgs e)
    {
        _accepted = _agree.Checked;
        RaiseStateChanged();
    }
}
