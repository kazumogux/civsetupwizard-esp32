namespace CivSetup.Core;

/// <summary>
/// ウィザード内で引き継ぐ Switch の IP アドレス（手入力）。
/// 新方式では S5 で接続先が得られないため、S7 / S8 でユーザーが入力した
/// IP をここに保持し、両画面で共有する。FTP ポート等は HomebrewSession 側。
/// </summary>
public static class ConsoleSession
{
    /// <summary>手入力された IPv4 アドレス。未入力・不正なら null。</summary>
    public static string? Address { get; private set; }

    public static bool HasAddress => Address is not null;

    /// <summary>入力を検証して保持する。不正なら保持を取り消して false。</summary>
    public static bool TrySetAddress(string? input)
    {
        if (EndpointParser.TryParseIPv4(input, out var normalized))
        {
            Address = normalized;
            return true;
        }

        Address = null;
        return false;
    }

    public static void Clear() => Address = null;
}
