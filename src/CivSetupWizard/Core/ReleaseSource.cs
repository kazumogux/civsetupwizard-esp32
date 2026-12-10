using CivSetup.Core.Localization;

namespace CivSetup.Core;

/// <summary>ダウンロード対象（API 解決結果、または同梱の既知バージョンへのフォールバック）。</summary>
public sealed record ReleaseSource(
    string AssetName,
    string DownloadUrl,
    long ExpectedSize,
    string VersionLabel,
    bool IsFallback)
{
    public string SizeText => ExpectedSize > 0 ? FormatBytes(ExpectedSize) : "-";

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} B" : $"{value:0.0} {units[unit]}";
    }
}

/// <summary>kaiHEN 本体の配布元（自動取得はしない。ブラウザで開くだけ）。</summary>
public static class KaihenCatalog
{
    public const string DistributionUrl = "https://github.com/ouncebrew/kaihen/releases";
}

/// <summary>ダウンロードしたファイルのサイズ検証（破損・HTML エラーページの検知）。</summary>
public static class DownloadVerifier
{
    public sealed record Result(bool Ok, Msg Message);

    public static Result Verify(long expectedSize, long actualSize)
    {
        if (actualSize <= 0)
        {
            return new Result(false, Msg.Of("dl.empty"));
        }

        if (expectedSize <= 0)
        {
            return new Result(true, Msg.Of("dl.skip", ReleaseSource.FormatBytes(actualSize)));
        }

        if (expectedSize != actualSize)
        {
            return new Result(
                false,
                Msg.Of("dl.mismatch", ReleaseSource.FormatBytes(expectedSize), ReleaseSource.FormatBytes(actualSize)));
        }

        return new Result(true, Msg.Of("dl.ok", ReleaseSource.FormatBytes(actualSize)));
    }
}
