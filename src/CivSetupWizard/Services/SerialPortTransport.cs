using System.IO.Ports;
using System.Runtime.InteropServices;
using System.Text;
using CivSetup.Core.Esp32;

namespace CivSetupWizard.Services;

/// <summary>Windows の COM ポートを 8N1 で開く IEsp32Transport の実装。</summary>
public sealed class SerialPortTransport : IEsp32Transport
{
    private const int DefaultBaudRate = 115200;
    private readonly string _portName;
    private SerialPort? _port;
    private int _baudRate = DefaultBaudRate;

    public SerialPortTransport(string portName)
    {
        _portName = portName;
    }

    public bool IsOpen => _port?.IsOpen == true;

    public int BaudRate => _baudRate;

    public void Open()
    {
        if (IsOpen)
        {
            return;
        }

        var port = new SerialPort(_portName, _baudRate, Parity.None, 8, StopBits.One)
        {
            Handshake = Handshake.None,
            DtrEnable = false,
            RtsEnable = false,
            ReadTimeout = 500,
            WriteTimeout = 5_000,
            ReadBufferSize = 64 * 1024,
            WriteBufferSize = 64 * 1024,
        };

        port.Open();
        _port = port;
    }

    public void Close()
    {
        var port = _port;
        _port = null;
        if (port is null)
        {
            return;
        }

        try
        {
            port.Close();
        }
        finally
        {
            port.Dispose();
        }
    }

    public void EnterBootloader()
    {
        var port = _port;
        if (port is null)
        {
            return;
        }

        try
        {
            // esptool の ClassicReset と同じ順序。CH343 などの自動リセット配線向け。
            port.DtrEnable = false; // IO0 = HIGH
            port.RtsEnable = true;  // EN = LOW（リセット中）
            Thread.Sleep(100);
            port.DtrEnable = true;  // IO0 = LOW（書き込みモード）
            port.RtsEnable = false; // EN = HIGH（リセット解除）
            Thread.Sleep(50);
            port.DtrEnable = false; // IO0 = HIGH
        }
        catch (Exception)
        {
            // 自動リセット非対応のケーブルでは利用者が BOOT + RST を押す。
        }
    }

    public void DiscardBuffers()
    {
        var port = _port;
        if (port is null || !port.IsOpen)
        {
            return;
        }

        try
        {
            port.DiscardInBuffer();
            port.DiscardOutBuffer();
        }
        catch (Exception)
        {
            // 直後の再オープンで回復できるため無視する。
        }
    }

    public void Write(byte[] data)
    {
        var port = _port ?? throw new InvalidOperationException("port is not open");
        port.Write(data, 0, data.Length);
        port.BaseStream.Flush();
    }

    public int Read(byte[] buffer, int offset, int count, int timeoutMs)
    {
        var port = _port ?? throw new InvalidOperationException("port is not open");
        port.ReadTimeout = Math.Max(1, timeoutMs);
        try
        {
            return port.Read(buffer, offset, count);
        }
        catch (TimeoutException)
        {
            return 0;
        }
    }

    public void SetBaudRate(int baud)
    {
        _baudRate = baud;
        var port = _port;
        if (port is { IsOpen: true })
        {
            port.BaudRate = baud;
        }
    }

    public void Dispose() => Close();
}

/// <summary>PC に列挙されたシリアルポートの一覧（画面表示用）。</summary>
public sealed record SerialPortItem(string Name, string? HardwareId = null, string? Description = null)
{
    public int Score => SerialPortCatalog.CandidateScore(HardwareId, Description);

    public bool IsLikelyEsp32Board => Score >= 50;

    /// <summary>画面に出す名前（現在の UI 言語）。説明があれば添える。</summary>
    public string Display
    {
        get
        {
            var suffix = !string.IsNullOrWhiteSpace(Description)
                ? Description.Trim()
                : IsLikelyEsp32Board
                    ? CivSetup.Core.Localization.L.T("s3.port.usb")
                    : null;
            return suffix is null ? Name : $"{Name}  ({suffix})";
        }
    }

    public override string ToString() => Display;
}

public static class SerialPortScanner
{
    /// <summary>
    /// ポートを列挙し、ESP32-S3 ボードらしい順（VID/PID 優先）に返す。
    /// PnP 情報が取れない環境では COM 番号順にフォールバックする。例外にしない。
    /// </summary>
    public static IReadOnlyList<SerialPortItem> Enumerate()
    {
        try
        {
            var names = SerialPort.GetPortNames();
            var pnp = WindowsPnpPorts.TryEnumerate();
            var candidates = names.Select(name =>
            {
                pnp.TryGetValue(name, out var info);
                return new SerialPortCandidate(name, info?.HardwareId, info?.Description);
            });
            return SerialPortCatalog.RankCandidates(candidates)
                .Select(c => new SerialPortItem(c.Name, c.HardwareId, c.Description))
                .ToList();
        }
        catch (Exception)
        {
            return Array.Empty<SerialPortItem>();
        }
    }
}

