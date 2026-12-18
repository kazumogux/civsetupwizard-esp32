using System.Buffers.Binary;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Esp32;

/// <summary>
/// ESP32-S3 の ROM ブートローダーとしゃべる最小限のクライアント。
/// esptool 4.12 の write_flash（--no-stub）と同じ順序で、
/// 同期 → チップ情報 → SPI アタッチ → flash ID → パラメータ → 0x0 から書き込み → MD5 照合 を行う。
/// スタブは使わない（exploit ではありません。Espressif の ROM コマンドだけを使います）。
/// </summary>
public sealed class Esp32BootloaderClient
{
    private const int CommandTimeoutMs = 2_000;
    private const int BlockTimeoutMs = 15_000;
    private const int Md5TimeoutMs = 180_000;
    private const long EraseBaseTimeoutMs = 60_000;
    private const long EraseTimeoutPerByteMs = 30_000; // 1 MB あたり 30 秒

    private static readonly byte[] SyncPayload = BuildSyncPayload();

    private readonly IEsp32Transport _transport;
    private readonly SlipDecoder _decoder = new();
    private readonly Action<Msg>? _log;

    public Esp32BootloaderClient(IEsp32Transport transport, Action<Msg>? log = null)
    {
        _transport = transport;
        _log = log;
    }

    /// <summary>書き込み時のボーレート。対応していない場合は 115200 のまま続行する。</summary>
    public int FastBaudRate { get; set; } = 921600;

    public int InitialBaudRate { get; set; } = 115200;

    public bool IsFastBaud { get; private set; }

    public Esp32DeviceInfo? Device { get; private set; }

    /// <summary>
    /// ポートを開いて書き込みモードに入り、チップと flash を確認する。
    /// 自動リセットで応答が無い場合は waitingCallback で案内を出し、
    /// 利用者が BOOT + RST を押すまでしばらく同期を試し続ける。
    /// </summary>
    public Esp32DeviceInfo Connect(Action<Msg>? waitingCallback, CancellationToken cancellationToken) =>
        ConnectCore(waitingCallback, cancellationToken, probe: false);

    /// <summary>
    /// ポート自動選択用の短いチップ確認。同期できなければすぐ諦め、
    /// ボーレート変更や flash パラメータ設定はしない（他デバイスへの影響を最小化）。
    /// </summary>
    public Esp32DeviceInfo ConnectProbe(CancellationToken cancellationToken) =>
        ConnectCore(null, cancellationToken, probe: true);

    private Esp32DeviceInfo ConnectCore(
        Action<Msg>? waitingCallback, CancellationToken cancellationToken, bool probe)
    {
        _transport.Open();
        _transport.SetBaudRate(InitialBaudRate);
        _transport.DiscardBuffers();
        _transport.EnterBootloader();

        if (!TrySync(3, 400, cancellationToken))
        {
            if (probe)
            {
                // 候補ポートを順に試すため、ここでは長く待たない。
                if (!TrySync(4, 300, cancellationToken))
                {
                    throw new Esp32Exception(
                        Msg.Of("esp.noResponse"),
                        "no SYNC response on probe (device may not be in download mode)");
                }
            }
            else
            {
                waitingCallback?.Invoke(Msg.Of("esp.waitingBoot"));
                // 案内バナーの表示に合わせ、約15秒間は同期を試し続ける。
                if (!TrySync(28, 500, cancellationToken))
                {
                    throw new Esp32Exception(
                        Msg.Of("esp.noResponse"),
                        "no SYNC response (device may not be in download mode)");
                }
            }
        }

        var security = ReadSecurityInfo(cancellationToken);
        if (security is null)
        {
            throw new Esp32Exception(Msg.Of("esp.securityInfo"), "GET_SECURITY_INFO payload was too short");
        }

        if (security.Chip != Esp32Chip.Esp32S3)
        {
            throw new Esp32Exception(
                Msg.Of("esp.notS3", security.ChipId),
                $"chip id {security.ChipId}");
        }

        SpiAttach(cancellationToken);
        var flash = ReadFlashId(cancellationToken);
        Device = new Esp32DeviceInfo(security, flash);

        if (flash.SizeBytes is null)
        {
            _log?.Invoke(Msg.Of("esp.flashUnknown", flash.Hex));
        }
        else if (!probe && !Device.IsSixteenMegabytes)
        {
            throw new Esp32Exception(
                Msg.Of("esp.flashNot16", Device.FlashSizeText),
                $"flash id {flash.Hex} size {flash.SizeBytes}");
        }

        if (!probe)
        {
            SetFlashParameters(flash.SizeBytes ?? 16L * 1024 * 1024, cancellationToken);
            TryFastBaud(cancellationToken);
        }

        return Device;
    }

