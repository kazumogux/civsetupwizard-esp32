namespace CivSetup.Core.Esp32;

/// <summary>ESP32 イメージのヘッダー検証と SHA-256 計算（純粋ロジック）。</summary>
public static class FirmwareImageChecks
{
    public const byte ImageMagic = 0xE9;
    public const int Esp32S3ChipId = Esp32Protocol.Esp32S3ChipId;
    public const int FlashSize16MbCode = 4;

    public enum HeaderStatus
    {
        Ok = 0,
        TooShort = 1,
        BadMagic = 2,
        WrongChip = 3,
        WrongFlashSize = 4,
    }

    /// <summary>
    /// ESP32 イメージヘッダー（8 バイト + 拡張ヘッダー）を確認する。
    /// bit3 の上位ニブルが flash サイズ（4 = 16 MB）、offset 12 がチップ ID。
    /// </summary>
    public static HeaderStatus CheckHeader(ReadOnlySpan<byte> image)
    {
        if (image.Length < 16)
        {
            return HeaderStatus.TooShort;
        }

        if (image[0] != ImageMagic)
        {
            return HeaderStatus.BadMagic;
        }

        var flashSize = (image[3] >> 4) & 0x0F;
        if (flashSize != FlashSize16MbCode)
        {
            return HeaderStatus.WrongFlashSize;
        }

        var chipId = (ushort)(image[12] | (image[13] << 8));
        return chipId == Esp32S3ChipId ? HeaderStatus.Ok : HeaderStatus.WrongChip;
    }

    public static string Sha256Hex(ReadOnlySpan<byte> data) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)).ToLowerInvariant();

    public static string Sha256Hex(Stream stream)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    public static string Sha256Hex(string path)
    {
        using var stream = File.OpenRead(path);
        return Sha256Hex(stream);
    }

    /// <summary>大文字小文字を無視して SHA-256 を比較する。</summary>
    public static bool Matches(string expected, string actual) =>
        string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
}
