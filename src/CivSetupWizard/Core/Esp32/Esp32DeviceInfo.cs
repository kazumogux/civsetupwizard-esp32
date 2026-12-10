using System.Buffers.Binary;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Esp32;

/// <summary>接続先のチップ種別。今回の対象は ESP32-S3（N16R8）だけ。</summary>
public enum Esp32Chip
{
    Unknown = 0,
    Esp32S3 = 1,
    Other = 2,
}

/// <summary>ESP32-S3 ROM の GET_SECURITY_INFO（0x14）応答。</summary>
public sealed record Esp32SecurityInfo(uint Flags, uint ChipId, uint ApiVersion, byte FlashCryptCount)
{
    public Esp32Chip Chip => ChipId == Esp32Protocol.Esp32S3ChipId ? Esp32Chip.Esp32S3 : Esp32Chip.Other;

    /// <summary>応答 20 バイトを解釈する。短すぎる場合は null。</summary>
    public static Esp32SecurityInfo? Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < Esp32Protocol.SecurityInfoLength)
        {
            return null;
        }

        var flags = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        var cryptCount = payload[4];
        // 5..11: key purposes（使わない）
        var chipId = BinaryPrimitives.ReadUInt32LittleEndian(payload[12..]);
        var apiVersion = BinaryPrimitives.ReadUInt32LittleEndian(payload[16..]);
        return new Esp32SecurityInfo(flags, chipId, apiVersion, cryptCount);
    }
}

/// <summary>SPI flash の RDID（0x9F）結果。</summary>
public sealed record Esp32FlashId(byte Manufacturer, byte MemoryType, byte Capacity)
{
    // RDID レジスタ値は esptool と同じく下位バイトが manufacturer、
    // 中位が memory type、上位が capacity（例: 0x184046 = 容量 0x18 = 16MB）。
    public uint RawId => ((uint)Capacity << 16) | ((uint)MemoryType << 8) | Manufacturer;

    public string Hex => $"0x{RawId:X6}";

    /// <summary>容量バイト（JEDEC の capacity コード）から実サイズを引く。不明なら null。</summary>
    public long? SizeBytes => Esp32Protocol.FlashSizes.TryGetValue(Capacity, out var size) ? size : null;

    public static Esp32FlashId? Parse(uint value) =>
        new((byte)value, (byte)(value >> 8), (byte)(value >> 16));
}

/// <summary>検出結果（画面に出す情報をまとめたもの）。</summary>
public sealed record Esp32DeviceInfo(Esp32SecurityInfo Security, Esp32FlashId Flash)
{
    public Esp32Chip Chip => Security.Chip;

    public long? FlashSizeBytes => Flash.SizeBytes;

    public bool IsEsp32S3 => Chip == Esp32Chip.Esp32S3;

    public bool IsSixteenMegabytes => FlashSizeBytes == 16L * 1024 * 1024;

    /// <summary>画面表示用のチップ名。</summary>
    public string ChipName => IsEsp32S3 ? "ESP32-S3" : L.F("esp.chipOther", Security.ChipId);

    /// <summary>画面表示用の flash 容量。</summary>
    public string FlashSizeText => FlashSizeBytes is { } size
        ? ReleaseSource.FormatBytes(size)
        : L.F("esp.flashUnknownShort", Flash.Hex);
}
