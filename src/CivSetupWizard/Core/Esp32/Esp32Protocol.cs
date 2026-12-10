using System.Buffers.Binary;

namespace CivSetup.Core.Esp32;

/// <summary>
/// ESP32-S3 の ROM シリアルブートローダー（いわゆる esptool の通信仕様）で使う定数。
/// 値は esptool 4.12 / 5.x の ESP32S3ROM と ESP-IDF の "Serial Protocol" に合わせている。
/// </summary>
public static class Esp32Protocol
{
    // SLIP
    public const byte SlipEnd = 0xC0;
    public const byte SlipEsc = 0xDB;
    public const byte SlipEscEnd = 0xDC;
    public const byte SlipEscEsc = 0xDD;

    // パケット種別
    public const byte DirectionRequest = 0x00;
    public const byte DirectionResponse = 0x01;
    public const byte ChecksumSeed = 0xEF;

    // コマンド
    public const byte OpFlashBegin = 0x02;
    public const byte OpFlashData = 0x03;
    public const byte OpFlashEnd = 0x04;
    public const byte OpSync = 0x08;
    public const byte OpWriteReg = 0x09;
    public const byte OpReadReg = 0x0A;
    public const byte OpSpiSetParams = 0x0B;
    public const byte OpSpiAttach = 0x0D;
    public const byte OpChangeBaud = 0x0F;
    public const byte OpFlashMd5 = 0x13;
    public const byte OpGetSecurityInfo = 0x14;

    // レジスタ
    public const uint ChipDetectMagicRegister = 0x4000_1000;
    public const uint SpiRegisterBase = 0x6000_2000;

    // ESP32-S3 の flash 書き込み単位（4 KB セクタ）。
    // ROM ブートローダーの FLASH_WRITE_SIZE は 0x400（1 KB）。
    // 16 KB はスタブローダー用で、ROM に渡すと FLASH_BEGIN が
    // 0x05（invalid message）で拒否される（esptool loader.py 準拠）。
    public const int FlashSectorSize = 0x1000;
    public const int FlashBlockSize = 0x400;
    public const int SecurityInfoLength = 20;
    public const int Esp32S3ChipId = 9;

    /// <summary>flash の RDID（0x9F）で読む 24 ビット ID を capacity バイト（id &gt;&gt; 16）で引く表。</summary>
    public static readonly IReadOnlyDictionary<byte, long> FlashSizes = new Dictionary<byte, long>
    {
        [0x12] = 256 * 1024,
        [0x13] = 512 * 1024,
        [0x14] = 1024 * 1024,
        [0x15] = 2 * 1024 * 1024,
        [0x16] = 4 * 1024 * 1024,
        [0x17] = 8 * 1024 * 1024,
        [0x18] = 16 * 1024 * 1024,
        [0x19] = 32 * 1024 * 1024,
        [0x1A] = 64 * 1024 * 1024,
        [0x1B] = 128 * 1024 * 1024,
        [0x1C] = 256 * 1024 * 1024,
        [0x20] = 64 * 1024 * 1024,
        [0x21] = 128 * 1024 * 1024,
        [0x22] = 256 * 1024 * 1024,
        [0x32] = 256 * 1024,
        [0x33] = 512 * 1024,
        [0x34] = 1024 * 1024,
        [0x35] = 2 * 1024 * 1024,
        [0x36] = 4 * 1024 * 1024,
        [0x37] = 8 * 1024 * 1024,
        [0x38] = 16 * 1024 * 1024,
        [0x39] = 32 * 1024 * 1024,
        [0x3A] = 64 * 1024 * 1024,
    };
}

/// <summary>SLIP の組み立てと、受信バイト列からのパケット切り出し。</summary>
public static class SlipCodec
{
    /// <summary>0xC0 … 0xC0 で囲み、0xC0 / 0xDB をエスケープしたフレームを作る。</summary>
    public static byte[] Encode(ReadOnlySpan<byte> packet)
    {
        var output = new List<byte>(packet.Length + 8) { Esp32Protocol.SlipEnd };
        foreach (var value in packet)
        {
            switch (value)
            {
                case Esp32Protocol.SlipEnd:
                    output.Add(Esp32Protocol.SlipEsc);
                    output.Add(Esp32Protocol.SlipEscEnd);
                    break;
                case Esp32Protocol.SlipEsc:
                    output.Add(Esp32Protocol.SlipEsc);
                    output.Add(Esp32Protocol.SlipEscEsc);
                    break;
                default:
                    output.Add(value);
                    break;
            }
        }

        output.Add(Esp32Protocol.SlipEnd);
        return output.ToArray();
    }

