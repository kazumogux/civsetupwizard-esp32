using System.Text.RegularExpressions;

namespace CivSetup.Core.Homebrew;

/// <summary>
/// hblist（https://github.com/ouncebrew/hblist）の docs/index.md にある Markdown の表を読む。
/// 列は Name / Open Source / Download / Category / Author / Type。見出し行は緩く探す。
/// </summary>
public static class HomebrewListParser
{
    private static readonly Regex UrlPattern = new(@"https?://[^\s\)\]\|<>]+", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex MarkdownLinkPattern = new(@"\[([^\]]*)\]\([^\)]*\)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SeparatorRow = new(@"^\|?[\s:\-|]+\|?$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IReadOnlyList<HomebrewApp> Parse(string? markdown)
    {
        var apps = new List<HomebrewApp>();
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return apps;
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var headerIndex = -1;
        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith('|'))
            {
                continue;
            }

            var cells = SplitCells(lines[i]);
            var map = MapColumns(cells);
            if (map.ContainsKey("name") && map.ContainsKey("category"))
            {
                headerIndex = i;
                columns = map;
                break;
            }
        }

        if (headerIndex < 0)
        {
            return apps;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = headerIndex + 2; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || !line.StartsWith('|'))
            {
                // 表が終わったら終了（表の途中に空行は無い前提）
                break;
            }

            if (SeparatorRow.IsMatch(line))
            {
                continue;
            }

            var cells = SplitCells(lines[i]);
            var app = ReadRow(cells, columns);
            if (app is null || !seen.Add(app.Id))
            {
                continue;
            }

            apps.Add(app);
        }

        return apps;
    }

    private static HomebrewApp? ReadRow(IReadOnlyList<string> cells, IReadOnlyDictionary<string, int> columns)
    {
        var name = StripMarkup(Cell(cells, columns, "name"));
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var sourceCell = Cell(cells, columns, "source") ?? Cell(cells, columns, "open source");
        var url = UrlPattern.Match(sourceCell ?? string.Empty).Value;
        if (string.IsNullOrWhiteSpace(url) ||
            !HomebrewRepoParser.TryParse(url, out var repo, out var host))
        {
            return null;
        }

        var download = Cell(cells, columns, "download");
        var category = Cell(cells, columns, "category");
        var author = StripMarkup(Cell(cells, columns, "author"));
        var type = Cell(cells, columns, "type");
        var kind = HomebrewCatalogParser.ParseKind(type);

        return new HomebrewApp(
            Id: HomebrewCategories.Slug(name),
            Name: name,
            Category: HomebrewCategories.FromListCategory(category),
            Repo: repo,
            Kind: kind == HomebrewKind.Unknown ? HomebrewKind.App : kind,
            Host: host,
            Note: null,
            NoteEn: null,
            Match: null,
            Bundled: (download ?? string.Empty).Contains("bundled", StringComparison.OrdinalIgnoreCase),
            Author: string.IsNullOrWhiteSpace(author) ? null : author);
    }

    private static Dictionary<string, int> MapColumns(IReadOnlyList<string> cells)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < cells.Count; i++)
        {
            var key = StripMarkup(cells[i]).ToLowerInvariant();
            if (key.Length == 0)
            {
                continue;
            }

            if (key.Contains("name", StringComparison.Ordinal) && !map.ContainsKey("name"))
            {
                map["name"] = i;
            }
            else if (key.Contains("open source", StringComparison.Ordinal) || key == "source" || key == "repository")
            {
                map["source"] = i;
            }
            else if (key.Contains("download", StringComparison.Ordinal))
            {
                map["download"] = i;
            }
            else if (key.Contains("categor", StringComparison.Ordinal))
            {
                map["category"] = i;
            }
            else if (key.Contains("author", StringComparison.Ordinal))
            {
                map["author"] = i;
            }
            else if (key == "type" || key.Contains("type", StringComparison.Ordinal))
            {
                map["type"] = i;
            }
        }

        return map;
    }

    private static string? Cell(IReadOnlyList<string> cells, IReadOnlyDictionary<string, int> columns, string key)
    {
        if (!columns.TryGetValue(key, out var index) || index < 0 || index >= cells.Count)
        {
            return null;
        }

        return cells[index];
    }

    private static List<string> SplitCells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed.Split('|').Select(cell => cell.Trim()).ToList();
    }

    private static string StripMarkup(string? text)
    {
        var value = (text ?? string.Empty).Trim();
        value = MarkdownLinkPattern.Replace(value, "$1");
        value = value.Replace("**", string.Empty).Replace("__", string.Empty).Replace("`", string.Empty);
        return System.Net.WebUtility.HtmlDecode(value).Trim();
    }
}
