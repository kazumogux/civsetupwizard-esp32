using System.Windows.Forms;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI.Pages;

/// <summary>S1: 注意事項と同意。</summary>
internal sealed class DisclaimerPage : WizardPage
{
    private CheckBox _agree = null!;
    private CheckBox _expressOnlyCheck = null!;
    private bool _accepted;
    private bool _expressOnly;

    /// <summary>導入済みで「10 Express」の再配置だけ行うショートカットが有効か。</summary>
    public bool ExpressOnly => _accepted && _expressOnly;

    public override string ChipKey => "chip.notice";

    public override string TitleKey => "s1.title";

    public override string DescriptionKey => "s1.desc";

    public override bool CanAdvance => _accepted;

    // 最後のチェックボックスの下に大きな空白を残さない。
    protected override int BottomPadding => 8;

    protected override bool FitCardToContent => true;

    // ショートカット選択時は「次へ」で途中を飛ばして「10 Express」へ直接進む。
    public override Type? NextPageType => ExpressOnly ? typeof(ExpressPage) : null;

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
        stack.Add(_agree, 26, 6);

        // 自己責任チェックが入るまで押せない（同意なしに飛ばせないように）。
        _expressOnlyCheck = Theme.CheckBox(L.T("s1.expressOnly"));
        _expressOnlyCheck.Checked = ExpressOnly;
        _expressOnlyCheck.Enabled = _accepted;
        _expressOnlyCheck.CheckedChanged += OnExpressOnlyChanged;
        stack.Add(_expressOnlyCheck, 26, 0);
    }

    private void OnAgreeChanged(object? sender, EventArgs e)
    {
        _accepted = _agree.Checked;
        if (!_accepted)
        {
            // 同意を外したらショートカットも解除して押せなくする。
            _expressOnly = false;
            _expressOnlyCheck.Checked = false;
        }

        _expressOnlyCheck.Enabled = _accepted;
        RaiseStateChanged();
    }

    private void OnExpressOnlyChanged(object? sender, EventArgs e)
    {
        _expressOnly = _accepted && _expressOnlyCheck.Checked;
        RaiseStateChanged();
    }
}
