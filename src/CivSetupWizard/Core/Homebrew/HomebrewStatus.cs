using System.Globalization;

namespace CivSetup.Core.Homebrew;

/// <summary>その項目をこのツールで入れられるか。</summary>
public enum HomebrewAvailability
{
    /// <summary>GitHub のリリースから取得して FTP で送れる。</summary>
    Installable = 0,

    /// <summary>kaiHEN などに同梱済み（導入不要）。</summary>
    Bundled = 1,

    /// <summary>プラグインは配置先が未確認のため v1 では未対応。</summary>
    PluginUnsupported = 2,

    /// <summary>配布元が GitHub 以外（GitLab など）なので v1 では自動取得しない。</summary>
    ForeignHost = 3,
}

/// <summary>カードに出す状態。</summary>
public sealed record HomebrewState(HomebrewAvailability Availability, bool Installed)
{
    public bool CanInstall => Availability == HomebrewAvailability.Installable;
}

/// <summary>
/// 一覧の各項目の状態を決める。FTP の LIST 結果（sdcard/switch のファイル名）と、
/// このセッションで送った id の集合から「導入済み」を判定する。
/// </summary>
public static class HomebrewStateResolver
{
    public static HomebrewAvailability AvailabilityOf(HomebrewApp app)
    {
        if (app.Bundled)
        {
            return HomebrewAvailability.Bundled;
        }

        if (app.Kind == HomebrewKind.Plugin)
        {
            return HomebrewAvailability.PluginUnsupported;
        }

        if (app.Host != HomebrewHost.GitHub)
        {
            return HomebrewAvailability.ForeignHost;
        }

        return HomebrewAvailability.Installable;
    }

    /// <param name="remoteNames">FTP の sdcard/switch にある名前。未接続なら null。</param>
    /// <param name="installedIds">このセッションで送り終えた id。</param>
    public static HomebrewState Resolve(
        HomebrewApp app,
        IReadOnlyCollection<string>? remoteNames,
        IReadOnlySet<string>? installedIds)
    {
        var availability = AvailabilityOf(app);
        var installed = availability == HomebrewAvailability.Bundled
                        || (installedIds?.Contains(app.Id) ?? false);

        if (!installed && remoteNames is { Count: > 0 })
        {
            installed = MatchesRemote(app, remoteNames);
        }

        return new HomebrewState(availability, installed);
    }

    /// <summary>既存ファイル名に手がかり（id / 名前 / match）が含まれるか。</summary>
    public static bool MatchesRemote(HomebrewApp app, IReadOnlyCollection<string> remoteNames)
    {
        foreach (var name in remoteNames)
        {
            if (string.IsNullOrWhiteSpace(name) ||
                !name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var normalized = Normalize(name);
            foreach (var hint in app.MatchHints())
            {
                var token = Normalize(hint);
                if (token.Length >= 3 && normalized.Contains(token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Normalize(string? text)
    {
        var builder = new System.Text.StringBuilder();
        foreach (var c in (text ?? string.Empty).ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }
}

/// <summary>
/// Switch 上の置き場所。ounceshell の FTP はルートが SD カード直下のこともあるため、
/// 両方を順に試す（どちらも LIST できなければ失敗として扱う）。
/// </summary>
public static class HomebrewRemotePaths
{
    public const string Primary = "sdcard/switch";
    public const string Fallback = "switch";

    public static readonly string[] Candidates = [Primary, Fallback];

    public static string Combine(string directory, string fileName) =>
        $"{directory.TrimEnd('/')}/{fileName}";
}

/// <summary>このセッションの FTP 設定（保存はしない。パスワードをディスクに残さないため）。</summary>
public static class HomebrewSession
{
    public const int DefaultPort = 1337;
    public const string DefaultUser = "anonymous";

    public static int Port { get; set; } = DefaultPort;

    public static string User { get; set; } = DefaultUser;

    /// <summary>既定は空（anonymous）。</summary>
    public static string Password { get; set; } = string.Empty;

    /// <summary>最後に LIST できた置き場所。未接続なら null。</summary>
    public static string? RemoteDirectory { get; private set; }

    /// <summary>最後に取得した sdcard/switch のファイル名。</summary>
    public static IReadOnlyCollection<string>? RemoteNames { get; private set; }

    private static readonly object Gate = new();
    private static readonly HashSet<string> Installed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>このセッションで送り終えた id（スレッド安全のためのコピー）。</summary>
    public static IReadOnlySet<string> InstalledIds
    {
        get
        {
            lock (Gate)
            {
                return new HashSet<string>(Installed, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public static void MarkListed(string directory, IEnumerable<string> names)
    {
        lock (Gate)
        {
            RemoteDirectory = directory;
            RemoteNames = names.ToList();
        }
    }

    public static void MarkInstalled(string appId, string fileName)
    {
        lock (Gate)
        {
            Installed.Add(appId);
            var names = (RemoteNames ?? Array.Empty<string>()).ToList();
            if (!names.Any(existing => string.Equals(existing, fileName, StringComparison.OrdinalIgnoreCase)))
            {
                names.Add(fileName);
            }

            RemoteNames = names;
        }
    }

    public static void ClearListing()
    {
        lock (Gate)
        {
            RemoteDirectory = null;
            RemoteNames = null;
        }
    }

    public static string PortText => Port.ToString(CultureInfo.InvariantCulture);

    public static bool TrySetPort(string? text, out string? error)
    {
        error = null;
        if (!int.TryParse((text ?? string.Empty).Trim(), out var port) || port < 1 || port > 65535)
        {
            error = "port";
            return false;
        }

        Port = port;
        return true;
    }
}
