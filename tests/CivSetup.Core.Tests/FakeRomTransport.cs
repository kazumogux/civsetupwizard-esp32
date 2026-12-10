using System.Buffers.Binary;
using System.Security.Cryptography;
using CivSetup.Core.Esp32;

namespace CivSetup.Core.Tests;

/// <summary>
/// ESP32-S3 の ROM ブートローダーを模した IEsp32Transport。
/// SLIP パケットを解釈し、SYNC / レジスタ / flash 書き込み / MD5 に応答する。
/// </summary>
internal sealed class FakeRomTransport : IEsp32Transport
{
    private const uint ChipDetectRegister = 0x4000_1000;
    private const uint SpiBase = 0x6000_2000;

    private readonly byte[] _readBuffer = new byte[1 << 20];
    private int _readOffset;
    private int _readLength;
    private readonly SlipDecoder _decoder = new();
    private readonly Dictionary<uint, uint> _registers = new();
    private readonly List<(uint Address, byte[] Data)> _writes = new();

    public FakeRomTransport(uint chipId = 9, uint flashId = 0x1840C8, long flashSize = 16L * 1024 * 1024)
    {
        ChipId = chipId;
        RawFlashId = flashId;
        Flash = new byte[flashSize];
        Array.Fill(Flash, (byte)0xFF);
    }

    public uint ChipId { get; }

    public uint RawFlashId { get; }

    public byte[] Flash { get; }

    public bool IsOpen { get; private set; }

    public int BaudRate { get; private set; } = 115200;

    public bool FailSyncAtFastBaud { get; set; }

    public bool RejectSpiAttach { get; set; }

    public bool BaudChangeReceived { get; private set; }

    public bool FlashBeginReceived { get; private set; }

    public int FlashBeginEraseSize { get; private set; }

    public int FlashBeginBlocks { get; private set; }

    public int FlashBeginBlockSize { get; private set; }

    public List<(int EraseSize, int Blocks, int BlockSize, int Offset)> FlashBegins { get; } = new();

    public bool FlashEndReceived { get; private set; }

    public bool SpiAttached { get; private set; }

    public bool SpiParametersSet { get; private set; }

    public IReadOnlyList<(uint Address, byte[] Data)> Writes => _writes;

    public int Md5Requests { get; private set; }

    public void Open() => IsOpen = true;

    public void Close() => IsOpen = false;

    public void EnterBootloader()
    {
        // 何もしない（テストでは常に書き込みモード）。
    }

    public void DiscardBuffers()
    {
        _readOffset = 0;
        _readLength = 0;
        _decoder.Reset();
    }

