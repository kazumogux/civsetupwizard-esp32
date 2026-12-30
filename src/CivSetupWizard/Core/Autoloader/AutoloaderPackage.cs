using System.IO.Compression;
using System.Text.RegularExpressions;
using CivSetup.Core.Esp32;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Autoloader;

/// <summary>書き込むイメージ 1 個（オフセット + 中身）。</summary>
public sealed record FlashImage(string Name, long Offset, byte[] Data, string Sha256);

/// <summary>
/// ユーザーが選択した公式 Civ-Autoloader ESP32 パッケージ
/// （<c>Civ-Autoloader-esp32-*.zip</c> または展開フォルダ）を検証した結果。
/// ファームウェアは本ツールに同梱しない（GPL-3.0/AGPL-3.0 配布回避）。
/// 展開はメモリ上のみで、ディスクへは書かない。
/// </summary>
public sealed record AutoloaderPackage(
    string SourceName,
    string? Version,
    IReadOnlyList<FlashImage> Images,
    long KeysOffset)
{
    /// <summary>上流 flash_prebuilt.py の IMAGES と同一の配置。</summary>
    public static readonly IReadOnlyList<(long Offset, string Name)> RequiredImages = new[]
    {
        (0x000000L, "bootloader.bin"),
        (0x008000L, "partition-table.bin"),
        (0x010000L, "Civ-Autoloader-esp32.bin"),
        (0x110000L, "blob_tpl.bin"),
        (0x290000L, "blob_apply.bin"),
    };

    public const string ChecksumsName = "SHA256SUMS";
    public const long MaxZipSize = 64L * 1024 * 1024;
    public const long MaxImageSize = 16L * 1024 * 1024;
    public const long MaxTotalSize = 32L * 1024 * 1024;
    public const int MaxEntries = 256;

    /// <summary>zip ファイルまたは展開フォルダを読み、SHA256SUMS で検証する。</summary>
    public static AutoloaderPackage? TryLoad(
        string path, out Msg error, long keysOffset = ProdKeys.KeysOffset,
        IReadOnlyList<(long Offset, string Name)>? layout = null)
    {
        error = default;
        try
        {
            if (Directory.Exists(path))
            {
                return TryLoadFolder(path, out error, keysOffset, layout);
            }

            if (File.Exists(path))
            {
                return TryLoadZip(path, out error, keysOffset, layout);
            }

            error = Msg.Of("pkg.notFound", Path.GetFileName(path));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error = Msg.Of("pkg.readFailed", Path.GetFileName(path), ex.Message);
            return null;
        }
    }

    private static AutoloaderPackage? TryLoadZip(
        string path, out Msg error, long keysOffset,
        IReadOnlyList<(long Offset, string Name)>? layout)
    {
        error = default;
        var info = new FileInfo(path);
        if (info.Length > MaxZipSize)
        {
            error = Msg.Of("pkg.zipTooLarge", info.Name);
            return null;
        }

        using var stream = File.OpenRead(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        if (archive.Entries.Count > MaxEntries)
        {
            error = Msg.Of("pkg.tooManyEntries");
            return null;
        }

        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/'))
            {
                continue; // フォルダエントリ
            }

            if (!IsSafeEntryName(name))
            {
                error = Msg.Of("pkg.unsafePath", entry.FullName);
                return null;
            }

            // 必須ファイルと SHA256SUMS は、zip 直下でも 1 階層下でも受け付ける。
            var leaf = name.Split('/').Last();
            if (!IsWanted(leaf))
            {
                continue;
            }

            if (files.ContainsKey(leaf))
            {
                error = Msg.Of("pkg.duplicate", leaf);
                return null;
            }

            if (entry.Length > MaxImageSize)
            {
                error = Msg.Of("pkg.imageTooLarge", leaf);
                return null;
            }

            total += entry.Length;
            if (total > MaxTotalSize)
            {
                error = Msg.Of("pkg.totalTooLarge");
                return null;
            }

            using var entryStream = entry.Open();
            using var memory = new MemoryStream();
            entryStream.CopyTo(memory);
            if (memory.Length > MaxImageSize)
            {
                error = Msg.Of("pkg.imageTooLarge", leaf);
                return null;
            }

            files[leaf] = memory.ToArray();
        }

        return Build(info.Name, ExtractVersion(info.Name), files, out error, keysOffset, layout);
    }

    private static AutoloaderPackage? TryLoadFolder(
        string path, out Msg error, long keysOffset,
        IReadOnlyList<(long Offset, string Name)>? layout)
    {
        error = default;
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long total = 0;

        var wanted = (layout ?? RequiredImages).Select(i => i.Name).Append(ChecksumsName);

        foreach (var leaf in wanted)
        {
            var filePath = Path.Combine(path, leaf);
            if (!File.Exists(filePath))
            {
                continue; // 欠落は Build 側でまとめて報告する
            }

            var info = new FileInfo(filePath);
            if (info.Length > MaxImageSize)
            {
                error = Msg.Of("pkg.imageTooLarge", leaf);
                return null;
            }

            total += info.Length;
            if (total > MaxTotalSize)
            {
                error = Msg.Of("pkg.totalTooLarge");
                return null;
            }

            files[leaf] = File.ReadAllBytes(filePath);
        }

        var folderName = new DirectoryInfo(path).Name;
        return Build(folderName, ExtractVersion(folderName), files, out error, keysOffset, layout);
    }

    private static AutoloaderPackage? Build(
        string sourceName,
        string? version,
        IReadOnlyDictionary<string, byte[]> files,
        out Msg error,
        long keysOffset,
        IReadOnlyList<(long Offset, string Name)>? layoutOverride)
    {
        error = default;

        // 配置は呼び出し側（配布定義ファイル）から渡されたものを正とし、
        // 無ければ従来の固定配置を使う。
        var layout = layoutOverride ?? RequiredImages;

        var missing = layout
            .Where(image => !files.ContainsKey(image.Name))
            .Select(image => image.Name)
            .ToArray();
        if (missing.Length > 0)
        {
            error = Msg.Of("pkg.missingImages", string.Join(", ", missing));
            return null;
        }

        if (!files.TryGetValue(ChecksumsName, out var sumsBytes))
        {
            error = Msg.Of("pkg.missingChecksums");
            return null;
        }

        var expected = ParseChecksums(System.Text.Encoding.UTF8.GetString(sumsBytes));
        var images = new List<FlashImage>();
        foreach (var (offset, name) in layout)
        {
            var data = files[name];
            if (data.Length == 0)
            {
                error = Msg.Of("pkg.emptyImage", name);
                return null;
            }

            if (!expected.TryGetValue(name, out var expectedSha))
            {
                error = Msg.Of("pkg.checksumMissingEntry", name);
                return null;
            }

            var sha = FirmwareImageChecks.Sha256Hex(data);
            if (!FirmwareImageChecks.Matches(expectedSha, sha))
            {
                error = Msg.Of("pkg.shaMismatch", name);
                return null;
            }

            images.Add(new FlashImage(name, offset, data, sha));
        }

        // bootloader とアプリ本体は ESP32 イメージ形式のはず。blob / partition-table は対象外。
        foreach (var image in images.Where(i =>
            string.Equals(i.Name, "bootloader.bin", StringComparison.OrdinalIgnoreCase)
            || i.Name.EndsWith("esp32.bin", StringComparison.OrdinalIgnoreCase)))
        {
            if (image.Data.Length < 16 || image.Data[0] != FirmwareImageChecks.ImageMagic)
            {
                error = Msg.Of("pkg.badImage", image.Name);
                return null;
            }
        }

        var regionError = Esp32FlashPlan.ValidateRegions(
            images.Select(i => new Esp32FlashPlan.Region(i.Name, i.Offset, i.Data.LongLength))
                .Append(new Esp32FlashPlan.Region("keys", keysOffset, ProdKeys.BlobLength))
                .ToArray());
        if (regionError is not null)
        {
            error = regionError.Value;
            return null;
        }

        return new AutoloaderPackage(sourceName, version, images, keysOffset);
    }

    /// <summary>SHA256SUMS の各行（"hex  name" / "hex *name"）を読む。不正行は無視する。</summary>
    public static IReadOnlyDictionary<string, string> ParseChecksums(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[0].Length != 64)
            {
                continue;
            }

            var name = parts[1].Trim().TrimStart('*').Replace('\\', '/').Split('/').Last();
            result[name] = parts[0].ToLowerInvariant();
        }

        return result;
    }

    /// <summary>zip エントリ名が安全か（トラバーサル・絶対パス・ドライブ文字を拒否）。</summary>
    public static bool IsSafeEntryName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith('/') || name.Contains(':'))
        {
            return false;
        }

        return name.Split('/').All(part => part is not (".." or "." or ""));
    }

    private static bool IsWanted(string leaf) =>
        string.Equals(leaf, ChecksumsName, StringComparison.OrdinalIgnoreCase)
        // 配置は配布定義で決まるため、bin は名前を問わず取り込む
        // （サイズ上限と SHA256SUMS 照合で検証する）。
        || leaf.EndsWith(".bin", StringComparison.OrdinalIgnoreCase);

    /// <summary>ファイル名からバージョンを取り出す（例: Civ-Autoloader-esp32-1.7.0-beta.zip → 1.7.0-beta）。</summary>
    public static string? ExtractVersion(string name)
    {
        var stem = name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? name[..^4]
            : name;
        var match = Regex.Match(stem, @"(\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:\.[0-9A-Za-z]+)*)?)");
        return match.Success ? match.Groups[1].Value : null;
    }
}
