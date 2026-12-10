using System.Text;

namespace CivSetup.Core.Homebrew;

/// <summary>一覧に載る配布物の種別。プラグインは v1 では配置先が未確認なので導入しない。</summary>
public enum HomebrewKind
{
    Unknown = 0,
    App = 1,
    Plugin = 2,
}

/// <summary>配布元のサービス。v1 が自動取得できるのは GitHub のリリースだけ。</summary>
public enum HomebrewHost
{
    GitHub = 0,
    GitLab = 1,
    Other = 2,
}

/// <summary>一覧の 1 項目（メタデータのみ。.nro は含めない）。</summary>
public sealed record HomebrewApp(
    string Id,
    string Name,
    string Category,
    string Repo,
    HomebrewKind Kind,
    HomebrewHost Host = HomebrewHost.GitHub,
    string? Note = null,
    string? NoteEn = null,
    IReadOnlyList<string>? Match = null,
    bool Bundled = false,
    string? Author = null)
{
    /// <summary>カテゴリの表示キー（すべて / ツール / ゲーム / エミュ / 配信 / メディア / おまけ / その他）。</summary>
    public string CategoryKey => HomebrewCategories.KeyFor(Category);

    /// <summary>FTP の一覧と突き合わせるための手がかり（既定は id と名前）。</summary>
    public IEnumerable<string> MatchHints()
    {
        if (Match is { Count: > 0 })
        {
            foreach (var hint in Match)
            {
                if (!string.IsNullOrWhiteSpace(hint))
                {
                    yield return hint;
                }
            }

            yield break;
        }

        yield return Id;
        yield return Name;
    }

    public string? NoteForLocalizedUi(bool japanese) =>
        japanese ? Note ?? NoteEn : NoteEn ?? Note;

    public string SourceText => Host switch
    {
        HomebrewHost.GitLab => "GitLab",
        HomebrewHost.Other => Repo,
        _ => Repo,
    };
}

/// <summary>カテゴリの正規化。JSON では短いキー（tool / game / ...）で持つ。</summary>
public static class HomebrewCategories
{
    public const string All = "all";

    public static readonly string[] Order = ["tool", "game", "emu", "stream", "media", "fun", "other"];

    public static string KeyFor(string? category)
    {
        var value = (category ?? string.Empty).Trim().ToLowerInvariant();
        return value switch
        {
            "tool" or "tools" or "utility" or "utilities" => "tool",
            "game" or "games" => "game",
            "emu" or "emulation" or "emulator" => "emu",
            "stream" or "streaming" => "stream",
            "media" or "music" or "video" => "media",
            "fun" or "demo" or "misc" => "fun",
            "" => "other",
            _ => "other",
        };
    }

    /// <summary>hblist の Category 列（Tools / Games / ...）を短いキーへ。</summary>
    public static string FromListCategory(string? category) => KeyFor(category);

    /// <summary>名前から内部 id を作る（英数字以外はハイフン）。</summary>
    public static string Slug(string? text)
    {
        var builder = new StringBuilder();
        foreach (var c in (text ?? string.Empty).Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        return builder.ToString().Trim('-');
    }
}

/// <summary>GitHub / GitLab の URL から「ホスト + owner/name」を取り出す。</summary>
public static class HomebrewRepoParser
{
    public static bool TryParse(string? url, out string repo, out HomebrewHost host)
    {
        repo = string.Empty;
        host = HomebrewHost.Other;

        var text = (url ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return false;
        }

        // Markdown のリンク [Yes](https://...) もそのまま受け取る
        var open = text.IndexOf("](", StringComparison.Ordinal);
        if (open >= 0)
        {
            var close = text.IndexOf(')', open + 2);
            if (close > open)
            {
                text = text[(open + 2)..close];
            }
        }

        if (!text.Contains("://", StringComparison.Ordinal) &&
            !text.StartsWith("github.com", StringComparison.OrdinalIgnoreCase) &&
            !text.StartsWith("gitlab.com", StringComparison.OrdinalIgnoreCase))
        {
            // owner/name だけ渡された場合も許容する
            var bare = text.Trim('/').Split('/');
            if (bare.Length == 2 && !bare[0].Contains('.') && !bare[1].Contains('.'))
            {
                repo = $"{bare[0]}/{bare[1]}";
                host = HomebrewHost.GitHub;
                return IsValid(repo);
            }

            return false;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            return false;
        }

        host = uri.Host.ToLowerInvariant() switch
        {
            "github.com" or "www.github.com" => HomebrewHost.GitHub,
            "gitlab.com" or "www.gitlab.com" => HomebrewHost.GitLab,
            _ => HomebrewHost.Other,
        };

        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return false;
        }

        repo = $"{segments[0]}/{segments[1]}";
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            repo = repo[..^4];
        }

        return IsValid(repo);
    }

    public static bool IsValid(string? repo)
    {
        if (string.IsNullOrWhiteSpace(repo))
        {
            return false;
        }

        var parts = repo.Split('/');
        if (parts.Length != 2 || parts[0].Length == 0 || parts[1].Length == 0)
        {
            return false;
        }

        foreach (var part in parts)
        {
            foreach (var c in part)
            {
                if (!char.IsAsciiLetterOrDigit(c) && c != '-' && c != '_' && c != '.')
                {
                    return false;
                }
            }
        }

        return true;
    }
}
