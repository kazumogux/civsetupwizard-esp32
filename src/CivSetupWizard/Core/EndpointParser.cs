using System.Net;
using System.Net.Sockets;
using CivSetup.Core.Localization;

namespace CivSetup.Core;

public sealed record EndpointInfo(string Address, int Port)
{
    public string Normalized => $"{Address}:{Port}";
}

/// <summary>コンソール側が表示する「IP:ポート」入力の検証。WinForms 非依存。</summary>
public static class EndpointParser
{
    public static bool TryParse(string? input, out EndpointInfo? endpoint, out Msg? error)
    {
        endpoint = null;
        error = null;

        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            error = Msg.Of("ep.empty");
            return false;
        }

        // 貼り付け時の http:// や末尾スラッシュを許容する
        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            text = text[7..];
        }
        else if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            text = text[8..];
        }

        text = text.TrimEnd('/').Trim();

        // パスが付いていたら落とす（例: 192.168.1.19:1337/index.html）
        var slash = text.IndexOf('/');
        if (slash >= 0)
        {
            text = text[..slash];
        }

        if (text.Count(c => c == ':') != 1)
        {
            error = Msg.Of("ep.format");
            return false;
        }

        var separator = text.LastIndexOf(':');
        var addressText = text[..separator].Trim();
        var portText = text[(separator + 1)..].Trim();

        if (!TryParseIPv4(addressText, out var address))
        {
            error = Msg.Of("ep.ip", addressText);
            return false;
        }

        if (!int.TryParse(portText, out var port) || port < 1 || port > 65535)
        {
            error = Msg.Of("ep.port", portText);
            return false;
        }

        endpoint = new EndpointInfo(address, port);
        return true;
    }

    /// <summary>
    /// IPv4 を厳密に判定する。IPAddress.TryParse は "1" を 0.0.0.1 と解釈するなど緩いため、
    /// ドット区切り 4 桁であることを先に確認する。
    /// </summary>
    public static bool TryParseIPv4(string? text, out string normalized)
    {
        normalized = string.Empty;
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return false;
        }

        var parts = value.Split('.');
        if (parts.Length != 4)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part.Length == 0 || part.Length > 3)
            {
                return false;
            }

            foreach (var c in part)
            {
                if (!char.IsAsciiDigit(c))
                {
                    return false;
                }
            }

            if (!int.TryParse(part, out var octet) || octet < 0 || octet > 255)
            {
                return false;
            }

            // "01" のような先行ゼロは書式エラー扱い（8進と誤解される余地を残さない）
            if (part.Length > 1 && part[0] == '0')
            {
                return false;
            }
        }

        if (!IPAddress.TryParse(value, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        normalized = parsed.ToString();
        return true;
    }
}

/// <summary>90DNS など、画面に出す既定値。</summary>
public static class NetworkDefaults
{
    public const string PrimaryDns = "163.172.141.219";
    public const string SecondaryDns = "207.246.121.077";
}
