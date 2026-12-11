using System.Globalization;

namespace CivSetup.Core.Localization;

/// <summary>ローカライズされたメッセージ（キー + 書式引数）。</summary>
public readonly record struct Msg(string Key, object[] Args)
{
    public static Msg Of(string key) => new(key, Array.Empty<object>());

    public static Msg Of(string key, params object[] args) => new(key, args);
}

/// <summary>
/// 画面に出す文言の唯一の窓口。キーで ja / en / es / zh / pt / ko の辞書を引く。
/// 言語を切り替えると以降の参照がすべて新言語になる。
/// </summary>
public static class L
{
    public static AppLanguage Current { get; private set; } = AppLanguage.Japanese;

    public static void SetLanguage(AppLanguage language) => Current = language;

    public static string T(string key) => Lookup(Current, key);

    public static string F(string key, params object[] args) =>
        string.Format(Current.Culture(), Lookup(Current, key), args);

    public static string Format(Msg message) =>
        message.Args.Length == 0
            ? Lookup(Current, message.Key)
            : string.Format(
                Current.Culture(),
                Lookup(Current, message.Key),
                message.Args.Select(a => a is Msg nested ? Format(nested) : a).ToArray());

    public static string Lookup(AppLanguage language, string key)
    {
        var table = TableFor(language);
        return table.TryGetValue(key, out var value) ? value : $"⟪{key}⟫";
    }

    public static IReadOnlyDictionary<string, string> TableFor(AppLanguage language) => language switch
    {
        AppLanguage.Japanese => Strings.Ja,
        AppLanguage.Spanish => Strings.Es,
        AppLanguage.Chinese => Strings.Zh,
        AppLanguage.Portuguese => Strings.Pt,
        AppLanguage.Korean => Strings.Ko,
        _ => Strings.En,
    };

    public static CultureInfo Culture => Current.Culture();
}
