using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;

namespace CivSetup.Core.ExFat;

/// <summary>exFAT 有効化ステップの状態。「送信完了」までしか言わず、適用成功は断定しない。</summary>
public enum ExFatSendState
{
    Idle = 0,
    Sending = 1,
    Sent = 2,
    Failed = 3,
}

/// <summary>ユーザーが選んだ nx2-exfat-installer.nro の事前チェック結果。</summary>
public sealed record ExFatInstallerCheck(
    bool Ok,
    Msg? Error,
    string? FileName,
    long Size,
    bool NameMismatch)
{
    public static ExFatInstallerCheck Fail(string key, params object[] args) =>
        new(false, Msg.Of(key, args), null, 0, false);
}

/// <summary>ローカルフォルダ構成チェックの 1 項目（存在・件数・合計サイズのみ）。</summary>
public sealed record ExFatFolderEntry(
    string RelativePath,
    bool Exists,
    bool IsDirectory,
    int FileCount,
    long TotalBytes)
{
    /// <summary>存在し、中身（ファイル）が 1 つ以上あるか。</summary>
    public bool Ok => Exists && FileCount > 0 && TotalBytes > 0;
}

/// <summary>ローカルフォルダ構成チェックの結果。</summary>
public sealed record ExFatFolderCheck(
    bool Ok,
    string? Root,
    IReadOnlyList<ExFatFolderEntry> Entries,
    Msg? Error);

/// <summary>
/// exFAT 有効化（任意ステップ）の純粋ロジック。
///
/// 経路は実証済みのものだけを案内する: Switch 2 FW 23.0.1 で Civ7 経由 kaiHEN を起動したあと、
/// 既存の nx2-exfat-installer.nro を ounceshell の FTP で sdcard/switch/ へ送り、
/// 本体側で機内モードにして [A] SD ループバックを実行する。
///
/// このクラスは exploit / payload を作らず、kaiHEN 本体や Nintendo のファームウェア、
/// prod.keys を同梱・ダウンロード・復号しない。prod.keys は存在とサイズだけを見て、
/// 中身は一切開かない（読み取りもログ出力もしない）。
/// </summary>
public static class ExFatPlan
{
    /// <summary>想定するインストーラーのファイル名（違う名前でも警告のみで送信は止めない）。</summary>
    public const string ExpectedInstallerName = "nx2-exfat-installer.nro";

    /// <summary>NRO ヘッダーのマジック "NRO0" があるオフセット。</summary>
    public const int NroMagicOffset = 0x10;

    /// <summary>インストーラーとして受け付ける上限（自作ソフト送信と同じ 512MB）。</summary>
    public const long MaxInstallerBytes = 512L * 1024 * 1024;

    /// <summary>ローカルフォルダに必要な構成（相対パスと種別）。中身は読まない。</summary>
    public static readonly (string RelativePath, bool IsDirectory)[] RequiredLayout =
    [
        ("prod.keys", false),
        ("nx1_fw", true),
        ("firmwares/NX2_23_0_1", true),
    ];

    /// <summary>
    /// 選ばれたインストーラーを検証する。存在・サイズ・拡張子と、
    /// 先頭 0x14 バイトだけを読んで offset 0x10 の "NRO0" マジックを確認する。
    /// ファイル全体は読まない。
    /// </summary>
    public static ExFatInstallerCheck ValidateInstaller(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ExFatInstallerCheck.Fail("exfat.error.noFile");
        }

