namespace CivSetup.Core.Homebrew;

/// <summary>選んだ asset と、zip から .nro を取り出す必要があるか。</summary>
public sealed record HomebrewAssetSelection(ReleaseAsset Asset, bool IsZip);

/// <summary>
/// リリースの asset から導入するファイルを選ぶ。
/// .nro を直接配っている場合はそれを優先し、無ければ zip を選んで中身から .nro を探す。
/// </summary>
public static class HomebrewAssetSelector
{
    /// <summary>配布物ではない同梱物（デバッグ記号・チェックサム・ソース）は選ばない。</summary>
    private static readonly string[] ExcludedMarkers =
    [
        "debug",
        "symbol",
        "sha256",
        "checksum",
        "source",
        "-src",
        "src.",
    ];

    public static HomebrewAssetSelection? Select(ReleaseInfo? release, string? preferredToken = null)
    {
        if (release is null)
        {
            return null;
        }

        var nro = PickAsset(release.Assets, ".nro", preferredToken);
        if (nro is not null)
        {
            return new HomebrewAssetSelection(nro, IsZip: false);
        }

        var zip = PickAsset(release.Assets, ".zip", preferredToken);
        return zip is null ? null : new HomebrewAssetSelection(zip, IsZip: true);
    }

    private static ReleaseAsset? PickAsset(IReadOnlyList<ReleaseAsset> assets, string extension, string? preferredToken)
    {
        var candidates = assets
            .Where(asset => asset.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            .Where(asset => !IsExcluded(asset.Name))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(preferredToken))
        {
            var token = preferredToken.Trim();
            var preferred = candidates
                .Where(asset => asset.Name.Contains(token, StringComparison.OrdinalIgnoreCase))
                .OrderBy(asset => asset.Name.Length)
                .ThenBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (preferred is not null)
            {
                return preferred;
            }
        }

        return candidates
            .OrderBy(asset => asset.Name.Length)
            .ThenBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    public static bool IsExcluded(string? assetName)
    {
        var name = (assetName ?? string.Empty).Trim();
        foreach (var marker in ExcludedMarkers)
        {
            if (name.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsZip(string? fileName) =>
        (fileName ?? string.Empty).EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>zip の中から送る .nro を 1 本選ぶ（浅い階層 → 名前の短い順）。</summary>
    public static string? PickNroEntry(IEnumerable<string>? entryNames)
    {
        if (entryNames is null)
        {
            return null;
        }

        var candidates = entryNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Replace('\\', '/').TrimStart('/'))
            .Where(name => name.EndsWith(".nro", StringComparison.OrdinalIgnoreCase))
            .Where(name => !name.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase))
            .Where(name => !IsExcluded(name))
            .OrderBy(name => name.Count(c => c == '/'))
            .ThenBy(name => name.Length)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return candidates.FirstOrDefault();
    }

    /// <summary>FTP のパスに使えるファイル名にする（ディレクトリは落とす）。</summary>
    public static string? SanitizeFileName(string? name)
    {
        var value = (name ?? string.Empty).Replace('\\', '/');
        var slash = value.LastIndexOf('/');
        if (slash >= 0)
        {
            value = value[(slash + 1)..];
        }

        value = value.Trim();
        if (value.Length == 0 || value is "." or "..")
        {
            return null;
        }

        foreach (var c in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(c, '_');
        }

        // 制御文字も落とす
        var cleaned = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