/// <summary>
/// Windows SetupAPI で COM ポートの PnP ハードウェア ID と説明を引く。
/// 取得できない場合は空を返し、呼び出し側はポート名だけで動く。
/// </summary>
internal static class WindowsPnpPorts
{
    internal sealed record Info(string? HardwareId, string? Description);

    private static readonly Guid GuidDevinterfaceComport =
        new("86E0D1E0-8089-11D0-9CE4-08003E301F73");

    public static IReadOnlyDictionary<string, Info> TryEnumerate()
    {
        var result = new Dictionary<string, Info>(StringComparer.OrdinalIgnoreCase);
        if (!OperatingSystem.IsWindows())
        {
            return result;
        }

        var guid = GuidDevinterfaceComport;
        var set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x0002 | 0x0010);
        if (set == IntPtr.Zero || set == new IntPtr(-1))
        {
            return result;
        }

        try
        {
            for (uint index = 0; ; index++)
            {
                var iface = new SpDeviceInterfaceData
                {
                    CbSize = (uint)Marshal.SizeOf<SpDeviceInterfaceData>(),
                };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref iface))
                {
                    break;
                }

                var devInfo = new SpDevInfoData
                {
                    CbSize = (uint)Marshal.SizeOf<SpDevInfoData>(),
                };
                uint required = 0;
                SetupDiGetDeviceInterfaceDetail(set, ref iface, IntPtr.Zero, 0, ref required, ref devInfo);
                if (required == 0)
                {
                    continue;
                }

                var detail = Marshal.AllocHGlobal((int)required);
                try
                {
                    // 64bit では cbSize=8、32bit では 6（SP_DEVICE_INTERFACE_DETAIL_DATA）。
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(
                            set, ref iface, detail, required, ref required, ref devInfo))
                    {
                        continue;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detail);
                }

                var portName = ReadPortName(set, ref devInfo);
                if (string.IsNullOrWhiteSpace(portName))
                {
                    continue;
                }

                var hardwareId = ReadRegistryProperty(set, ref devInfo, 0x00000001); // SPDRP_HARDWAREID
                var description = ReadRegistryProperty(set, ref devInfo, 0x0000000C) // SPDRP_FRIENDLYNAME
                                  ?? ReadRegistryProperty(set, ref devInfo, 0x00000000); // SPDRP_DEVICEDESC
                // FriendlyName は "USB Serial (COM10)" 形式が多いのでポート名部分を落とす。
                if (description is not null)
                {
                    var paren = description.LastIndexOf(" (", StringComparison.Ordinal);
                    if (paren > 0)
                    {
                        description = description[..paren];
                    }
                }

                result[portName] = new Info(hardwareId, description);
            }
        }
        catch (Exception)
        {
            // PnP 取得失敗時はポート名のみで続行する。
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return result;
    }

    private static string? ReadPortName(IntPtr set, ref SpDevInfoData devInfo)
    {
        var key = SetupDiOpenDevRegKey(set, ref devInfo, 1, 0, 1, 0x20019); // DICS_FLAG_GLOBAL, DIREG_DEV, KEY_READ
        if (key == IntPtr.Zero || key == new IntPtr(-1))
        {
            return null;
        }

        try
        {
            uint type = 0;
            uint size = 0;
            if (RegQueryValueEx(key, "PortName", IntPtr.Zero, ref type, null, ref size) != 0 || size == 0)
            {
                return null;
            }

            var buffer = new byte[size];
            if (RegQueryValueEx(key, "PortName", IntPtr.Zero, ref type, buffer, ref size) != 0)
            {
                return null;
            }

            return Encoding.Unicode.GetString(buffer).TrimEnd('\0').Trim();
        }
        finally
        {
            RegCloseKey(key);
        }
    }

    private static string? ReadRegistryProperty(IntPtr set, ref SpDevInfoData devInfo, uint property)
    {
        uint type = 0;
        uint size = 0;
        SetupDiGetDeviceRegistryProperty(set, ref devInfo, property, ref type, null, 0, ref size);
        if (size == 0)
        {
            return null;
        }

        var buffer = new byte[size];
        if (!SetupDiGetDeviceRegistryProperty(
                set, ref devInfo, property, ref type, buffer, size, ref size))
        {
            return null;
        }

        // REG_MULTI_SZ / REG_SZ とも UTF-16。最初の文字列だけ使う。
        var text = Encoding.Unicode.GetString(buffer);
        var end = text.IndexOf('\0');
        if (end >= 0)
        {
            text = text[..end];
        }

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public uint CbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDevInfoData
    {
        public uint CbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid,
        uint memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(
        IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData,
        IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize,
        ref uint requiredSize, ref SpDevInfoData deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceRegistryProperty(
        IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData, uint property,
        ref uint propertyRegDataType, byte[]? propertyBuffer, uint propertyBufferSize,
        ref uint requiredSize);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiOpenDevRegKey(
        IntPtr deviceInfoSet, ref SpDevInfoData deviceInfoData,
        uint scope, uint hwProfile, uint keyType, uint samDesired);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueEx(
        IntPtr key, string valueName, IntPtr reserved, ref uint type, byte[]? data, ref uint size);

    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr key);
}
