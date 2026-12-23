using System.Drawing;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 準備するもの（コース連動）。
/// 選択中のコースで実際に必要なグループだけを表示し、不要な準備物のノイズを省く。
/// </summary>
internal sealed class PreparationPage : WizardPage
{
    private WizardCourseConfig _builtCourse = PlacementSession.Course;

    public override string ChipKey => "chip.prepare";

    public override WizardStepId StepId => WizardStepId.Preparation;

    public override string TitleKey => "s2.title";

    public override string DescriptionKey => "s2.desc";

    public override void OnEnter()
    {
        if (_builtCourse != PlacementSession.Course)
        {
            ApplyLanguage();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        _builtCourse = PlacementSession.Course;

        var note = Theme.Label(L.T("s2.courseNote"), 9f, FontStyle.Bold, Theme.Accent);
        stack.Add(note, Math.Max(20, StackLayout.Measure(note.Text, stack.Width, note.Font)), 12);

        if (!_builtCourse.SkipEsp32Flash)
        {
            stack.AddSection(L.T("s2.group1.heading"), 6);
            stack.AddBody(L.T("s2.group1.body"), 14);
        }

        stack.AddSection(L.T("s2.group2.heading"), 6);
        stack.AddBody(L.T("s2.group2.body"), 14);

        if (_builtCourse.IncludeExFat)
        {
            stack.AddSection(L.T("s2.group3.heading"), 6);
            stack.AddBody(L.T("s2.group3.body"), 14);
        }

        stack.AddSeparator(14);
        stack.AddSection(L.T("s2.version.heading"), 8);
        stack.AddBody(L.T("s2.version.body"), 12);
        stack.AddNotice(L.T("s2.warn"), 0);
    }
}
