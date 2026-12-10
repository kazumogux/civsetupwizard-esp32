namespace CivSetup.Core.ExFat;

/// <summary>
/// nx2-exfat-installer.nro の入手元。
///
/// 入手方法: ユーザーが自分でダウンロードした AIO NX2 Local Updater v1.0.1
/// （JmpCallPoo、GBAtemp スレッド添付）フォルダ内の
/// SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro を
/// 「ファイルを選ぶ」で選択してもらう。
/// 公式配布は GBAtemp 添付のみで、自動ダウンロードは配布元に遮断されて
/// ほぼ確実に失敗するため、本ツールからは取得しない（同梱・再配布もしない）。
/// 選択されたファイルの検証は ExFatPlan.ValidateInstaller で行う。
/// </summary>
public static class ExFatInstallerSource
{
    public const string AioVersion = "1.0.1";

    /// <summary>配布元スレッド（案内リンク用）。</summary>
    public const string ThreadUrl =
        "https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/";

    /// <summary>ダウンロード済み AIO フォルダ内のインストーラーのパス（案内用）。</summary>
    public const string ZipEntryPath = "SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro";

    /// <summary>
    /// SD 配置レイアウト（本体側で [A] SD ループバックに必要な付随ファイル含む）。
    /// prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/ はユーザーが用意する。
    /// </summary>
    public const string SdLayout =
        "/switch/nx2-exfat-installer/\r\n" +
        "  nx2-exfat-installer.nro\r\n" +
        "  prod.keys\r\n" +
        "  nx1_fw/\r\n" +
        "  firmwares/NX2_23_0_1/";
}
