using System.Text.Json;

namespace CivSetup.Core.Homebrew;

/// <summary>
/// 同梱カタログの JSON（メタデータのみ）を読む。
/// 壊れた項目は飛ばし、1 件も読めなければ失敗として返す（例外は投げない）。
/// </summary>
public static class HomebrewCatalogParser
{
    public sealed record Result(IReadOnlyList<HomebrewApp> Apps, IReadOnlyList<string> Warnings)
    {
        public bool Ok => Apps.Count > 0;
    }

    public static Result Parse(string? json)
    {
        var apps = new List<HomebrewApp>();
        var warnings = new List<string>();

        if (string.IsNullOrWhiteSpace(json))
        {
            warnings.Add("empty");
            return new Result(apps, warnings);
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            JsonElement list;
            if (root.ValueKind == JsonValueKind.Array)
            {
                list = root;
            }
            else if (root.ValueKind == JsonValueKind.Object &&
                     root.TryGetProperty("apps", out var appsElement) &&
                     appsElement.ValueKind == JsonValueKind.Array)
            {
                list = appsElement;
            }
            else
            {
                warnings.Add("apps array not found");
                return new Result(apps, warnings);
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in list.EnumerateArray())
            {
                var app = Read(item, warnings, apps.Count);
                if (app is null)
                {
                    continue;
                }

                if (!seen.Add(app.Id))
                {
                    warnings.Add($"duplicate id: {app.Id}");
                    continue;
                }

                apps.Add(app);
            }
        }
        catch (JsonException ex)
        {
            warnings.Add($"invalid JSON: {ex.Message}");
        }

        return new Result(apps, warnings);
    }

    private static HomebrewApp? Read(JsonElement item, List<string> warnings, int index)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            warnings.Add($"#{index}: not an object");
            return null;
        }

        var name = ReadString(item, "name");
        var repoText = ReadString(item, "repo") ?? ReadString(item, "url");
        if (string.IsNullOrWhiteSpace(name) || !HomebrewRepoParser.TryParse(repoText, out var repo, out var parsedHost))
        {
            warnings.Add($"#{index}: name/repo missing or invalid");
            return null;
        }

        var id = ReadString(item, "id");
        if (string.IsNullOrWhiteSpace(id))
        {
            id = HomebrewCategories.Slug(name);
        }

        if (string.IsNullOrWhiteSpace(id))
        {
            warnings.Add($"#{index}: id could not be derived");
            return null;
        }

        var hostText = ReadString(item, "host");
        var host = hostText?.ToLowerInvariant() switch
        {
            "github" => HomebrewHost.GitHub,
            "gitlab" => HomebrewHost.GitLab,
            "other" => HomebrewHost.Other,
            _ => parsedHost,
        };

        return new HomebrewApp(
            Id: id.Trim(),
            Name: name.Trim(),
            Category: HomebrewCategories.KeyFor(ReadString(item, "category")),
            Repo: repo,
            Kind: ParseKind(ReadString(item, "kind")),
            Host: host,
            Note: ReadString(item, "note"),
            NoteEn: ReadString(item, "noteEn"),
            Match: ReadStringArray(item, "match"),
            Bundled: ReadBool(item, "bundled"),
            Author: ReadString(item, "author"));
    }

    public static HomebrewKind ParseKind(string? text) => (text ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "app" or "application" or "nro" => HomebrewKind.App,
        "plugin" or "sysmodule" => HomebrewKind.Plugin,
        _ => HomebrewKind.Unknown,
    };

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            _ => null,
        };
    }

    private static bool ReadBool(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) && parsed,
            _ => false,
        };
    }

    private static IReadOnlyList<string>? ReadStringArray(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var items = new List<string>();
        foreach (var entry in value.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(entry.GetString()))
            {
                items.Add(entry.GetString()!.Trim());
            }
        }

        return items.Count == 0 ? null : items;
    }
}

/// <summary>
/// 同梱カタログと hblist から取得した一覧を 1 つにまとめる。
/// 同梱分を優先（導入の手がかりや備考が入っているため）し、無いものだけ後ろに足す。
/// </summary>
public static class HomebrewCatalogMerger
{
    public const int MaxEntries = 200;

    public sealed record Result(IReadOnlyList<HomebrewApp> Apps, int Added);

    public static Result Merge(IReadOnlyList<HomebrewApp> bundled, IReadOnlyList<HomebrewApp> listed)
    {
        var apps = new List<HomebrewApp>(bundled.Count + listed.Count);
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenRepos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in bundled)
        {
            if (seenIds.Add(app.Id) && seenRepos.Add(app.Repo))
            {
                apps.Add(app);
            }
        }

        var added = 0;
        foreach (var app in listed)
        {
            if (apps.Count >= MaxEntries)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(app.Id) || !seenIds.Add(app.Id))
            {
                continue;
            }

            if (!seenRepos.Add(app.Repo))
            {
                seenIds.Remove(app.Id);
                continue;
            }

            apps.Add(app);
            added++;
        }

        return new Result(apps, added);
    }
}
