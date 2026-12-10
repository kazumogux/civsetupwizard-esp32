using System.IO.Compression;
using CivSetup.Core.Localization;

namespace CivSetup.Core.ExFat;

/// <summary>
/// nx2-exfat-installer.nro の入手元。
///
/// 入手方法: AIO NX2 Local Updater v1.0.1（JmpCallPoo、GBAtemp スレッド添付）の
/// SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro。
/// 公式配布は GBAtemp 添付のみで、GitHub 等のリリースも公式チェックサム公表も無い。
/// そのため SHA 固定はできず、代わりに添付 ID 固定の公式 URL から取得し、
/// zip 内パス・NRO マジック・サイズを検証してから使う（同梱・再配布はしない）。
/// </summary>
public static class ExFatInstallerSource
{
    public const string AioVersion = "1.0.1";
    public const string AioZipName = "AIO_nx2-local-updater_1.0.1.zip";

    /// <summary>配布元スレッド（案内リンク用）。</summary>
    public const string ThreadUrl =
        "https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/";

    /// <summary>公式添付への直リンク（添付 ID 固定。差し替え時は ID が変わる）。</summary>
    public const string DownloadUrl =
        "https://gbatemp.net/attachments/aio_nx2-local-updater_1-0-1-zip.606867/";

    /// <summary>AIO zip 内のインストーラーのパス。</summary>
    public const string ZipEntryPath = "SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro";

    /// <summary>AIO zip の上限（実物は約 512KB。想定外の巨大ファイルを止める）。</summary>
    public const long MaxZipBytes = 32L * 1024 * 1024;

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

    /// <summary>
    /// AIO zip からインストーラーだけを取り出して保存する。
    /// zip 内パスが想定と違う・大きすぎる場合は止める。
    /// 取り出した .nro の検証は ExFatPlan.ValidateInstaller で行う。
    /// </summary>
    public static bool TryExtractInstaller(string zipPath, string destinationPath, out Msg error)
    {
        error = default;
        try
        {
            var info = new FileInfo(zipPath);
            if (!info.Exists)
            {
                error = Msg.Of("exfat.fetch.notFound", Path.GetFileName(zipPath));
                return false;
            }

            if (info.Length <= 0 || info.Length > MaxZipBytes)
            {
                error = Msg.Of("exfat.fetch.tooLarge", ReleaseSource.FormatBytes(info.Length));
                return false;
            }

            using var archive = ZipFile.OpenRead(zipPath);
            var entry = archive.Entries.FirstOrDefault(e =>
                string.Equals(
                    e.FullName.Replace('\\', '/'), ZipEntryPath, StringComparison.OrdinalIgnoreCase));
            if (entry is null)
            {
                error = Msg.Of("exfat.fetch.entryMissing", ZipEntryPath);
                return false;
            }

            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var partPath = destinationPath + ".part";
            entry.ExtractToFile(partPath, overwrite: true);
            File.Move(partPath, destinationPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            error = Msg.Of("exfat.fetch.failed", ex.GetType().Name);
            return false;
        }
    }
}
