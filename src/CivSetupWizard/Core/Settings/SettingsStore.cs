using System.Text.Json;
using CivSetup.Core.Downloads;
using CivSetup.Core.Localization;
using CivSetup.Core.ExFat;
using CivSetup.Core.Placement;

namespace CivSetup.Core.Settings;

public sealed record AppSettings(AppLanguage Language)
{
    public static AppSettings Default => new(AppLanguage.Japanese);
}

/// <summary>
/// 表示言語と prod.keys のパス（パスだけ。鍵の中身は書かない）の保存先
/// （既定: %APPDATA%\CivSetupWizard\settings.json）。
/// 壊れたファイルや不明な値は「未設定」として扱い、例外は投げない。
/// </summary>
public sealed class SettingsStore
{
    public const string FileName = "settings.json";
    private const string LanguageProperty = "language";
    private const string ProdKeysPathProperty = "prodKeysPath";
    private const string PlacementRouteProperty = "placementRoute";
    private const string VersionSetProperty = "versionSet";
    private const string AutoloaderVersionProperty = "autoloaderVersion";
    private const string KaihenVersionProperty = "kaihenVersion";
    private const string Nx1FirmwarePathProperty = "nx1FirmwarePath";
    private const string Nx2FirmwarePathProperty = "nx2FirmwarePath";
    private const string ExFatInstallerPlacedProperty = "exFatInstallerPlaced";
    private const string PlacedCompanionsProperty = "placedCompanions";
    private const string PlacedFilesProperty = "placedFiles";
    private const string UiScaleProperty = "uiScale";

    public SettingsStore(string filePath, string? legacyFilePath = null)
    {
        FilePath = filePath;
        LegacyFilePath = legacyFilePath;
    }

    public string FilePath { get; }

    /// <summary>旧保存先（%LOCALAPPDATA% 側）。新保存先が無いときの読み込みフォールバック。</summary>
    public string? LegacyFilePath { get; }

