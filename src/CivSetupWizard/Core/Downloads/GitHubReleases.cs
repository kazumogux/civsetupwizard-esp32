using System.Text.Json;

namespace CivSetup.Core.Downloads;

/// <summary>Civ-Autoloader の 1 リリース分（ESP32 パッケージ + S2.nro）。</summary>
public sealed record AutoloaderRelease(
    string Version,
    PinnedAsset Esp32Package,
    PinnedAsset AutoloaderS2);

/// <summary>kaiHEN の 1 リリース分。PublishedAt は公式・fork 両系統を
/// 混ぜて新しい順に並べるために使う。</summary>
public sealed record KaihenRelease(string Version, PinnedAsset Asset, DateTimeOffset PublishedAt);

/// <summary>
/// GitHub Releases API の応答 JSON から、ダウンロード可能な
/// バージョン一覧を作る純粋関数群。アセットの SHA-256 は API の
/// digest フィールド（"sha256:..."）を使い、ダウンロード後の照合は
/// 従来のピンと同じ <see cref="Sha256Verifier"/> で行う。
/// digest が無いアセットは照合できないため一覧に入れない。
/// 一覧の並びは API の返却順（新しい順）をそのまま保つ。
/// </summary>
public static class GitHubReleases
{
    public const string AutoloaderApiUrl =
        "https://api.github.com/repos/SeanHeuc/Civ-Autoloader/releases?per_page=30";

    public const string KaihenApiUrl =
        "https://api.github.com/repos/SeanHeuc/kaihen/releases?per_page=30";

    /// <summary>公式 kaiHEN（ouncebrew）。1.0.0 からはこちらが本家。</summary>
    public const string KaihenOfficialApiUrl =
        "https://api.github.com/repos/ouncebrew/kaihen/releases?per_page=30";

    public static IReadOnlyList<AutoloaderRelease> ParseAutoloaderReleases(string json)
    {
        var result = new List<AutoloaderRelease>();
        foreach (var release in EnumerateReleases(json))
        {
            var version = VersionOf(release);
            if (version is null)
            {
                continue;
            }

            PinnedAsset? esp32 = null;
            PinnedAsset? s2 = null;
            foreach (var asset in EnumerateAssets(release))
            {
                var name = AssetName(asset);
                if (name is null)
                {
                    continue;
                }

                if (esp32 is null
                    && name.StartsWith("Civ-Autoloader-esp32-", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    esp32 = ToAsset(asset, $"esp32-package-{version}", version);
                }
                else if (s2 is null
                    && string.Equals(name, "Civ-Autoloader-S2.nro", StringComparison.OrdinalIgnoreCase))
                {
                    s2 = ToAsset(asset, $"autoloader-s2-{version}", version);
                }
            }

            // 書き込み用パッケージと S2 の両方が揃うリリースだけを出す。
            if (esp32 is not null && s2 is not null)
            {
                result.Add(new AutoloaderRelease(version, esp32, s2));
            }
        }

        return result;
    }

    public static IReadOnlyList<KaihenRelease> ParseKaihenReleases(string json)
    {
        var result = new List<KaihenRelease>();
        foreach (var release in EnumerateReleases(json))
        {
            var version = VersionOf(release);
            if (version is null)
            {
                continue;
            }

            foreach (var asset in EnumerateAssets(release))
            {
                var name = AssetName(asset);
                // fork は kaiHEN-<版>.zip、公式 1.0.0 は kaihen_1_0_0.zip と
                // 命名が違うため、両方の形式を受ける。
                if (name is not null
                    && (name.StartsWith("kaiHEN-", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("kaihen_", StringComparison.OrdinalIgnoreCase))
                    && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (ToAsset(asset, $"kaihen-{version}", version) is { } pinned)
                    {
                        result.Add(new KaihenRelease(version, pinned, PublishedAtOf(release)));
                    }

                    break;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// 公式と fork の kaiHEN 一覧を 1 本にまとめる。同名バージョンは
    /// 先に渡した側を残し、全体を公開日時の新しい順に並べる。
    /// </summary>
    public static IReadOnlyList<KaihenRelease> MergeKaihenReleases(
        IEnumerable<KaihenRelease> first, IEnumerable<KaihenRelease> second)
    {
        var byVersion = new Dictionary<string, KaihenRelease>(StringComparer.OrdinalIgnoreCase);
        foreach (var release in first.Concat(second))
        {
            byVersion.TryAdd(release.Version, release);
        }

        return byVersion.Values
            .OrderByDescending(release => release.PublishedAt)
            .ToList();
    }

    private static DateTimeOffset PublishedAtOf(JsonElement release)
    {
        foreach (var key in new[] { "published_at", "created_at" })
        {
            if (release.TryGetProperty(key, out var element)
                && element.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(element.GetString(), out var parsed))
            {
                return parsed;
            }
        }

        return DateTimeOffset.MinValue;
    }

    private static IEnumerable<JsonElement> EnumerateReleases(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var release in doc.RootElement.EnumerateArray())
        {
            // JsonElement はドキュメント破棄後も使えないため複製して返す。
            yield return release.Clone();
        }
    }

    private static IEnumerable<JsonElement> EnumerateAssets(JsonElement release)
    {
        if (!release.TryGetProperty("assets", out var assets)
            || assets.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            yield return asset;
        }
    }

    private static string? VersionOf(JsonElement release)
    {
        if (!release.TryGetProperty("tag_name", out var tag)
            || tag.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var version = tag.GetString()?.Trim().TrimStart('v', 'V');
        return string.IsNullOrEmpty(version) ? null : version;
    }

    private static string? AssetName(JsonElement asset) =>
        asset.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;

    private static PinnedAsset? ToAsset(JsonElement asset, string id, string version)
    {
        var name = AssetName(asset);
        if (name is null
            || !asset.TryGetProperty("browser_download_url", out var urlElement)
            || urlElement.ValueKind != JsonValueKind.String
            || !asset.TryGetProperty("size", out var sizeElement)
            || !sizeElement.TryGetInt64(out var size)
            || size <= 0
            || !asset.TryGetProperty("digest", out var digestElement)
            || digestElement.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var digest = digestElement.GetString() ?? "";
        const string prefix = "sha256:";
        if (!digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var sha = digest[prefix.Length..].ToLowerInvariant();
        if (sha.Length != 64)
        {
            return null;
        }

        var url = urlElement.GetString();
        return string.IsNullOrEmpty(url)
            ? null
            : new PinnedAsset(id, name, version, url, size, sha);
    }
}
