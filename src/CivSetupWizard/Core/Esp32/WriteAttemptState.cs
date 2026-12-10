namespace CivSetup.Core.Esp32;

/// <summary>書き込み開始に不足している項目。</summary>
public enum WriteMissingItem
{
    /// <summary>COM ポートが選ばれていない（検出ゼロ）。</summary>
    Port,

    /// <summary>チップ確認が済んでいない（ESP32-S3 と確認できていない）。</summary>
    Chip,

    /// <summary>公式パッケージが未選択。</summary>
    Package,

    /// <summary>公式パッケージを選択したが検証 NG。</summary>
    PackageInvalid,

    /// <summary>prod.keys が未選択。</summary>
    Keys,

    /// <summary>prod.keys を選択したが必要な鍵の不足などで検証 NG。</summary>
    KeysInvalid,
}

/// <summary>
/// 書き込み試行の状態遷移（純粋ロジック）。
/// 失敗・キャンセル時は鍵 blob をメモリに保持してそのまま再試行できるようにし、
/// 成功時のみゼロ化する（失敗のたびに prod.keys を選び直させない）。
/// 開始ボタンは常時押せるようにし、不足項目は押下時に列挙して警告する。
/// </summary>
public static class WriteAttemptState
{
    /// <summary>
    /// 不足項目を列挙する。空なら書き込み開始可能。
    /// ポートが無いときはチップ確認も不足として重ねて出さない（原因は 1 つに絞る）。
    /// </summary>
    public static IReadOnlyList<WriteMissingItem> MissingItems(
        int portCount,
        bool chipConfirmed,
        bool packageReady,
        bool packageInvalid,
        bool keysReady,
        bool keysInvalid)
    {
        var missing = new List<WriteMissingItem>();
        if (portCount <= 0)
        {
            missing.Add(WriteMissingItem.Port);
        }
        else if (!chipConfirmed)
        {
            missing.Add(WriteMissingItem.Chip);
        }

        if (!packageReady)
        {
            missing.Add(packageInvalid ? WriteMissingItem.PackageInvalid : WriteMissingItem.Package);
        }

        if (!keysReady)
        {
            missing.Add(keysInvalid ? WriteMissingItem.KeysInvalid : WriteMissingItem.Keys);
        }

        return missing;
    }

    /// <summary>不足が無く、実際に書き込みを開始できるか。</summary>
    public static bool CanStartWrite(
        bool busy,
        int portCount,
        bool chipConfirmed,
        bool packageReady,
        bool packageInvalid,
        bool keysReady,
        bool keysInvalid) =>
        !busy && MissingItems(portCount, chipConfirmed, packageReady, packageInvalid, keysReady, keysInvalid).Count == 0;

    /// <summary>
    /// 「3 書き込み」から次へ進めるか。書き込み完了か、
    /// 書き込み済みボード向けのスキップ選択で進める。
    /// </summary>
    public static bool CanAdvancePage(bool done, bool skipped) => done || skipped;

    /// <summary>試行終了後に鍵 blob を保持してよいか（成功時のみ破棄）。</summary>
    public static bool RetainKeysAfterAttempt(bool success) => !success;
}
