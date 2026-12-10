using System.Globalization;

namespace CivSetup.Core.Esp32;

/// <summary>
/// OS から渡されたポート名の並べ替え（純粋ロジック）。
/// Windows の "COM10" を文字列順で "COM2" より前にしないよう、番号で比較する。
/// </summary>
public static class SerialPortCatalog
{
    public static IReadOnlyList<string> Order(IEnumerable<string> ports)
    {
        return ports
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => ComNumber(name) is null ? 1 : 0)
            .ThenBy(name => ComNumber(name) ?? int.MaxValue)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>"COM7" から 7 を取り出す。COM 以外は null。</summary>
    public static int? ComNumber(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var text = name.Trim();
        if (!text.StartsWith("COM", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return int.TryParse(text.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>USB シリアル（CH343 など）らしい名前か。表示の補助にだけ使う。</summary>
    public static bool LooksLikeUsbSerial(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var text = name.ToLowerInvariant();
        return text.StartsWith("com", StringComparison.Ordinal)
               || text.Contains("ttyusb", StringComparison.Ordinal)
               || text.Contains("ttyacm", StringComparison.Ordinal)
               || text.Contains("usbserial", StringComparison.Ordinal)
               || text.Contains("wchusbserial", StringComparison.Ordinal);
    }

    /// <summary>
    /// PnP ハードウェア ID / 説明から ESP32-S3 ボードらしさを採点する（純粋ロジック）。
    /// ネイティブ USB（Espressif VID_303A）を最優先し、CH343/CH340/CP210x/FTDI を次点にする。
    /// 情報が無いポートは 0（最後に短い確認だけ試す）。
    /// </summary>
    public static int CandidateScore(string? hardwareId, string? description)
    {
        var id = (hardwareId ?? string.Empty).ToUpperInvariant();
        var desc = (description ?? string.Empty).ToUpperInvariant();
        if (id.Contains("VID_303A") && id.Contains("PID_1001"))
        {
            return 100; // ESP32-S3 ネイティブ USB（USB-JTAG/serial）
        }

        if (id.Contains("VID_303A"))
        {
            return 90; // Espressif の他 PID
        }

        if (desc.Contains("ESP32"))
        {
            return 85;
        }

        if (id.Contains("VID_1A86")) // CH343 / CH340（WCH）
        {
            return 80;
        }

        if (id.Contains("VID_10C4")) // CP210x（Silicon Labs）
        {
            return 70;
        }

        if (id.Contains("VID_0403")) // FTDI
        {
            return 60;
        }

        if (desc.Contains("CH343") || desc.Contains("CH340")
            || desc.Contains("CP210") || desc.Contains("USB-SERIAL")
            || desc.Contains("USB SERIAL"))
        {
            return 50;
        }

        return 0;
    }

    /// <summary>候補をスコア降順、同点は COM 番号順に並べる。</summary>
    public static IReadOnlyList<SerialPortCandidate> RankCandidates(
        IEnumerable<SerialPortCandidate> candidates)
    {
        return candidates
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(c => c.Score).First())
            .OrderByDescending(c => c.Score)
            .ThenBy(c => ComNumber(c.Name) is null ? 1 : 0)
            .ThenBy(c => ComNumber(c.Name) ?? int.MaxValue)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}

/// <summary>ポート候補（名前と、取得できれば PnP ハードウェア ID / 説明）。</summary>
public sealed record SerialPortCandidate(string Name, string? HardwareId = null, string? Description = null)
{
    /// <summary>ESP32-S3 ボードらしい度合い（大きいほど先にチップ確認を試す）。</summary>
    public int Score => SerialPortCatalog.CandidateScore(HardwareId, Description);

    public bool IsLikelyEsp32Board => Score >= 50;
}
