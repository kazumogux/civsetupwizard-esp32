using System.Buffers.Binary;
using System.Security.Cryptography;
using CivSetup.Core.Localization;

namespace CivSetup.Core.Autoloader;

/// <summary>
/// ユーザー自身の prod.keys から、Civ-Autoloader の LDN 参加に必要な
/// 4 鍵だけを読み、ESP32 の keys パーティション用 blob をメモリ上で生成する。
///
/// 鍵の値は画面・ログ・例外・ファイルに出さない。画面に出してよいのは
/// 鍵名と「有る / 無い / 長さが違う」だけ。blob は書き込み後にゼロ化すること。
/// 形式は上流 flash_prebuilt.py（v1.7.0-beta）と同一:
///   struct "&lt;4sHH16s16s16s16s"（CIVK / version 1 / reserved 0 / 4 鍵）+ CRC32(zlib)
/// </summary>
public static class ProdKeys
{
    public const int KeyLength = 16;
    public const int BlobLength = 76;
    public const int KeysPartitionSize = 0x100;
    /// <summary>
    /// keys パーティションの書き込み先の既定値（推奨セット v1.7.0-beta のコンパクト配置。
    /// 旧 0x510000 から移動）。実際の書き込み先は選択中バージョンセットの
    /// KeysOffset を使う（旧構成セットは 0x510000）。
    /// </summary>
    public const long KeysOffset = 0x390000;

    /// <summary>LDN 参加に必要な 4 鍵（上流 flash_prebuilt.py の NEEDED と同じ順序）。</summary>
    public static readonly IReadOnlyList<string> RequiredKeyNames = new[]
    {
        "aes_kek_generation_source",
        "aes_key_generation_source",
        "master_key_00",
        "master_key_12",
    };

    /// <summary>prod.keys ファイルの上限（通常は数十 KB）。</summary>
    public const long MaxFileSize = 4 * 1024 * 1024;

    /// <summary>鍵 1 個の状態。値は含めない。</summary>
    public sealed record KeyStatus(string Name, bool Present, int Length)
    {
        public bool Ok => Present && Length == KeyLength;
    }

    /// <summary>読み込み結果。Blob は書き込み後に <see cref="Zeroize"/> すること。</summary>
    public sealed class Loaded : IDisposable
    {
        internal Loaded(IReadOnlyList<KeyStatus> statuses, byte[]? blob)
        {
            Statuses = statuses;
            Blob = blob;
        }

        public IReadOnlyList<KeyStatus> Statuses { get; }

        /// <summary>全鍵が揃ったときだけ非 null。</summary>
        public byte[]? Blob { get; private set; }

        public bool Ok => Blob is not null;

        public IReadOnlyList<string> MissingNames =>
            Statuses.Where(s => !s.Ok).Select(s => s.Name).ToArray();

        public void Zeroize()
        {
            if (Blob is not null)
            {
                CryptographicOperations.ZeroMemory(Blob);
                Blob = null;
            }
        }

        public void Dispose() => Zeroize();
    }

    /// <summary>
    /// prod.keys のテキストから必要な鍵 4 つだけを取り出して blob 化する。
    /// 必須以外の行は値として保持しない。失敗しても鍵の値は例外・メッセージに含めない。
    /// </summary>
    public static Loaded Parse(string text)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator < 0)
            {
                continue;
            }

            var name = line[..separator].Trim();
            if (!RequiredKeyNames.Contains(name))
            {
                continue;
            }

            var value = line[(separator + 1)..].Trim().Replace(" ", string.Empty);
            byte[] bytes;
            try
            {
                bytes = Convert.FromHexString(value);
            }
            catch (FormatException)
            {
                // 壊れた値は「長さ 0 の鍵」として扱い、値は保持しない。
                bytes = Array.Empty<byte>();
            }

            if (found.TryGetValue(name, out var previous))
            {
                CryptographicOperations.ZeroMemory(previous);
            }

            found[name] = bytes;
        }

        var statuses = RequiredKeyNames
            .Select(name => new KeyStatus(
                name,
                found.TryGetValue(name, out var bytes),
                found.TryGetValue(name, out var b) ? b.Length : 0))
            .ToArray();

        byte[]? blob = null;
        if (statuses.All(s => s.Ok))
        {
            blob = BuildBlob(RequiredKeyNames.Select(name => found[name]).ToArray());
        }

        foreach (var bytes in found.Values)
        {
            CryptographicOperations.ZeroMemory(bytes);
        }

        return new Loaded(statuses, blob);
    }

    /// <summary>ファイルから読み込む。失敗時は null と、値を含まないエラー文言を返す。</summary>
    public static Loaded? TryLoadFile(string path, out Msg error)
    {
        error = default;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                error = Msg.Of("keys.fileMissing", Path.GetFileName(path));
                return null;
            }

            if (info.Length > MaxFileSize)
            {
                error = Msg.Of("keys.fileTooLarge", Path.GetFileName(path));
                return null;
            }

            var text = File.ReadAllText(path);
            return Parse(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = Msg.Of("keys.fileRead", Path.GetFileName(path), ex.Message);
            return null;
        }
    }

    /// <summary>4 鍵（各 16 バイト）から 76 バイトの keys blob を作る。</summary>
    public static byte[] BuildBlob(IReadOnlyList<byte[]> keys)
    {
        if (keys.Count != RequiredKeyNames.Count)
        {
            throw new ArgumentException("exactly four keys are required", nameof(keys));
        }

        foreach (var key in keys)
        {
            if (key.Length != KeyLength)
            {
                throw new ArgumentException("each key must be 16 bytes", nameof(keys));
            }
        }

        var blob = new byte[BlobLength];
        "CIVK"u8.CopyTo(blob);
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(4), 1); // version
        BinaryPrimitives.WriteUInt16LittleEndian(blob.AsSpan(6), 0); // reserved
        for (var i = 0; i < keys.Count; i++)
        {
            keys[i].CopyTo(blob.AsSpan(8 + i * KeyLength));
        }

        var crc = Crc32.Compute(blob.AsSpan(0, BlobLength - 4));
        BinaryPrimitives.WriteUInt32LittleEndian(blob.AsSpan(BlobLength - 4), crc);
        return blob;
    }
}

/// <summary>zlib.crc32 と同一の CRC-32（IEEE、初期値 0xFFFFFFFF、最終 XOR あり）。</summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    public static uint Compute(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var crc = i;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }

            table[i] = crc;
        }

        return table;
    }
}