        var fileName = Path.GetFileName(path);
        if (!fileName.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
        {
            return ExFatInstallerCheck.Fail("exfat.error.notNro", fileName);
        }

        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists)
            {
                return ExFatInstallerCheck.Fail("exfat.error.notFound", fileName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ExFatInstallerCheck.Fail("exfat.error.io", ex.Message);
        }

        if (info.Length <= NroMagicOffset + 4)
        {
            return ExFatInstallerCheck.Fail("exfat.error.tooSmall", fileName, info.Length);
        }

        if (info.Length > MaxInstallerBytes)
        {
            return ExFatInstallerCheck.Fail(
                "exfat.error.tooLarge",
                fileName,
                ReleaseSource.FormatBytes(MaxInstallerBytes));
        }

        Span<byte> header = stackalloc byte[NroMagicOffset + 4];
        try
        {
            using var stream = File.OpenRead(path);
            var read = 0;
            while (read < header.Length)
            {
                var chunk = stream.Read(header[read..]);
                if (chunk <= 0)
                {
                    break;
                }

                read += chunk;
            }

            if (read < header.Length)
            {
                return ExFatInstallerCheck.Fail("exfat.error.tooSmall", fileName, info.Length);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ExFatInstallerCheck.Fail("exfat.error.io", ex.Message);
        }

        var magic = header[NroMagicOffset..];
        if (magic[0] != (byte)'N' || magic[1] != (byte)'R' || magic[2] != (byte)'O' || magic[3] != (byte)'0')
        {
            return ExFatInstallerCheck.Fail("exfat.error.magic", fileName);
        }

        var nameMismatch = !string.Equals(fileName, ExpectedInstallerName, StringComparison.OrdinalIgnoreCase);
        return new ExFatInstallerCheck(true, null, fileName, info.Length, nameMismatch);
    }

    /// <summary>送信先で使うファイル名（安全化し、だめなら想定名に倒す）。</summary>
    public static string RemoteFileName(string? path) =>
        HomebrewAssetSelector.SanitizeFileName(path) ?? ExpectedInstallerName;

    /// <summary>
    /// ユーザーが用意したローカルフォルダの構成だけを確認する（任意チェック）。
    /// prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/ の存在と、ファイル数・合計サイズのみを見る。
    /// 鍵ファイルの中身は開かない。フォルダ内のファイルも中身は読まない。
    /// </summary>
    public static ExFatFolderCheck CheckLocalFolder(string? root)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return new ExFatFolderCheck(false, null, Array.Empty<ExFatFolderEntry>(), Msg.Of("exfat.folder.none"));
        }

        if (!Directory.Exists(root))
        {
            return new ExFatFolderCheck(
                false,
                root,
                Array.Empty<ExFatFolderEntry>(),
                Msg.Of("exfat.folder.notFound", root));
        }

        var entries = new List<ExFatFolderEntry>();
        foreach (var (relativePath, isDirectory) in RequiredLayout)
        {
            entries.Add(CheckEntry(root, relativePath, isDirectory));
        }

        return new ExFatFolderCheck(entries.All(entry => entry.Ok), root, entries, null);
    }

    private static ExFatFolderEntry CheckEntry(string root, string relativePath, bool isDirectory)
    {
        var fullPath = Path.Combine(
            root,
            relativePath.Replace('/', Path.DirectorySeparatorChar));

        try
        {
            if (!isDirectory)
            {
                // prod.keys: 存在とサイズだけ。中身は開かない。
                var info = new FileInfo(fullPath);
                return info.Exists
                    ? new ExFatFolderEntry(relativePath, true, false, 1, info.Length)
                    : new ExFatFolderEntry(relativePath, false, false, 0, 0);
            }

            if (!Directory.Exists(fullPath))
            {
                return new ExFatFolderEntry(relativePath, false, true, 0, 0);
            }

            var count = 0;
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(fullPath, "*", SearchOption.AllDirectories))
            {
                count++;
                total += new FileInfo(file).Length;
            }

            return new ExFatFolderEntry(relativePath, true, true, count, total);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new ExFatFolderEntry(relativePath, false, isDirectory, 0, 0);
        }
    }

    /// <summary>
    /// 送信ボタンを押せるか。同意・検証済みインストーラー・接続先が揃い、送信中でないこと。
    /// フォルダチェックは任意だが、フォルダを選んだのに構成が揃っていない場合は止める
    /// （選んでいない場合は <paramref name="folderSelectionValid"/> に true を渡す）。
    /// </summary>
    public static bool CanSend(
        bool agreed,
        bool installerOk,
        bool hasTarget,
        bool busy,
        bool folderSelectionValid) =>
        agreed && installerOk && hasTarget && !busy && folderSelectionValid;

    /// <summary>次へ進めるか（送信完了か、飛ばすにチェックが入っていて、送信中でないこと）。</summary>
    public static bool CanAdvance(ExFatSendState state, bool skipped) =>
        state != ExFatSendState.Sending && (state == ExFatSendState.Sent || skipped);
}