    /// <summary>1 パケット分をデコードする（エスケープ解除）。</summary>
    public static byte[] Decode(ReadOnlySpan<byte> framed)
    {
        var output = new List<byte>(framed.Length);
        for (var i = 0; i < framed.Length; i++)
        {
            var value = framed[i];
            if (value != Esp32Protocol.SlipEsc)
            {
                output.Add(value);
                continue;
            }

            if (i + 1 >= framed.Length)
            {
                break;
            }

            output.Add(framed[++i] switch
            {
                Esp32Protocol.SlipEscEnd => Esp32Protocol.SlipEnd,
                Esp32Protocol.SlipEscEsc => Esp32Protocol.SlipEsc,
                var other => other,
            });
        }

        return output.ToArray();
    }
}

/// <summary>
/// 受信ストリームから 0xC0 区切りの SLIP パケットを取り出す。
/// 1 バイトずつ Feed し、パケットが完成したら TryTake で取り出す。
/// </summary>
public sealed class SlipDecoder
{
    private readonly List<byte> _current = new(64);
    private readonly Queue<byte[]> _completed = new();

    /// <summary>1 バイト取り込む。パケットが完成したら true。</summary>
    public bool Feed(byte value)
    {
        if (value != Esp32Protocol.SlipEnd)
        {
            _current.Add(value);
            return false;
        }

        if (_current.Count == 0)
        {
            // 連続する区切り（フレーム間のゴミ）は無視する。
            return false;
        }

        _completed.Enqueue(SlipCodec.Decode(_current.ToArray()));
        _current.Clear();
        return true;
    }

    public byte[]? TryTake() => _completed.Count > 0 ? _completed.Dequeue() : null;

    public void Reset()
    {
        _current.Clear();
        _completed.Clear();
    }
}

/// <summary>コマンドパケットの組み立てと、応答パケットの解釈。</summary>
public static class Esp32Packet
{
    /// <summary>要求パケット（方向 0x00）。checksum は FLASH_DATA 以外 0（esptool と同じ）。</summary>
    public static byte[] BuildRequest(byte op, ReadOnlySpan<byte> data, uint checksum = 0)
    {
        var packet = new byte[8 + data.Length];
        packet[0] = Esp32Protocol.DirectionRequest;
        packet[1] = op;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(2), (ushort)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), checksum);
        data.CopyTo(packet.AsSpan(8));
        return packet;
    }

    /// <summary>ROM の XOR チェックサム（0xEF を初期値にする）。</summary>
    public static uint Checksum(ReadOnlySpan<byte> data)
    {
        var state = (uint)Esp32Protocol.ChecksumSeed;
        foreach (var value in data)
        {
            state ^= value;
        }

        return state;
    }

    /// <summary>
    /// 応答パケットを解釈する。ヘッダが短い・方向が違う場合は null。
    /// data は size バイトぶんだけ切り出す（ステータス 2 バイトを含む）。
    /// </summary>
    public static Esp32Response? ParseResponse(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 8 || packet[0] != Esp32Protocol.DirectionResponse)
        {
            return null;
        }

        var op = packet[1];
        var size = BinaryPrimitives.ReadUInt16LittleEndian(packet[2..]);
        var value = BinaryPrimitives.ReadUInt32LittleEndian(packet[4..]);
        if (packet.Length < 8 + size)
        {
            return null;
        }

        return new Esp32Response(op, value, packet.Slice(8, size).ToArray());
    }
}
/// <summary>
/// 応答パケット。Data の末尾 2 バイトはステータス（0x00 0x00 で成功）。
/// 本体の長さはコマンドごとに違うため、切り出しは呼び出し側が行う。
/// </summary>
public sealed record Esp32Response(byte Op, uint Value, byte[] Data);
