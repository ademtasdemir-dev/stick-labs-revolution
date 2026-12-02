using System.Runtime.InteropServices;

namespace StickLabs.Hardware;

/// <summary>
/// Safe, short-lived Win32 overlapped HID 64-byte packet transport for vendor-defined channels.
/// Opens the device only during an explicit Read/Write transaction and closes it immediately.
/// </summary>
public sealed class HidVendorTransport : IDisposable
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    private const int ERROR_IO_PENDING = 997;
    private const uint WAIT_OBJECT_0 = 0x00000000;

    private static readonly IntPtr InvalidHandle = new(-1);

    private IntPtr _handle;
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential)]
    private struct OVERLAPPED
    {
        public UIntPtr Internal;
        public UIntPtr InternalHigh;
        public uint Offset;
        public uint OffsetHigh;
        public IntPtr hEvent;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateEventW(IntPtr lpEventAttributes, bool bManualReset, bool bInitialState, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CancelIoEx(IntPtr hFile, ref OVERLAPPED lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetOverlappedResult(IntPtr hFile, ref OVERLAPPED lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, ref OVERLAPPED lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, ref OVERLAPPED lpOverlapped);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FlushQueue(IntPtr hidDeviceObject);

    private HidVendorTransport(IntPtr handle, int reportLength)
    {
        _handle = handle;
        ReportLength = reportLength;
    }

    public int ReportLength { get; }

    public static HidVendorTransport Open(string devicePath, int reportLength = 64)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
            throw new ArgumentException("HID Gerätepfad fehlt.", nameof(devicePath));

        IntPtr h = CreateFileW(
            devicePath,
            GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED,
            IntPtr.Zero);

        if (h == IntPtr.Zero || h == InvalidHandle)
        {
            int err = Marshal.GetLastWin32Error();
            throw new IOException($"Vendor HID Kanal konnte nicht geöffnet werden (Win32 Error {err}).");
        }

        HidD_FlushQueue(h);
        return new HidVendorTransport(h, Math.Max(64, reportLength));
    }

    public void FlushInput()
    {
        if (_handle != IntPtr.Zero && _handle != InvalidHandle)
            HidD_FlushQueue(_handle);
    }

    public bool WriteReport(byte[] packet, int timeoutMs = 400)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        byte[] buf = new byte[ReportLength];
        Array.Copy(packet, buf, Math.Min(packet.Length, buf.Length));

        IntPtr evt = CreateEventW(IntPtr.Zero, true, false, null);
        if (evt == IntPtr.Zero) return false;
        try
        {
            var ov = new OVERLAPPED { hEvent = evt };
            bool ok = WriteFile(_handle, buf, (uint)buf.Length, out _, ref ov);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return false;
                if (WaitForSingleObject(evt, (uint)timeoutMs) != WAIT_OBJECT_0)
                {
                    CancelIoEx(_handle, ref ov);
                    return false;
                }
                if (!GetOverlappedResult(_handle, ref ov, out _, false)) return false;
            }
            return true;
        }
        finally
        {
            CloseHandle(evt);
        }
    }

    public byte[]? ReadReport(int timeoutMs = 300)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        byte[] buf = new byte[ReportLength];

        IntPtr evt = CreateEventW(IntPtr.Zero, true, false, null);
        if (evt == IntPtr.Zero) return null;
        try
        {
            var ov = new OVERLAPPED { hEvent = evt };
            bool ok = ReadFile(_handle, buf, (uint)buf.Length, out uint bytesRead, ref ov);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                if (err != ERROR_IO_PENDING) return null;
                if (WaitForSingleObject(evt, (uint)timeoutMs) != WAIT_OBJECT_0)
                {
                    CancelIoEx(_handle, ref ov);
                    return null;
                }
                if (!GetOverlappedResult(_handle, ref ov, out bytesRead, false)) return null;
            }
            if (bytesRead == 0) return null;
            return buf;
        }
        finally
        {
            CloseHandle(evt);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_handle != IntPtr.Zero && _handle != InvalidHandle)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