    /// <summary>
    /// 既定保存先は %APPDATA%\CivSetupWizard\settings.json（Roaming。
    /// nx2-esp32-updater と同じ方式）。旧 %LOCALAPPDATA% 側は移行用に読むだけ。
    /// </summary>
    public static SettingsStore CreateDefault()
    {
        var baseDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "CivSetupWizard");
        var legacyDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CivSetupWizard");
        return new SettingsStore(
            Path.Combine(baseDir, FileName),
            Path.Combine(legacyDir, FileName));
    }

    private string? ReadExistingJson()
    {
        if (File.Exists(FilePath))
        {
            return File.ReadAllText(FilePath);
        }

        return LegacyFilePath is not null && File.Exists(LegacyFilePath)
            ? File.ReadAllText(LegacyFilePath)
            : null;
    }

    /// <summary>保存済みの言語。未保存・読めない・不明な値なら null。</summary>
    public AppLanguage? LoadLanguage()
    {
        try
        {
            return ParseLanguage(ReadExistingJson());
        }
        catch (Exception)
        {
            return null;
        }
    }

    public bool TrySaveLanguage(AppLanguage language, out string? error) =>
        TryUpdate(LanguageProperty, language.Code(), out error);

    /// <summary>保存済みの表示倍率（%）。未保存・不明な値は 100。</summary>
    public int LoadUiScalePercent()
    {
        try
        {
            return UiScale.Parse(ParseStringProperty(ReadExistingJson(), UiScaleProperty));
        }
        catch (Exception)
        {
            return UiScale.DefaultPercent;
        }
    }

    public bool TrySaveUiScalePercent(int percent, out string? error) =>
        TryUpdate(UiScaleProperty, UiScale.Normalize(percent).ToString(), out error);

    public static int ParseUiScalePercent(string? json) =>
        UiScale.Parse(ParseStringProperty(json, UiScaleProperty));

    /// <summary>保存済みの prod.keys パス。未保存・読めないなら null。</summary>
    public string? LoadProdKeysPath()
    {
        try
        {
            return ParseProdKeysPath(ReadExistingJson());
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>prod.keys のパスだけを保存する（鍵の中身は書かない）。</summary>
    public bool TrySaveProdKeysPath(string path, out string? error) =>
        TryUpdate(ProdKeysPathProperty, path, out error);

    public static string? ParseProdKeysPath(string? json) =>
        ParseStringProperty(json, ProdKeysPathProperty);

    /// <summary>保存済みの Switch 1 ファームウェアダンプ（nx1_fw/）のパス。</summary>
    public string? LoadNx1FirmwarePath() => LoadPath(Nx1FirmwarePathProperty);

    public bool TrySaveNx1FirmwarePath(string path, out string? error) =>
        TryUpdate(Nx1FirmwarePathProperty, path, out error);

    /// <summary>保存済みの Switch 2 FW 23.0.1 フォルダのパス。</summary>
    public string? LoadNx2FirmwarePath() => LoadPath(Nx2FirmwarePathProperty);

    public bool TrySaveNx2FirmwarePath(string path, out string? error) =>
        TryUpdate(Nx2FirmwarePathProperty, path, out error);

    private string? LoadPath(string property)
    {
        try
        {
            return ParseStringProperty(ReadExistingJson(), property);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>保存済みの配置経路（SD カード経由 / FTP 経由）。未保存・不明なら null。</summary>
    public PlacementRoute? LoadPlacementRoute()
    {
        try
        {
            return ParsePlacementRoute(ReadExistingJson());
        }
        catch (Exception)
        {
            return null;
        }
    }

    public bool TrySavePlacementRoute(PlacementRoute route, out string? error) =>
        TryUpdate(PlacementRouteProperty, PlacementRoutes.Code(route), out error);

    public static PlacementRoute? ParsePlacementRoute(string? json) =>
        PlacementRoutes.Parse(ParseStringProperty(json, PlacementRouteProperty));

    /// <summary>
    /// 保存済みのバージョン指定（Autoloader / kaiHEN のバージョン文字列）。
    /// 旧形式（versionSet のセット ID）しか無い場合は、そのセットの
    /// バージョンに読み替える。
    /// </summary>
    public (string? Autoloader, string? Kaihen) LoadVersionTags()
    {
        try
        {
            return ParseVersionTags(ReadExistingJson());
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    public bool TrySaveVersionTags(string autoloaderVersion, string kaihenVersion, out string? error)
    {
        if (!TryUpdate(AutoloaderVersionProperty, autoloaderVersion, out error))
        {
            return false;
        }

        return TryUpdate(KaihenVersionProperty, kaihenVersion, out error);
    }

    public static (string? Autoloader, string? Kaihen) ParseVersionTags(string? json)
    {
        var autoloader = ParseStringProperty(json, AutoloaderVersionProperty);
        var kaihen = ParseStringProperty(json, KaihenVersionProperty);
        if (autoloader is null && kaihen is null)
        {
            // 旧形式からの移行: セット ID をそのセットのバージョンに読み替える。
            var set = VersionSets.Find(ParseStringProperty(json, VersionSetProperty));
            if (set is not null)
            {
                return (set.Esp32Package.Version, set.Kaihen.Version);
            }
        }

        return (autoloader, kaihen);
    }

    /// <summary>
    /// SD 配置の記録（インストーラー・付随ファイル・配置ファイル名）。
    /// アプリを閉じても各ページの表示と一致させるため保存する。
    /// 配置成功時のみ書き、選択変更・フォーマット時は消す。
    /// </summary>
    public (bool InstallerPlaced, IReadOnlyList<ExFatCompanionKind> Companions, IReadOnlyList<string> Files)
        LoadPlacementRecord()
    {
        try
        {
            var json = ReadExistingJson();
            var installer = string.Equals(
                ParseStringProperty(json, ExFatInstallerPlacedProperty), "true",
                StringComparison.OrdinalIgnoreCase);
            var companions = ParseCompanions(ParseStringProperty(json, PlacedCompanionsProperty));
            var files = (ParseStringProperty(json, PlacedFilesProperty) ?? string.Empty)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return (installer, companions, files);
        }
        catch (Exception)
        {
            return (false, Array.Empty<ExFatCompanionKind>(), Array.Empty<string>());
        }
    }

    public bool TrySavePlacementRecord(
        bool installerPlaced,
        IEnumerable<ExFatCompanionKind> companions,
        IEnumerable<string> files,
        out string? error)
    {
        if (!TryUpdate(ExFatInstallerPlacedProperty, installerPlaced ? "true" : "false", out error))
        {
            return false;
        }

        if (!TryUpdate(
                PlacedCompanionsProperty,
                string.Join(",", companions.Select(kind => kind.ToString())),
                out error))
        {
            return false;
        }

        return TryUpdate(PlacedFilesProperty, string.Join("\n", files), out error);
    }

    public static IReadOnlyList<ExFatCompanionKind> ParseCompanions(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
        {
            return Array.Empty<ExFatCompanionKind>();
        }

        var result = new List<ExFatCompanionKind>();
        foreach (var part in csv.Split(',', StringSplitOptions.TrimEntries))
        {
            if (Enum.TryParse<ExFatCompanionKind>(part, ignoreCase: true, out var kind) &&
                !result.Contains(kind))
            {
                result.Add(kind);
            }
        }

        return result;
    }

    /// <summary>既存プロパティを保持したまま 1 項目だけ更新する。</summary>
    private bool TryUpdate(string property, string value, out string? error)
    {
        error = null;
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var values = new Dictionary<string, string>();
            var existingJson = ReadExistingJson();
            if (existingJson is not null)
            {
                try
                {
                    using var document = JsonDocument.Parse(existingJson);
                    if (document.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var item in document.RootElement.EnumerateObject())
                        {
                            if (item.Value.ValueKind == JsonValueKind.String)
                            {
                                values[item.Name] = item.Value.GetString() ?? string.Empty;
                            }
                        }
                    }
                }
                catch (JsonException)
                {
                    // 壊れた設定は作り直す。
                }
            }

            values[property] = value;
            var json = JsonSerializer.Serialize(
                values, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string? ParseStringProperty(string? json, string property)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(property, out var value) ||
                value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var text = value.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static AppLanguage? ParseLanguage(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!document.RootElement.TryGetProperty(LanguageProperty, out var value) ||
                value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return AppLanguageExtensions.ParseCode(value.GetString());
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
