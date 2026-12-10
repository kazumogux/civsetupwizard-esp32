using CivSetup.Core.Localization;

namespace CivSetupWizard.UI.Pages;

/// <summary>S2: 準備するもの（用途別グループ）。</summary>
internal sealed class PreparationPage : WizardPage
{
    public override string ChipKey => "chip.prepare";

    public override string TitleKey => "s2.title";

    public override string DescriptionKey => "s2.desc";

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddSection(L.T("s2.group1.heading"), 6);
        stack.AddBody(L.T("s2.group1.body"), 14);
        stack.AddSection(L.T("s2.group2.heading"), 6);
        stack.AddBody(L.T("s2.group2.body"), 14);
        stack.AddSection(L.T("s2.group3.heading"), 6);
        stack.AddBody(L.T("s2.group3.body"), 14);

        stack.AddSeparator(14);
        stack.AddSection(L.T("s2.version.heading"), 8);
        stack.AddBody(L.T("s2.version.body"), 12);
        stack.AddNotice(L.T("s2.warn"), 0);
    }
}
