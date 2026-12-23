using System.Globalization;

namespace CivSetup.Core.Localization;

public enum AppLanguage
{
    Japanese = 0,
    English = 1,
    Spanish = 2,
    Chinese = 3,
    Portuguese = 4,
    Korean = 5,
}

public static class AppLanguageExtensions
{
    public static string Code(this AppLanguage language) => language switch
    {
        AppLanguage.Japanese => "ja",
        AppLanguage.Spanish => "es",
        AppLanguage.Chinese => "zh",
        AppLanguage.Portuguese => "pt",
        AppLanguage.Korean => "ko",
        _ => "en",
    };

    public static string DisplayName(this AppLanguage language) => language switch
    {
        AppLanguage.Japanese => "日本語",
        AppLanguage.Spanish => "Español",
        AppLanguage.Chinese => "中文",
        AppLanguage.Portuguese => "Português",
        AppLanguage.Korean => "한국어",
        _ => "English",
    };

    public static CultureInfo Culture(this AppLanguage language) =>
        CultureInfo.GetCultureInfo(language switch
        {
            AppLanguage.Japanese => "ja-JP",
            AppLanguage.Spanish => "es-ES",
            AppLanguage.Chinese => "zh-CN",
            AppLanguage.Portuguese => "pt-BR",
            AppLanguage.Korean => "ko-KR",
            _ => "en-US",
        });

    public static AppLanguage? ParseCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var normalized = code.Trim().ToLowerInvariant();
        if (normalized.StartsWith("es-", StringComparison.Ordinal))
        {
            return AppLanguage.Spanish;
        }

        if (normalized.StartsWith("zh-", StringComparison.Ordinal))
        {
            return AppLanguage.Chinese;
        }

        if (normalized.StartsWith("pt-", StringComparison.Ordinal))
        {
            return AppLanguage.Portuguese;
        }

        if (normalized.StartsWith("ko-", StringComparison.Ordinal))
        {
            return AppLanguage.Korean;
        }

        return normalized switch
        {
            "ja" or "ja-jp" or "jp" => AppLanguage.Japanese,
            "en" or "en-us" or "en-gb" => AppLanguage.English,
            "es" or "es-es" or "es-mx" => AppLanguage.Spanish,
            "zh" or "zh-cn" or "zh-hans" or "zh-tw" or "zh-hk" => AppLanguage.Chinese,
            "pt" or "pt-br" or "pt-pt" => AppLanguage.Portuguese,
            "ko" or "ko-kr" => AppLanguage.Korean,
            _ => null,
        };
    }
}

/// <summary>
/// OS の UI 言語から表示言語を決める。
/// Windows では kernel32!GetUserDefaultUILanguage を使い、
/// 取得に失敗した場合は CultureInfo.InstalledUICulture にフォールバックする。
/// </summary>
public static class LanguageDetector
{
    /// <summary>日本語のプライマリ言語 ID（LANG_JAPANESE）。</summary>
    public const int JapanesePrimaryLanguageId = 0x11;

    /// <summary>スペイン語のプライマリ言語 ID（LANG_SPANISH）。</summary>
    public const int SpanishPrimaryLanguageId = 0x0A;

    /// <summary>中国語のプライマリ言語 ID（LANG_CHINESE）。</summary>
    public const int ChinesePrimaryLanguageId = 0x04;

    /// <summary>ポルトガル語のプライマリ言語 ID（LANG_PORTUGUESE）。</summary>
    public const int PortuguesePrimaryLanguageId = 0x16;

    /// <summary>韓国語のプライマリ言語 ID（LANG_KOREAN）。</summary>
    public const int KoreanPrimaryLanguageId = 0x12;

    public static AppLanguage DetectFromOs()
    {
        var fallback = !string.IsNullOrEmpty(CultureInfo.CurrentUICulture.Name)
            ? CultureInfo.CurrentUICulture
            : CultureInfo.InstalledUICulture;
        return Detect(NativeLanguage.TryGetUserDefaultUiLanguage(), fallback);
    }

    /// <summary>アプリ起動時: 保存済みがあれば優先、無ければ OS の UI 言語から判定。</summary>
    public static AppLanguage ResolveForApp(AppLanguage? saved)
    {
        return saved ?? DetectFromOs();
    }

    /// <summary>
    /// 保存済みの設定があればそれを優先し、無ければ OS 判定（テスト用に値を受け取る）。
    /// </summary>
    public static AppLanguage Resolve(AppLanguage? saved, int? uiLanguageId, CultureInfo installedUiCulture)
    {
        return saved ?? Detect(uiLanguageId, installedUiCulture);
    }

    public static AppLanguage Detect(int? uiLanguageId, CultureInfo installedUiCulture)
    {
        if (uiLanguageId is { } id && id > 0)
        {
            return FromLanguageId(id);
        }

        return FromCulture(installedUiCulture);
    }

    /// <summary>CultureInfo から表示言語を決める（対応 6 言語以外は英語）。</summary>
    public static AppLanguage FromCulture(CultureInfo? culture)
    {
        if (culture is null || string.IsNullOrEmpty(culture.Name))
        {
            return AppLanguage.English;
        }

        var byIso = culture.TwoLetterISOLanguageName.ToLowerInvariant() switch
        {
            "ja" => AppLanguage.Japanese,
            "es" => AppLanguage.Spanish,
            "zh" => AppLanguage.Chinese,
            "pt" => AppLanguage.Portuguese,
            "ko" => AppLanguage.Korean,
            "en" => AppLanguage.English,
            _ => (AppLanguage?)null,
        };
        if (byIso is { } matched)
        {
            return matched;
        }

        return FromLanguageId(culture.LCID);
    }

    /// <summary>
    /// 言語 ID の下位 10bit（プライマリ言語）が日本語か。
    /// 0x0411 (ja-JP) / 0x0411 系のサブ言語もすべて日本語として扱う。
    /// </summary>
    public static bool IsJapaneseLanguageId(int languageId)
    {
        return (languageId & 0x3FF) == JapanesePrimaryLanguageId;
    }

    /// <summary>言語 ID のプライマリ言語から表示言語を決める（6 言語以外は英語）。</summary>
    public static AppLanguage FromLanguageId(int languageId)
    {
        return (languageId & 0x3FF) switch
        {
            JapanesePrimaryLanguageId => AppLanguage.Japanese,
            SpanishPrimaryLanguageId => AppLanguage.Spanish,
            ChinesePrimaryLanguageId => AppLanguage.Chinese,
            PortuguesePrimaryLanguageId => AppLanguage.Portuguese,
            KoreanPrimaryLanguageId => AppLanguage.Korean,
            _ => AppLanguage.English,
        };
    }
}

internal static class NativeLanguage
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern ushort GetUserDefaultUILanguage();

    /// <summary>取得できない環境（Linux など）や 0 の場合は null を返す。</summary>
    public static int? TryGetUserDefaultUiLanguage()
    {
        try
        {
            var id = GetUserDefaultUILanguage();
            return id == 0 ? null : id;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
