using CivSetup.Core.Localization;

namespace CivSetup.Core.Esp32;

/// <summary>
/// ESP32-S3 へ書き込むときの分割計画。
/// esptool の write_flash（--no-stub = ROM ローダー）と同じく 1 KB ブロックで送り、
/// FLASH_BEGIN の消去サイズはイメージサイズそのもの（ESP32 系 ROM の
/// get_erase_size は size を返し、セクタ切り上げは ROM 側が行う）。
/// </summary>
public sealed record Esp32FlashPlan(long Offset, int BlockSize, int BlockCount, int EraseSize, long ImageSize)
{
    public static Esp32FlashPlan Create(long imageSize, long offset = 0)
    {
        if (imageSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(imageSize), "image must not be empty");
        }

        var blocks = (int)((imageSize + Esp32Protocol.FlashBlockSize - 1) / Esp32Protocol.FlashBlockSize);
        return new Esp32FlashPlan(offset, Esp32Protocol.FlashBlockSize, blocks, (int)imageSize, imageSize);
    }

    /// <summary>index 番目のブロックを取り出す（末尾は 0xFF で埋める）。</summary>
    public byte[] BuildBlock(ReadOnlySpan<byte> image, int index)
    {
        if (index < 0 || index >= BlockCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var block = new byte[BlockSize];
        block.AsSpan().Fill(0xFF);
        var start = (long)index * BlockSize;
        var length = (int)Math.Min(BlockSize, ImageSize - start);
        image.Slice((int)start, length).CopyTo(block);
        return block;
    }

    /// <summary>書き込み領域 1 個（複数イメージ書き込み用）。</summary>
    public sealed record Region(string Name, long Offset, long Size)
    {
        public long End => Offset + Size;

        /// <summary>セクタ境界まで切り上げた終端（消去で触れる範囲）。</summary>
        public long EraseEnd =>
            (End + Esp32Protocol.FlashSectorSize - 1) / Esp32Protocol.FlashSectorSize
            * Esp32Protocol.FlashSectorSize;
    }

    public const long FlashSize16Mb = 16L * 1024 * 1024;

    /// <summary>
    /// 複数領域の検証。範囲外・重なり・セクタ境界をまたぐ重なりがあれば
    /// エラー文言を返す（問題なければ null）。
    /// </summary>
    public static Msg? ValidateRegions(IReadOnlyList<Region> regions, long flashSize = FlashSize16Mb)
    {
        if (regions.Count == 0)
        {
            return Msg.Of("esp.regionEmpty");
        }

        foreach (var region in regions)
        {
            if (region.Size <= 0 || region.Offset < 0 || region.End > flashSize)
            {
                return Msg.Of("esp.regionRange", region.Name);
            }

            if (region.Offset % Esp32Protocol.FlashSectorSize != 0)
            {
                return Msg.Of("esp.regionAlign", region.Name);
            }
        }

        var sorted = regions.OrderBy(r => r.Offset).ToArray();
        for (var i = 1; i < sorted.Length; i++)
        {
            if (sorted[i].Offset < sorted[i - 1].EraseEnd)
            {
                return Msg.Of("esp.regionOverlap", sorted[i - 1].Name, sorted[i].Name);
            }
        }

        return null;
    }

    /// <summary>
    /// 消すべきギャップ（領域と領域の間）を返す。領域自体は書き込み時の
    /// 消去で消える。最後の領域より後ろ（パーティション表で未使用の末尾）は
    /// 新ファームウェアから参照されないため消さない（上流のフル消去との
    /// 差異。storage / keys 等の使用範囲内は全て消去・上書きされる）。
    /// </summary>
    public static IReadOnlyList<Region> EraseGaps(
        IReadOnlyList<Region> regions,
        long flashSize = FlashSize16Mb)
    {
        var gaps = new List<Region>();
        var cursor = 0L;
        foreach (var region in regions.OrderBy(r => r.Offset))
        {
            if (region.Offset > cursor)
            {
                gaps.Add(new Region("gap", cursor, region.Offset - cursor));
            }

            cursor = Math.Max(cursor, region.EraseEnd);
        }

        _ = flashSize;
        _ = cursor;
        return gaps;
    }
}
