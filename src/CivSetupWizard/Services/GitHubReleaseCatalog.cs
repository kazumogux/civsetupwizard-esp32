using System.Net.Http;
using CivSetup.Core;
using CivSetup.Core.Downloads;

namespace CivSetupWizard.Services;

/// <summary>
/// GitHub Releases API から Civ-Autoloader / kaiHEN のバージョン一覧を
/// 取得する。結果はアプリ実行中キャッシュし、取得に失敗したら
/// null を返して呼び出し側は内蔵の既知一覧で続ける。
/// </summary>
internal static class GitHubReleaseCatalog
{
    public sealed record Catalog(
        IReadOnlyList<AutoloaderRelease> Autoloader,
        IReadOnlyList<KaihenRelease> Kaihen,
        IReadOnlyDictionary<string, AutoloaderLayout> Layouts,
        (string? Autoloader, string? Kaihen) RemoteDefaultTags);

    private static Catalog? _cached;
    private static Task<Catalog?>? _inFlight;

    public static Task<Catalog?> GetAsync()
    {
        if (_cached is not null)
        {
            return Task.FromResult<Catalog?>(_cached);
        }

        return _inFlight ??= FetchAsync();
    }

    private static async Task<Catalog?> FetchAsync()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                $"CivSetupWizard-ESP32/{AppVersion.Display}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

            var autoloaderJson = await client.GetStringAsync(GitHubReleases.AutoloaderApiUrl)
                .ConfigureAwait(false);
            var kaihenJson = await client.GetStringAsync(GitHubReleases.KaihenApiUrl)
                .ConfigureAwait(false);

            var autoloader = GitHubReleases.ParseAutoloaderReleases(autoloaderJson);
            var kaihenFork = GitHubReleases.ParseKaihenReleases(kaihenJson);

            // 公式 kaiHEN（ouncebrew）は任意取得。届かなくても fork 分で続ける。
            var kaihenOfficial = Array.Empty<KaihenRelease>();
            try
            {
                var officialJson = await client.GetStringAsync(GitHubReleases.KaihenOfficialApiUrl)
                    .ConfigureAwait(false);
                kaihenOfficial = GitHubReleases.ParseKaihenReleases(officialJson).ToArray();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                or System.Text.Json.JsonException)
            {
                // 公式分が届かない場合は fork の一覧だけで続行する。
            }

            var kaihen = GitHubReleases.MergeKaihenReleases(kaihenOfficial, kaihenFork);
            if (autoloader.Count == 0 || kaihen.Count == 0)
            {
                return null;
            }

            // 書き込み配置の定義ファイルは任意。届かなければ内蔵分で続ける。
            // 同じファイルの "default" 節が既定のバージョン選択も持つ。
            var layouts = LayoutCatalog.BuiltIn;
            (string? Autoloader, string? Kaihen) remoteDefault = (null, null);
            try
            {
                var layoutsJson = await client.GetStringAsync(LayoutCatalog.LayoutsUrl)
                    .ConfigureAwait(false);
                remoteDefault = LayoutCatalog.ParseDefaultSelection(layoutsJson);
                var parsed = LayoutCatalog.Parse(layoutsJson);
                if (parsed.Count > 0)
                {
                    var merged = new Dictionary<string, AutoloaderLayout>(
                        LayoutCatalog.BuiltIn, StringComparer.OrdinalIgnoreCase);
                    foreach (var (version, layout) in parsed)
                    {
                        merged[version] = layout;
                    }

                    layouts = merged;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                or System.Text.Json.JsonException)
            {
                // 定義ファイル未配置・未達は内蔵分で続行する。
            }

            _cached = new Catalog(autoloader, kaihen, layouts, remoteDefault);
            return _cached;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
            or System.Text.Json.JsonException)
        {
            return null;
        }
        finally
        {
            _inFlight = null;
        }
    }
}
