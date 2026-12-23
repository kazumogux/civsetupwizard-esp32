using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI.Pages;

/// <summary>「11 完了」: 完了と以後の起動方法（文言キーは従来どおり s7.*）。</summary>
internal sealed class FinishPage : WizardPage
{
    public override string ChipKey => "chip.done";

    public override WizardStepId StepId => WizardStepId.Finish;

    public override string TitleKey => "s7.title";

    public override string DescriptionKey => "s7.desc";

    public override string NextKey => "nav.close";

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddSection(L.T("s7.heading"), 8);
        stack.AddBody(L.T("s7.body"), 14);

        stack.AddNumbered("1", L.T("s7.step1.title"), L.T("s7.step1.body"), 14);
        stack.AddNumbered("2", L.T("s7.step2.title"), L.T("s7.step2.body"), 14);
        stack.AddNumbered("3", L.T("s7.step3.title"), L.T("s7.step3.body"), 14);
        stack.AddNumbered("4", L.T("s7.step4.title"), L.T("s7.step4.body"), 16);

        stack.AddNotice(L.T("s7.expressNotice"), 12);
        stack.AddNotice(L.T("s7.notice"), 12);
        stack.AddSmall(L.T("s7.civSlow"), 8);
        stack.AddSmall(L.T("s7.muted"), 0);
    }
}
