using CivSetup.Core.Localization;

namespace CivSetup.Core.Esp32;

/// <summary>COM ポートの読み書き。実機では System.IO.Ports、テストではモックを差し込む。</summary>
public interface IEsp32Transport : IDisposable
{
    bool IsOpen { get; }

    int BaudRate { get; }

    void Open();

    void Close();

    /// <summary>DTR/RTS で書き込みモードへ入れる（自動リセット非対応のボードでは何もしない）。</summary>
    void EnterBootloader();

    void DiscardBuffers();

    void Write(byte[] data);

    /// <summary>timeoutMs までに読めたバイト数を返す。0 はタイムアウト。</summary>
    int Read(byte[] buffer, int offset, int count, int timeoutMs);

    void SetBaudRate(int baud);
}

/// <summary>書き込み中の進捗（16 KB ブロック単位）。</summary>
public sealed record Esp32FlashProgress(int Block, int Total)
{
    public int Percent => Total > 0 ? (int)Math.Clamp(Block * 100L / Total, 0, 100) : 0;
}

/// <summary>
/// 画面にそのまま出せる文言を持つ例外。技術的な詳細は Inner 側のメッセージに残す。
/// </summary>
public sealed class Esp32Exception : Exception
{
    public Esp32Exception(Msg userMessage, string? technical = null, Exception? inner = null)
        : base(technical ?? userMessage.Key, inner)
    {
        UserMessage = userMessage;
    }

    public Msg UserMessage { get; }
}
