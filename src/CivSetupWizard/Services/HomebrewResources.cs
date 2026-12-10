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
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CivSetupWizard-ESP32/v0.1.1-pre");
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
