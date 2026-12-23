using System.Windows.Forms;
using CivSetup.Core.Autoloader;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「導入」: オートローダー導入のガイド。
/// ESP32 がワイヤレスロビーに参加してセーブを入れるため、PC 側の送信処理は無い。
/// 各ステップ直下の確認チェックは必須強調枠（AddRequiredCheck）で表示し、
/// 上部の固定進行条件バーから最初の未完了ステップへ一発で移動できる。
/// </summary>
internal sealed class AutoloaderPage : WizardPage
{
    private readonly bool[] _checks = new bool[AutoloaderStepChecks.StepCount];
    private readonly int[] _stepYs = new int[AutoloaderStepChecks.StepCount];
    private bool _skipped;
    private bool _showHelp;
    private PlacementRoute _builtRoute = PlacementSession.Route;

    public override string ChipKey => "chip.kaihen";

    public override WizardStepId StepId => WizardStepId.Autoloader;

    public override string TitleKey => "s6.title";

    public override string DescriptionKey => "s6.desc";

    public override bool CanAdvance => AutoloaderStepChecks.CanAdvance(_checks, _skipped);

    protected override bool HasAdvanceRequirement => true;

    protected override string? GetAdvanceRequirementText()
    {
        if (CanAdvance)
        {
            return null;
        }

        var uncheckedSteps = Enumerable.Range(0, _checks.Length)
            .Where(i => !_checks[i])
            .Select(i => (i + 1).ToString())
            .ToArray();
        return L.F(
            "req.s6.remaining",
            string.Join(", ", uncheckedSteps),
            uncheckedSteps.Length,
            _checks.Length);
    }

    protected override int? GetAdvanceTargetY()
    {
        for (var i = 0; i < _checks.Length; i++)
        {
            if (!_checks[i])
            {
                return _stepYs[i];
            }
        }

        return null;
    }

    public override void OnEnter()
    {
        if (_builtRoute != PlacementSession.Route)
        {
            ApplyLanguage();
        }
        else
        {
            RefreshRequirementBanner();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        _builtRoute = PlacementSession.Route;
        stack.AddNotice(L.T("s6.warn"), 14);

        for (var step = 1; step <= AutoloaderStepChecks.StepCount; step++)
        {
            _stepYs[step - 1] = stack.Y;

            var body = L.T($"s6.step{step}.body");
            if (step == 5)
            {
                body += "\r\n" + L.T(PlacementSession.IsSdRoute ? "s6.esp.sd" : "s6.esp.ftp");
            }

            stack.AddNumbered(
                step.ToString(),
                L.T($"s6.step{step}.title"),
                body,
                6);
            if (step == 6)
            {
                stack.AddSection(L.T("s6.race.title"), 4, indent: 36);
                stack.AddSmall(L.T("s6.race.body"), 10, indent: 36);
            }

            if (step == 3)
            {
                stack.AddSection(L.T("s6.slow.title"), 4, indent: 36);
                stack.AddSmall(L.T("s6.slow.body"), 10, indent: 36);
            }

            AddCheck(stack, step - 1, $"s6.step{step}.check");
        }

        stack.AddSeparator(12);
        stack.AddToggleLink(
            L.T(_showHelp ? "s6.help.hide" : "s6.help.show"),
            () =>
            {
                _showHelp = !_showHelp;
                if (_showHelp)
                {
                    RequestScrollToBottom();
                }

                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: _showHelp ? 6 : 10);

        if (_showHelp)
        {
            stack.AddSection(L.T("s6.net.title"), 4, indent: 12);
            stack.AddSmall(L.T("s6.net.body"), 10, indent: 12);
            stack.AddSection(L.T("s6.fail.title"), 4, indent: 12);
            stack.AddSmall(L.T("s6.fail.body"), 10, indent: 12);
        }

        stack.AddSeparator(10);
        var skip = Theme.CheckBox(L.T("s6.skip"));
        skip.Checked = _skipped;
        skip.CheckedChanged += (_, _) =>
        {
            _skipped = skip.Checked;
            RaiseStateChanged();
        };
        stack.Add(skip, 26, 0);
    }

    private void AddCheck(StackLayout stack, int index, string key)
    {
        stack.AddRequiredCheck(
            L.T(key),
            isChecked: _checks[index],
            enabled: true,
            onChanged: isChecked =>
            {
                _checks[index] = isChecked;
                RaiseStateChanged();
            },
            out _,
            gapAfter: 12,
            indent: 36);
    }
}
