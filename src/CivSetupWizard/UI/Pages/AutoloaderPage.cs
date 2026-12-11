using System.Windows.Forms;
using CivSetup.Core.Autoloader;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「7 導入」: オートローダー導入のガイド。
/// ESP32 がワイヤレスロビーに参加してセーブを入れるため、PC 側の送信処理は無い。
/// 進捗は本体画面でしか分からないので、各ステップ直下の確認チェックは自己申告。
/// チェック状態はページインスタンスに保持され、画面を離れて戻っても残る。
/// </summary>
internal sealed class AutoloaderPage : WizardPage
{
    private readonly bool[] _checks = new bool[AutoloaderStepChecks.StepCount];
    private bool _skipped;
    private PlacementRoute _builtRoute = PlacementSession.Route;

    public override string ChipKey => "chip.kaihen";

    public override string TitleKey => "s6.title";

    public override string DescriptionKey => "s6.desc";

    public override bool CanAdvance => AutoloaderStepChecks.CanAdvance(_checks, _skipped);

    public override void OnEnter()
    {
        // 配置経路が変わっていたら ESP32 案内を出し分けるため組み直す。
        if (_builtRoute != PlacementSession.Route)
        {
            ApplyLanguage();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        _builtRoute = PlacementSession.Route;
        stack.AddNotice(L.T("s6.warn"), 14);

        for (var step = 1; step <= AutoloaderStepChecks.StepCount; step++)
        {
            var body = L.T($"s6.step{step}.body");
            if (step == 5)
            {
                // Install finished 後の ESP32 の扱いは配置経路で変わる。
                body += "\r\n" + L.T(PlacementSession.IsSdRoute ? "s6.esp.sd" : "s6.esp.ftp");
            }

            stack.AddNumbered(
                step.ToString(),
                L.T($"s6.step{step}.title"),
                body,
                6);
            if (step == 6)
            {
                // Failed 画面の再試行説明はステップ6直下に置く。
                stack.AddSection(L.T("s6.race.title"), 4, indent: 36);
                stack.AddSmall(L.T("s6.race.body"), 12, indent: 36);
            }

            if (step == 3)
            {
                // ゲーム起動時点で読めるよう、遅さの説明はステップ3直下に置く。
                stack.AddSection(L.T("s6.slow.title"), 4, indent: 36);
                stack.AddSmall(L.T("s6.slow.body"), 12, indent: 36);
            }

            AddCheck(stack, step - 1, $"s6.step{step}.check");
        }

        stack.AddSeparator(14);
        stack.AddSection(L.T("s6.net.title"), 4);
        stack.AddSmall(L.T("s6.net.body"), 12);
        stack.AddSection(L.T("s6.fail.title"), 4);
        stack.AddSmall(L.T("s6.fail.body"), 12);

        stack.AddSeparator(14);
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
        var box = Theme.CheckBox(L.T(key));
        box.Checked = _checks[index];
        box.CheckedChanged += (_, _) =>
        {
            _checks[index] = box.Checked;
            RaiseStateChanged();
        };
        stack.Add(box, 26, 14);
        // 番号バッジ分だけ字下げして、ステップ本文と左端を揃える。
        box.Left += 36;
        box.Width -= 36;
    }
}
