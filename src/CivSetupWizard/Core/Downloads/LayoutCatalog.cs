using System.Globalization;
using System.Text.Json;

namespace CivSetup.Core.Downloads;

/// <summary>
/// Civ-Autoloader のあるバージョンの書き込み配置
/// （イメージ配置と keys blob の位置）。
/// </summary>
public sealed record AutoloaderLayout(
    long KeysOffset,
    IReadOnlyList<(long Offset, string Name)> Images);

/// <summary>
/// 書き込み配置の定義。アプリ内蔵分（既知バージョン）を持ち、
/// GitHub に置いた定義ファイル（layouts.json）でアプリ更新なしに
/// 差し替え・追加できる。定義ファイルの内容は、配布前に公式
/// パッケージの flash_prebuilt.py と照合して確認したものだけを載せる。
/// </summary>
public static class LayoutCatalog
{
    /// <summary>定義ファイルの配布元（公開リポジトリの raw）。</summary>
    public const string LayoutsUrl =
        "https://raw.githubusercontent.com/kazumogux/civsetupwizard-esp32/main/layouts.json";

    private static readonly (long Offset, string Name)[] StandardImages =
    [
        (0x000000L, "bootloader.bin"),
        (0x008000L, "partition-table.bin"),
        (0x010000L, "Civ-Autoloader-esp32.bin"),
        (0x110000L, "blob_tpl.bin"),
        (0x290000L, "blob_apply.bin"),
    ];

    /// <summary>内蔵の既知配置（定義ファイルが無い・届かないときの既定）。</summary>
    public static readonly IReadOnlyDictionary<string, AutoloaderLayout> BuiltIn =
        new Dictionary<string, AutoloaderLayout>(StringComparer.OrdinalIgnoreCase)
        {
            ["1.7.8-beta"] = new(0x390000, StandardImages),
            ["1.7.7-beta"] = new(0x390000, StandardImages),
            ["1.7.6-beta"] = new(0x390000, StandardImages),
            ["1.7.5-beta"] = new(0x390000, StandardImages),
            ["1.7.0-beta"] = new(0x390000, StandardImages),
            ["1.6.1-beta"] = new(0x510000, StandardImages),
        };

    /// <summary>
    /// 定義ファイル JSON を読む。形式:
    /// { "autoloader": { "1.7.6-beta": { "keysOffset": "0x390000",
    ///   "images": [["0x0", "bootloader.bin"], ...] }, ... } }
    /// 読めない項目は飛ばし、読めた分だけ返す。
    /// </summary>
    public static IReadOnlyDictionary<string, AutoloaderLayout> Parse(string json)
    {
        var result = new Dictionary<string, AutoloaderLayout>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("autoloader", out var autoloader)
            || autoloader.ValueKind != JsonValueKind.Object)
        {
            return result;
        }

        foreach (var property in autoloader.EnumerateObject())
        {
            if (TryParseLayout(property.Value, out var layout))
            {
                result[property.Name] = layout;
            }
        }

        return result;
    }

    /// <summary>
    /// 定義ファイルの "default" 節（既定のバージョン選択）を読む。形式:
    /// { "default": { "autoloader": "1.7.7-beta", "kaihen": "1.0.0" }, ... }
    /// 無い・読めない場合は両方 null。利用者が自分で選んだことがある
    /// （設定に保存済み）場合はそちらが優先され、これは使われない。
    /// </summary>
    public static (string? Autoloader, string? Kaihen) ParseDefaultSelection(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("default", out var section)
            || section.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        string? Read(string key) =>
            section.TryGetProperty(key, out var element)
            && element.ValueKind == JsonValueKind.String
            && element.GetString() is { Length: > 0 } value
                ? value
                : null;

        return (Read("autoloader"), Read("kaihen"));
    }

    private static bool TryParseLayout(JsonElement element, out AutoloaderLayout layout)
    {
        layout = null!;
        if (!element.TryGetProperty("keysOffset", out var keysElement)
            || !TryParseHex(keysElement, out var keysOffset)
            || !element.TryGetProperty("images", out var imagesElement)
            || imagesElement.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var images = new List<(long, string)>();
        foreach (var pair in imagesElement.EnumerateArray())
        {
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() != 2
                || !TryParseHex(pair[0], out var offset)
                || pair[1].ValueKind != JsonValueKind.String
                || pair[1].GetString() is not { Length: > 0 } name)
            {
                return false;
            }

            images.Add((offset, name));
        }

        if (images.Count == 0)
        {
            return false;
        }

        layout = new AutoloaderLayout(keysOffset, images);
        return true;
    }

    private static bool TryParseHex(JsonElement element, out long value)
    {
        value = 0;
        if (element.ValueKind == JsonValueKind.Number)
        {
            return element.TryGetInt64(out value);
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var text = element.GetString()?.Trim() ?? "";
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return long.TryParse(
                text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
