namespace CivSetup.Core.Placement;

/// <summary>ウィザード入口（Step 1）で選ぶ実行コース。</summary>
public enum WizardMode
{
    /// <summary>通常セットアップ（kaiHEN 導入〜任意の exFAT 有効化）。</summary>
    FullSetup = 0,

    /// <summary>導入済み・exFAT 有効化済み本体向けの microSD Express 再配置のみ。</summary>
    ExpressOnly = 1,
}

/// <summary>ウィザード内の論理ステップ識別子。</summary>
public enum WizardStepId
{
    Disclaimer,
    Preparation,
    Firmware,
    ConsoleSettings,
    SdPreparation,
    ExFatFiles,
    Autoloader,
    Apps,
    ExFat,
    Express,
    Finish,
}

/// <summary>Step 1 で確定するコース設定。</summary>
public sealed record WizardCourseConfig(
    WizardMode Mode,
    bool SkipEsp32Flash,
    bool IncludeExFat,
    PlacementRoute Route)
{
    public static WizardCourseConfig Default(PlacementRoute route = PlacementRoutes.Default) =>
        new(WizardMode.FullSetup, SkipEsp32Flash: false, IncludeExFat: true, Route: route);
}

/// <summary>
/// コース設定に応じて「必要なステップだけ」を動的に並べる純粋ロジック。
/// 空の通過専用ページを出さず、上部チップの番号・進捗を常に整合させる。
/// </summary>
public static class WizardFlowPlanner
{
    public static IReadOnlyList<WizardStepId> Plan(WizardCourseConfig config)
    {
        if (config.Mode == WizardMode.ExpressOnly)
        {
            return new[]
            {
                WizardStepId.Disclaimer,
                WizardStepId.Express,
                WizardStepId.Finish,
            };
        }

        var steps = new List<WizardStepId>
        {
            WizardStepId.Disclaimer,
            WizardStepId.Preparation,
        };

        if (!config.SkipEsp32Flash)
        {
            steps.Add(WizardStepId.Firmware);
        }

        steps.Add(WizardStepId.ConsoleSettings);
        steps.Add(WizardStepId.SdPreparation);

        // exFAT ファイル事前配置は「exFAT有効化 + SDカード経由」のときだけ出す。
        if (config.IncludeExFat && config.Route == PlacementRoute.SdCard)
        {
            steps.Add(WizardStepId.ExFatFiles);
        }

        steps.Add(WizardStepId.Autoloader);

        // アプリ送信ページは FTP 経由のときだけ出す（SD 経由は SD準備で配置済み）。
        if (config.Route == PlacementRoute.Ftp)
        {
            steps.Add(WizardStepId.Apps);
        }

        // exFAT 本体適用・Express 再配置は exFAT 有効化を選んだときだけ出す。
        if (config.IncludeExFat)
        {
            steps.Add(WizardStepId.ExFat);
            steps.Add(WizardStepId.Express);
        }

        steps.Add(WizardStepId.Finish);
        return steps;
    }
}