    public void Write(byte[] data)
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException("port is not open");
        }

        foreach (var value in data)
        {
            _decoder.Feed(value);
        }

        while (_decoder.TryTake() is { } packet)
        {
            Handle(packet);
        }
    }

    public int Read(byte[] buffer, int offset, int count, int timeoutMs)
    {
        var available = _readLength - _readOffset;
        if (available <= 0)
        {
            return 0;
        }

        var take = Math.Min(available, count);
        Array.Copy(_readBuffer, _readOffset, buffer, offset, take);
        _readOffset += take;
        return take;
    }

    public void SetBaudRate(int baud) => BaudRate = baud;

    public void Dispose() => IsOpen = false;

    private void Handle(byte[] packet)
    {
        if (packet.Length < 8 || packet[0] != 0x00)
        {
            return;
        }

        var op = packet[1];
        var size = BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2));
        var checksum = BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4));
        if (packet.Length < 8 + size)
        {
            return;
        }

        var data = packet.AsSpan(8, size);

        switch (op)
        {
            case Esp32Protocol.OpSync:
                if (FailSyncAtFastBaud && BaudRate > 115200)
                {
                    return; // 応答しない = 高速側で同期失敗
                }

                Span<byte> sync = stackalloc byte[] { 0x07, 0x07, 0x12, 0x20, 0, 0, 0, 0 };
                Respond(op, 0, sync);
                return;

            case Esp32Protocol.OpGetSecurityInfo:
            {
                var info = new byte[20];
                BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(0), 0);
                info[4] = 0;
                BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(12), ChipId);
                BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(16), 0x0102);
                Respond(op, 0, info);
                return;
            }

            case Esp32Protocol.OpSpiAttach:
                if (RejectSpiAttach)
                {
                    Respond(op, 0, new byte[] { 0x05, 0x00 });
                    return;
                }

                SpiAttached = true;
                RespondOk(op);
                return;

            case Esp32Protocol.OpSpiSetParams:
                SpiParametersSet = true;
                RespondOk(op);
                return;

            case Esp32Protocol.OpChangeBaud:
                BaudChangeReceived = true;
                RespondOk(op);
                return;

            case Esp32Protocol.OpReadReg:
            {
                var address = BinaryPrimitives.ReadUInt32LittleEndian(data);
                var value = ReadRegisterValue(address);
                Respond(op, value, ReadOnlySpan<byte>.Empty);
                return;
            }

            case Esp32Protocol.OpWriteReg:
            {
                var address = BinaryPrimitives.ReadUInt32LittleEndian(data);
                var value = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
                _registers[address] = value;
                RespondOk(op);
                return;
            }

            case Esp32Protocol.OpFlashBegin:
            {
                FlashBeginEraseSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
                FlashBeginBlocks = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
                FlashBeginBlockSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
                var offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
                FlashBegins.Add((FlashBeginEraseSize, FlashBeginBlocks, FlashBeginBlockSize, offset));
                if (FlashBeginBlockSize != Esp32Protocol.FlashBlockSize
                    || FlashBeginBlocks * FlashBeginBlockSize < FlashBeginEraseSize)
                {
                    // 実 ROM と同じく invalid message で拒否する。
                    Respond(op, 0, new byte[] { 0x01, 0x05 });
                    return;
                }

                _writesOffset = offset;
                var erase = Math.Min(FlashBeginEraseSize, Flash.Length - offset);
                Array.Fill(Flash, (byte)0xFF, offset, Math.Max(0, erase));
                FlashBeginReceived = true;
                RespondOk(op);
                return;
            }

            case Esp32Protocol.OpFlashData:
            {
                var blockSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
                var seq = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
                var block = data[16..];
                if (block.Length != blockSize || Esp32Packet.Checksum(block) != checksum)
                {
                    Respond(op, 0, new byte[] { 0x03, 0x00 }); // checksum error
                    return;
                }

                var address = _writesOffset + seq * FlashBeginBlockSize;
                if (address + block.Length <= Flash.Length)
                {
                    block.CopyTo(Flash.AsSpan(address));
                    _writes.Add(((uint)address, block.ToArray()));
                }

                RespondOk(op);
                return;
            }

            case Esp32Protocol.OpFlashEnd:
                FlashEndReceived = true;
                RespondOk(op);
                return;

            case Esp32Protocol.OpFlashMd5:
            {
                Md5Requests++;
                var address = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
                var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
                var hash = Convert.ToHexString(MD5.HashData(Flash.AsSpan(address, length))).ToLowerInvariant();
                Respond(op, 0, System.Text.Encoding.ASCII.GetBytes(hash));
                return;
            }

            default:
                Respond(op, 0, new byte[] { 0x01, 0x00 });
                return;
        }
    }

    private int _writesOffset;

    private uint ReadRegisterValue(uint address)
    {
        if (address == ChipDetectRegister)
        {
            return ChipId;
        }

        if (address == SpiBase + 0x00)
        {
            // SPI_CMD: USR ビットは即座に完了したことにする。
            _registers[address] = 0;
            return 0;
        }

        if (address == SpiBase + 0x58)
        {
            return RawFlashId;
        }

        return _registers.TryGetValue(address, out var value) ? value : 0;
    }

    private void RespondOk(byte op) => Respond(op, 0, ReadOnlySpan<byte>.Empty);

    /// <summary>応答パケットを組み立てて読み取りバッファへ積む。</summary>
    private void Respond(byte op, uint value, ReadOnlySpan<byte> payload)
    {
        var body = new byte[payload.Length + 2];
        payload.CopyTo(body);
        body[^2] = 0x00;
        body[^1] = 0x00;

        var packet = new byte[8 + body.Length];
        packet[0] = 0x01;
        packet[1] = op;
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(2), (ushort)body.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), value);
        body.CopyTo(packet.AsSpan(8));

        var framed = SlipCodec.Encode(packet);
        EnsureCapacity(framed.Length);
        Array.Copy(framed, 0, _readBuffer, _readLength, framed.Length);
        _readLength += framed.Length;
    }

    private void EnsureCapacity(int extra)
    {
        if (_readLength + extra <= _readBuffer.Length)
        {
            return;
        }

        // 読み出し済みを詰めてから、それでも足りなければ捨てる（テスト用途）。
        var remaining = _readLength - _readOffset;
        Array.Copy(_readBuffer, _readOffset, _readBuffer, 0, remaining);
        _readOffset = 0;
        _readLength = remaining;
    }
}