    /// <summary>
    /// ギャップ領域を消去する。ROM ローダーには ERASE_REGION（スタブ専用）が
    /// 無いため、esptool ROM 準拠の FLASH_BEGIN（消去サイズ=範囲サイズ、
    /// 1 KB ブロック）で範囲全体を消去し、続けて全ブロックを 0xFF で
    /// 書き込む。これで古いブロブ残留も確実に消える。
    /// </summary>
    public void EraseRange(
        long offset,
        long size,
        CancellationToken cancellationToken,
        IProgress<Esp32FlashProgress>? progress = null)
    {
        if (size <= 0)
        {
            return;
        }

        var plan = Esp32FlashPlan.Create(size, offset);
        FlashBegin(plan, cancellationToken);

        var block = new byte[plan.BlockSize];
        block.AsSpan().Fill(0xFF);
        var payload = new byte[16 + plan.BlockSize];
        block.CopyTo(payload.AsSpan(16));
        for (var index = 0; index < plan.BlockCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)block.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), (uint)index);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), 0);
            Execute(
                Esp32Protocol.OpFlashData,
                payload,
                0,
                BlockTimeoutMs,
                cancellationToken,
                Esp32Packet.Checksum(block));
            progress?.Report(new Esp32FlashProgress(index + 1, plan.BlockCount));
        }
    }

    private void FlashBegin(Esp32FlashPlan plan, CancellationToken cancellationToken)
    {
        var begin = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(begin, (uint)plan.EraseSize);
        BinaryPrimitives.WriteUInt32LittleEndian(begin.AsSpan(4), (uint)plan.BlockCount);
        BinaryPrimitives.WriteUInt32LittleEndian(begin.AsSpan(8), (uint)plan.BlockSize);
        BinaryPrimitives.WriteUInt32LittleEndian(begin.AsSpan(12), (uint)plan.Offset);
        BinaryPrimitives.WriteUInt32LittleEndian(begin.AsSpan(16), 0); // 暗号化なし

        var eraseTimeout = (int)(EraseBaseTimeoutMs + plan.ImageSize * EraseTimeoutPerByteMs / (1024 * 1024));
        Execute(Esp32Protocol.OpFlashBegin, begin, 0, eraseTimeout, cancellationToken);
    }

    /// <summary>画像を offset から書き込む（書き込み前にその領域を消去する）。</summary>
    public void WriteImage(
        byte[] image,
        long offset,
        IProgress<Esp32FlashProgress>? progress,
        CancellationToken cancellationToken)
    {
        var plan = Esp32FlashPlan.Create(image.LongLength, offset);
        FlashBegin(plan, cancellationToken);

        var payload = new byte[16 + plan.BlockSize];
        for (var index = 0; index < plan.BlockCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var block = plan.BuildBlock(image, index);
            BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)block.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), (uint)index);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), 0);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), 0);
            block.CopyTo(payload.AsSpan(16));

            Execute(
                Esp32Protocol.OpFlashData,
                payload,
                0,
                BlockTimeoutMs,
                cancellationToken,
                Esp32Packet.Checksum(block));

            progress?.Report(new Esp32FlashProgress(index + 1, plan.BlockCount));
        }

    }

    /// <summary>
    /// FLASH_END(0) で書き込みモードを抜けてチップを再起動する。
    /// MD5 照合より後に呼ぶこと（先に再起動すると照合できない）。
    /// </summary>
    public void FinishFlashing(CancellationToken cancellationToken)
    {
        try
        {
            Execute(Esp32Protocol.OpFlashEnd, new byte[4], 0, 1_500, cancellationToken);
        }
        catch (Esp32Exception)
        {
            // 再起動で応答が途切れるのは正常。
        }
    }

    /// <summary>書き込んだ領域の MD5 をチップ側で計算し、期待値と比較する。</summary>
    public bool VerifyMd5(long offset, long size, string expectedLowerHex, CancellationToken cancellationToken)
    {
        var payload = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)offset);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), (uint)size);
        var response = Execute(Esp32Protocol.OpFlashMd5, payload, 32, Md5TimeoutMs, cancellationToken);
        var actual = System.Text.Encoding.ASCII.GetString(response.Data, 0, 32).Trim('\0', ' ');
        var matches = string.Equals(actual, expectedLowerHex, StringComparison.OrdinalIgnoreCase);
        if (!matches)
        {
            _log?.Invoke(Msg.Of("esp.md5Detail", actual, expectedLowerHex));
        }

        return matches;
    }

    private static byte[] BuildSyncPayload()
    {
        var payload = new byte[36];
        payload[0] = 0x07;
        payload[1] = 0x07;
        payload[2] = 0x12;
        payload[3] = 0x20;
        payload.AsSpan(4).Fill(0x55);
        return payload;
    }

    private void TryFastBaud(CancellationToken cancellationToken)
    {
        if (FastBaudRate <= InitialBaudRate || FastBaudRate <= 0)
        {
            return;
        }

        try
        {
            var payload = new byte[8];
            BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)FastBaudRate);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), 0);

            // 応答は旧ボーレートで返る。届かなくても切替自体は起きるので待ち切らない。
            try
            {
                Execute(Esp32Protocol.OpChangeBaud, payload, 0, 1_000, cancellationToken);
            }
            catch (Esp32Exception)
            {
                // 応答なしは許容する。
            }

            Thread.Sleep(50);
            _transport.SetBaudRate(FastBaudRate);
            _transport.DiscardBuffers();
            if (TrySync(2, 500, cancellationToken))
            {
                IsFastBaud = true;
                _log?.Invoke(Msg.Of("esp.baudOk", FastBaudRate));
                return;
            }
        }
        catch (Esp32Exception)
        {
            // 下のフォールバックへ。
        }

        _transport.SetBaudRate(InitialBaudRate);
        _transport.DiscardBuffers();
        if (!TrySync(5, 500, cancellationToken))
        {
            throw new Esp32Exception(Msg.Of("esp.baudFallbackFailed"), "lost SYNC after baud fallback");
        }

        IsFastBaud = false;
        _log?.Invoke(Msg.Of("esp.baudFallback", FastBaudRate, InitialBaudRate));
    }

    private void SpiAttach(CancellationToken cancellationToken)
    {
        // esptool と同じく、ROM では 4 バイト + 予約 4 バイトを送る。
        Execute(Esp32Protocol.OpSpiAttach, new byte[8], 0, CommandTimeoutMs, cancellationToken);
    }

    private void SetFlashParameters(long size, CancellationToken cancellationToken)
    {
        var payload = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 0);                        // fl_id
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), (uint)size);      // total_size
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), 64 * 1024);       // block
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), 4 * 1024);       // sector
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(16), 256);            // page
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(20), 0xFFFF);         // status mask
        Execute(Esp32Protocol.OpSpiSetParams, payload, 0, CommandTimeoutMs, cancellationToken);
    }

    private Esp32SecurityInfo? ReadSecurityInfo(CancellationToken cancellationToken)
    {
        var response = Execute(Esp32Protocol.OpGetSecurityInfo, ReadOnlySpan<byte>.Empty, Esp32Protocol.SecurityInfoLength, CommandTimeoutMs, cancellationToken);
        return Esp32SecurityInfo.Parse(response.Data.AsSpan(0, Esp32Protocol.SecurityInfoLength));
    }

    /// <summary>SPI フラッシュの RDID（0x9F）を、ROM のレジスタ操作で読む（esptool と同じ手順）。</summary>
    private Esp32FlashId ReadFlashId(CancellationToken cancellationToken)
    {
        const uint baseAddress = Esp32Protocol.SpiRegisterBase;
        const uint cmdRegister = baseAddress + 0x00;
        const uint addressRegister = baseAddress + 0x04;
        const uint usrRegister = baseAddress + 0x18;
        const uint usr2Register = baseAddress + 0x20;
        const uint misoLengthRegister = baseAddress + 0x28;
        const uint w0Register = baseAddress + 0x58;
        const uint usrCommandBit = 1u << 31;
        const uint usrMisoBit = 1u << 28;
        const uint cmdUsrBit = 1u << 18;

        var oldUsr = ReadRegister(usrRegister, cancellationToken);
        var oldUsr2 = ReadRegister(usr2Register, cancellationToken);

        WriteRegister(misoLengthRegister, 24 - 1, cancellationToken);
        WriteRegister(usrRegister, usrCommandBit | usrMisoBit, cancellationToken);
        WriteRegister(usr2Register, (7u << 28) | 0x9F, cancellationToken);
        WriteRegister(addressRegister, 0, cancellationToken);
        WriteRegister(w0Register, 0, cancellationToken);
        WriteRegister(cmdRegister, cmdUsrBit, cancellationToken);

        var complete = false;
        for (var attempt = 0; attempt < 10 && !complete; attempt++)
        {
            complete = (ReadRegister(cmdRegister, cancellationToken) & cmdUsrBit) == 0;
        }

        var raw = ReadRegister(w0Register, cancellationToken);
        WriteRegister(usrRegister, oldUsr, cancellationToken);
        WriteRegister(usr2Register, oldUsr2, cancellationToken);

        return Esp32FlashId.Parse(raw)
               ?? throw new Esp32Exception(Msg.Of("esp.flashUnknown", $"0x{raw:X6}"), "RDID returned no value");
    }

    private uint ReadRegister(uint address, CancellationToken cancellationToken)
    {
        Span<byte> payload = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, address);
        var response = Execute(Esp32Protocol.OpReadReg, payload, 0, CommandTimeoutMs, cancellationToken);
        return response.Value;
    }

    private void WriteRegister(uint address, uint value, CancellationToken cancellationToken)
    {
        var payload = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, address);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), value);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(8), 0xFFFFFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(12), 0);
        Execute(Esp32Protocol.OpWriteReg, payload, 0, CommandTimeoutMs, cancellationToken);
    }

    private bool TrySync(int attempts, int timeoutMs, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Send(Esp32Protocol.OpSync, SyncPayload, 0);
            if (WaitForResponse(Esp32Protocol.OpSync, 0, timeoutMs, cancellationToken) is not null)
            {
                return true;
            }

            Thread.Sleep(50);
        }

        return false;
    }

    private Esp32Response Execute(
        byte op,
        ReadOnlySpan<byte> payload,
        int expectedDataLength,
        int timeoutMs,
        CancellationToken cancellationToken,
        uint checksum = 0)
    {
        Send(op, payload, checksum);
        var response = WaitForResponse(op, expectedDataLength, timeoutMs, cancellationToken)
                       ?? throw new Esp32Exception(Msg.Of("esp.timeout", $"0x{op:X2}"), $"op 0x{op:X2} timed out");

        if (response.Data.Length < expectedDataLength + 2)
        {
            var shortStatus = response.Data.Length > 0 ? response.Data[0] : (byte)0xFF;
            throw new Esp32Exception(
                Msg.Of("esp.shortResponse", $"0x{op:X2}", response.Data.Length, $"0x{shortStatus:X2}"),
                $"op 0x{op:X2} short response ({response.Data.Length} bytes)");
        }

        var status = response.Data[expectedDataLength];
        var detail = response.Data[expectedDataLength + 1];
        if (status != 0)
        {
            throw new Esp32Exception(
                Esp32CommandError.Describe(op, status, detail),
                $"op 0x{op:X2} ({Esp32CommandError.Name(op)}) status 0x{status:X2}/{detail:X2}");
        }

        return response;
    }

    private void Send(byte op, ReadOnlySpan<byte> payload, uint checksum)
    {
        var packet = Esp32Packet.BuildRequest(op, payload, checksum);
        _transport.Write(SlipCodec.Encode(packet));
    }

    private Esp32Response? WaitForResponse(byte op, int expectedDataLength, int timeoutMs, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        var buffer = new byte[512];

        while (true)
        {
            while (_decoder.TryTake() is { } packet)
            {
                var response = Esp32Packet.ParseResponse(packet);
                if (response is null || response.Op != op)
                {
                    continue;
                }

                if (response.Data.Length < expectedDataLength + 2)
                {
                    // ステータスだけの短い応答は、エラー内容を伝えるために返す。
                    if (response.Data.Length >= 2 && response.Data[0] != 0)
                    {
                        return response;
                    }

                    continue;
                }

                return response;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var remaining = (int)(deadline - Environment.TickCount64);
            if (remaining <= 0)
            {
                return null;
            }

            var read = _transport.Read(buffer, 0, buffer.Length, Math.Min(remaining, 100));
            for (var i = 0; i < read; i++)
            {
                _decoder.Feed(buffer[i]);
            }
        }
    }
}
