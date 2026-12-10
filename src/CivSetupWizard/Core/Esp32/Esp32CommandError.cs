using CivSetup.Core.Localization;

namespace CivSetup.Core.Esp32;

/// <summary>
/// ROM ブートローダーのエラー応答（状態/詳細）を、コマンド名と意味、
/// 次の一手を含む文言に変換する。詳細コードは esptool の
/// ROM Loader Errors 表に準拠（0x05 = invalid message 等）。
/// </summary>
public static class Esp32CommandError
{
    public static string Name(byte op) => op switch
    {
        Esp32Protocol.OpFlashBegin => "FLASH_BEGIN",
        Esp32Protocol.OpFlashData => "FLASH_DATA",
        Esp32Protocol.OpFlashEnd => "FLASH_END",
        Esp32Protocol.OpSync => "SYNC",
        Esp32Protocol.OpWriteReg => "WRITE_REG",
        Esp32Protocol.OpReadReg => "READ_REG",
        Esp32Protocol.OpSpiSetParams => "SPI_SET_PARAMS",
        Esp32Protocol.OpSpiAttach => "SPI_ATTACH",
        Esp32Protocol.OpChangeBaud => "CHANGE_BAUDRATE",
        Esp32Protocol.OpFlashMd5 => "FLASH_MD5",
        Esp32Protocol.OpGetSecurityInfo => "GET_SECURITY_INFO",
        _ => $"0x{op:X2}",
    };

    /// <summary>詳細コードの意味キー（未知なら null）。</summary>
    public static string? DetailKey(byte detail) => detail switch
    {
        0x01 => "esp.errInvalidParam",
        0x05 => "esp.errInvalidMessage",
        0x06 => "esp.errFailedToAct",
        0x07 => "esp.errInvalidCrc",
        0x08 => "esp.errFlashWrite",
        0x09 => "esp.errFlashRead",
        0x0A => "esp.errFlashReadLength",
        _ => null,
    };

    public static Msg Describe(byte op, byte status, byte detail)
    {
        var detailKey = DetailKey(detail);
        return detailKey is null
            ? Msg.Of("esp.statusFail", Name(op), $"0x{status:X2}", $"0x{detail:X2}")
            : Msg.Of(
                "esp.statusFailDetail",
                Name(op),
                $"0x{status:X2}",
                $"0x{detail:X2}",
                Msg.Of(detailKey));
    }
}
