namespace CivSetup.Core.Autoloader;

/// <summary>
/// 「6 導入」のステップ確認チェックのゲーティング判定（純粋ロジック）。
/// 7 ステップすべてにチェックが入るか、「この工程を飛ばす」が選ばれたら次へ進める。
/// </summary>
public static class AutoloaderStepChecks
{
    public const int StepCount = 7;

    public static bool CanAdvance(IReadOnlyList<bool> checks, bool skipped)
    {
        if (skipped)
        {
            return true;
        }

        return checks.Count == StepCount && checks.All(c => c);
    }

    /// <summary>未チェックのステップ数（飛ばす場合は 0）。</summary>
    public static int RemainingCount(IReadOnlyList<bool> checks, bool skipped)
    {
        if (skipped)
        {
            return 0;
        }

        return checks.Count(c => !c);
    }
}
