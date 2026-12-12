using System.IO;
using System.Net.Http;
using System.Reflection;
using CivSetup.Core.Homebrew;

namespace CivSetupWizard.Services;

/// <summary>同梱カタログ（メタデータのみ）と、hblist からの一覧更新。</summary>
public static class HomebrewResources
{
    public const string CatalogResourceName = "CivSetupWizard.Homebrew.catalog.json";
    public const string ListUrl = "https://raw.githubusercontent.com/ouncebrew/hblist/main/docs/index.md";

    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CivSetupWizard-ESP32/v0.2.1");
        return client;
    }

    public static string LoadCatalogJson()
    {
        var assembly = typeof(HomebrewResources).Assembly;
        using var stream = assembly.GetManifestResourceStream(CatalogResourceName)
                          ?? throw new InvalidOperationException($"missing resource: {CatalogResourceName}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>同梱カタログを読む。読めなければ空。</summary>
    public static IReadOnlyList<HomebrewApp> LoadCatalog()
    {
        try
        {
            return HomebrewCatalogParser.Parse(LoadCatalogJson()).Apps;
        }
        catch (Exception)
        {
            return Array.Empty<HomebrewApp>();
        }
    }

    /// <summary>
    /// 共有カタログ（同梱＋更新結果）。「5 SD準備」「8 アプリ」
    /// 「10 Express」はすべてこれを見る。
    /// </summary>
    public static IReadOnlyList<HomebrewApp> Catalog
    {
        get
        {
            HomebrewCatalogSession.Initialize(LoadCatalog());
            return HomebrewCatalogSession.Current;
        }
    }

    public sealed record CatalogRefreshResult(bool Ok, int Count, int Added, string? Error);

    /// <summary>
    /// hblist から一覧を取得して共有カタログを更新する。
    /// 失敗しても例外にせず、現在の一覧のまま Ok=false を返す。
    /// </summary>
    public static async Task<CatalogRefreshResult> RefreshCatalogAsync(
        CancellationToken cancellationToken)
    {
        _ = Catalog; // 同梱分で初期化しておく
        try
        {
            var markdown = await FetchListAsync(cancellationToken).ConfigureAwait(false);
            if (markdown is null)
            {
                return new CatalogRefreshResult(
                    false, HomebrewCatalogSession.Current.Count, 0, "HTTP");
            }

            var listed = HomebrewListParser.Parse(markdown);
            var merged = HomebrewCatalogSession.ApplyListed(listed);
            return new CatalogRefreshResult(true, merged.Apps.Count, merged.Added, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new CatalogRefreshResult(
                false, HomebrewCatalogSession.Current.Count, 0, ex.GetType().Name);
        }
    }

    /// <summary>hblist の Markdown を取得する。失敗しても例外にせず null。</summary>
    public static async Task<string?> FetchListAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.GetAsync(ListUrl, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return null;
        }
    }
}
