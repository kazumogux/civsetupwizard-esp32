using System.Text.Json;

namespace CivSetup.Core;

public sealed record ReleaseAsset(string Name, long Size, string DownloadUrl);

public sealed record ReleaseInfo(string TagName, IReadOnlyList<ReleaseAsset> Assets)
{
    public string? HtmlUrl { get; init; }

    public ReleaseAsset? FindAsset(string assetName)
    {
        if (string.IsNullOrWhiteSpace(assetName))
        {
            return null;
        }

        return Assets.FirstOrDefault(a => a.Name.Equals(assetName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 完全一致 → 前方一致 → 部分一致 の順で asset を探す。
    /// リリースごとにファイル名の接尾辞（日付や版）が変わるため。
    /// </summary>
    public ReleaseAsset? FindAssetLoose(string namePrefix)
    {
        if (string.IsNullOrWhiteSpace(namePrefix))
        {
            return null;
        }

        var exact = FindAsset(namePrefix);
        if (exact is not null)
        {
            return exact;
        }

        var prefix = Assets.FirstOrDefault(a => a.Name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase));
        if (prefix is not null)
        {
            return prefix;
        }

        return Assets.FirstOrDefault(a => a.Name.Contains(namePrefix, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>GitHub Releases API（/releases/latest）の JSON を読む純粋ロジック。</summary>
public static class GitHubReleaseParser
{
    public static bool TryParse(string? json, out ReleaseInfo? release, out string? error)
    {
        release = null;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "empty response";
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "root is not an object";
                return false;
            }

            var tag = ReadString(root, "tag_name") ?? ReadString(root, "name") ?? string.Empty;
            var htmlUrl = ReadString(root, "html_url");

            var assets = new List<ReleaseAsset>();
            if (root.TryGetProperty("assets", out var assetsElement) && assetsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in assetsElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var name = ReadString(item, "name");
                    var url = ReadString(item, "browser_download_url");
                    var size = ReadLong(item, "size") ?? 0;
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    {
                        continue;
                    }

                    assets.Add(new ReleaseAsset(name, size, url));
                }
            }

            release = new ReleaseInfo(tag, assets) { HtmlUrl = htmlUrl };
            return true;
        }
        catch (JsonException ex)
        {
            error = $"invalid JSON: {ex.Message}";
            return false;
        }
    }

    /// <summary>GitHub の API は snake_case。キャメルケースも一応許容する。</summary>
    private static string? ReadString(JsonElement element, string name)
    {
        foreach (var candidate in CandidateNames(name))
        {
            if (element.TryGetProperty(candidate, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static long? ReadLong(JsonElement element, string name)
    {
        foreach (var candidate in CandidateNames(name))
        {
            if (!element.TryGetProperty(candidate, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), out var parsed))
            {
                return parsed;
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateNames(string snakeCase)
    {
        yield return snakeCase;
        var camel = string.Concat(snakeCase.Split('_').Select((part, index) =>
            index == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
        if (!camel.Equals(snakeCase, StringComparison.Ordinal))
        {
            yield return camel;
        }

        // browser_download_url には camel 版が無いので、明示的な別名も許可する
        if (snakeCase == "browser_download_url")
        {
            yield return "download_url";
            yield return "browserDownloadUrl";
        }
    }
}
