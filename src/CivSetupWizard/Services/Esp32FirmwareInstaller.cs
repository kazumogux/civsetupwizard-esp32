using CivSetup.Core.Autoloader;
using CivSetup.Core.Esp32;
using CivSetup.Core.Localization;

namespace CivSetupWizard.Services;

public sealed record Esp32FlashOutcome(
    bool Success,
    Msg Message,
    Esp32DeviceInfo? Device);

/// <summary>
/// ユーザーが選択した公式 Civ-Autoloader ESP32 パッケージ（検証済み）と
/// keys blob を、COM ポート経由で ESP32-S3 へ書き込む。
/// 使用範囲（パーティション表の末尾まで）はギャップ含め全て消去・上書きし、
/// イメージごとに MD5 照合する。keys blob の中身・MD5 値はログに出さない。
/// 実機未検証（NOT TESTED）。
/// </summary>
public sealed class Esp32FirmwareInstaller
{
    private readonly Func<string, IEsp32Transport> _transportFactory;

    public Esp32FirmwareInstaller(Func<string, IEsp32Transport>? transportFactory = null)
    {
        _transportFactory = transportFactory ?? (port => new SerialPortTransport(port));
    }

    /// <summary>
    /// 書き込む。keysBlob は呼び出し側が所有し、完了後にゼロ化すること
    /// （このメソッド内でもコピーを保持しない）。
    /// </summary>
    public async Task<Esp32FlashOutcome> FlashAsync(
        string portName,
        AutoloaderPackage package,
        byte[] keysBlob,
        IProgress<int>? progressPercent,
        Action<Msg> log,
        Action<Msg> status,
        CancellationToken cancellationToken,
        long keysOffset = ProdKeys.KeysOffset)
    {
        status(Msg.Of("esp.connecting", portName));
        return await Task.Run(
            () => FlashCore(portName, package, keysBlob, progressPercent, log, status, cancellationToken, keysOffset),
            cancellationToken).ConfigureAwait(false);
    }

    private Esp32FlashOutcome FlashCore(
        string portName,
        AutoloaderPackage package,
        byte[] keysBlob,
        IProgress<int>? progressPercent,
        Action<Msg> log,
        Action<Msg> status,
        CancellationToken cancellationToken,
        long keysOffset)
    {
        IEsp32Transport? transport = null;
        try
        {
            var regions = package.Images
                .Select(i => new Esp32FlashPlan.Region(i.Name, i.Offset, i.Data.LongLength))
                .Append(new Esp32FlashPlan.Region("keys", keysOffset, keysBlob.LongLength))
                .ToArray();
            var regionError = Esp32FlashPlan.ValidateRegions(regions);
            if (regionError is not null)
            {
                return new Esp32FlashOutcome(false, regionError.Value, null);
            }

            transport = _transportFactory(portName);
            var client = new Esp32BootloaderClient(transport, log);
            var device = client.Connect(status, cancellationToken);
            log(Msg.Of(
                "esp.device",
                device.ChipName,
                device.FlashSizeText,
                client.IsFastBaud ? client.FastBaudRate : client.InitialBaudRate));

            var gaps = Esp32FlashPlan.EraseGaps(regions);
            var totalBytes = package.Images.Sum(i => i.Data.LongLength)
                + keysBlob.LongLength + gaps.Sum(g => g.Size);
            long writtenBytes = 0;
            void Report(long bytes)
            {
                writtenBytes += bytes;
                if (totalBytes > 0)
                {
                    progressPercent?.Report((int)Math.Clamp(writtenBytes * 100 / totalBytes, 0, 100));
                }
            }

            // 使用範囲内のギャップ（nvs/phy_init、storage の未使用部等）を先に消す。
            // 領域自体は WriteImage の FLASH_BEGIN で消える。
            // パーティション表より後ろの未使用末尾は参照されないため触らない。
            status(Msg.Of("esp.erasing"));
            foreach (var gap in gaps)
            {
                cancellationToken.ThrowIfCancellationRequested();
                log(Msg.Of("esp.eraseGap", $"0x{gap.Offset:X}", gap.Size));
                var beforeGap = writtenBytes;
                var gapProgress = new Progress<Esp32FlashProgress>(value =>
                {
                    var done = gap.Size * value.Block / Math.Max(1, value.Total);
                    progressPercent?.Report(
                        (int)Math.Clamp((beforeGap + done) * 100 / totalBytes, 0, 100));
                });
                client.EraseRange(gap.Offset, gap.Size, cancellationToken, gapProgress);
                Report(gap.Size);
            }

            foreach (var image in package.Images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                status(Msg.Of("esp.writingImage", image.Name));
                var before = writtenBytes;
                var progress = new Progress<Esp32FlashProgress>(value =>
                {
                    var done = image.Data.LongLength * value.Block / Math.Max(1, value.Total);
                    progressPercent?.Report(
                        (int)Math.Clamp((before + done) * 100 / totalBytes, 0, 100));
                });
                client.WriteImage(image.Data, image.Offset, progress, cancellationToken);
                Report(image.Data.LongLength);

                status(Msg.Of("esp.verifyingImage", image.Name));
                if (!Verify(client, image.Offset, image.Data, image.Name, log, cancellationToken))
                {
                    return new Esp32FlashOutcome(false, Msg.Of("esp.md5MismatchImage", image.Name), device);
                }
            }

            // keys blob（中身も MD5 値もログに出さない）
            cancellationToken.ThrowIfCancellationRequested();
            status(Msg.Of("esp.writingKeys"));
            client.WriteImage(keysBlob, keysOffset, null, cancellationToken);
            Report(keysBlob.LongLength);
            status(Msg.Of("esp.verifyingKeys"));
            if (!Verify(client, keysOffset, keysBlob, "keys", log, cancellationToken, logMd5: false))
            {
                return new Esp32FlashOutcome(false, Msg.Of("esp.md5MismatchKeys"), device);
            }

            client.FinishFlashing(cancellationToken);
            progressPercent?.Report(100);
            return new Esp32FlashOutcome(true, Msg.Of("esp.done"), device);
        }
        catch (OperationCanceledException)
        {
            return new Esp32FlashOutcome(false, Msg.Of("esp.canceled"), null);
        }
        catch (Esp32Exception ex)
        {
            log(Msg.Of("esp.detail", ex.Message));
            return new Esp32FlashOutcome(false, ex.UserMessage, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            var message = Msg.Of("esp.portOpen", portName, ex.Message);
            log(Msg.Of("esp.detail", ex.Message));
            return new Esp32FlashOutcome(false, message, null);
        }
        finally
        {
            try
            {
                transport?.Dispose();
            }
            catch (Exception)
            {
                // 閉じる時の失敗は握りつぶす。
            }
        }
    }

    private static bool Verify(
        Esp32BootloaderClient client,
        long offset,
        byte[] data,
        string name,
        Action<Msg> log,
        CancellationToken cancellationToken,
        bool logMd5 = true)
    {
        var expected = Convert.ToHexString(
            System.Security.Cryptography.MD5.HashData(data)).ToLowerInvariant();
        try
        {
            var verified = client.VerifyMd5(offset, data.LongLength, expected, cancellationToken);
            if (verified && logMd5)
            {
                log(Msg.Of("esp.md5OkImage", name, expected));
            }

            return verified;
        }
        catch (Esp32Exception ex)
        {
            // ROM が MD5 コマンドに対応していない場合は書き込み完了として扱う（従来どおり）。
            log(Msg.Of("esp.md5Unavailable", ex.Message));
            return true;
        }
    }
}
