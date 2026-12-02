using System.Runtime.InteropServices;
using StickLabs.Hardware.Native;

namespace StickLabs.Hardware;

public sealed record RawHidInterfaceInfo(
    IntPtr DeviceHandle,
    string DevicePath,
    ushort VendorId,
    ushort ProductId,
    ushort VersionNumber,
    ushort UsagePage,
    ushort Usage,
    string? ProductName,
    string? Manufacturer,
    ushort InputReportBytes,
    ushort OutputReportBytes,
    ushort FeatureReportBytes)
{
    public bool IsGamepadOrJoystick => UsagePage == 0x01 && (Usage == 0x04 || Usage == 0x05);
    public bool IsVendorDefined => UsagePage >= 0xFF00;
}

public static class HidDeviceEnumerator
{
    private static readonly IntPtr InvalidHandle = new(-1);

    public static IReadOnlyList<RawHidInterfaceInfo> EnumerateHidInterfaces()
    {
        var results = new List<RawHidInterfaceInfo>();
        uint deviceCount = 0;
        uint structSize = (uint)Marshal.SizeOf<Win32InputInterop.RAWINPUTDEVICELIST>();

        if (Win32InputInterop.GetRawInputDeviceList(null, ref deviceCount, structSize) != 0 || deviceCount == 0)
            return results;

        var list = new Win32InputInterop.RAWINPUTDEVICELIST[deviceCount];
        uint fetched = Win32InputInterop.GetRawInputDeviceList(list, ref deviceCount, structSize);
        if (fetched == uint.MaxValue) return results;

        for (int i = 0; i < fetched; i++)
        {
            if (list[i].dwType != Win32InputInterop.RIM_TYPEHID) continue;

            IntPtr hDev = list[i].hDevice;
            var info = new Win32InputInterop.RID_DEVICE_INFO
            {
                cbSize = (uint)Marshal.SizeOf<Win32InputInterop.RID_DEVICE_INFO>()
            };
            uint infoSize = info.cbSize;
            IntPtr infoPtr = Marshal.AllocHGlobal((int)infoSize);
            try
            {
                Marshal.StructureToPtr(info, infoPtr, false);
                if (Win32InputInterop.GetRawInputDeviceInfoW(hDev, Win32InputInterop.RIDI_DEVICEINFO, infoPtr, ref infoSize) == uint.MaxValue)
                    continue;
                info = Marshal.PtrToStructure<Win32InputInterop.RID_DEVICE_INFO>(infoPtr);
            }
            finally
            {
                Marshal.FreeHGlobal(infoPtr);
            }

            string path = GetDevicePath(hDev);
            if (string.IsNullOrEmpty(path)) continue;

            ushort vid = (ushort)info.hid.dwVendorId;
            ushort pid = (ushort)info.hid.dwProductId;
            ushort usagePage = info.hid.usUsagePage;
            ushort usage = info.hid.usUsage;

            // Keep gamepads/joysticks AND vendor-defined channels of known controller VIDs
            bool relevant = (usagePage == 0x01 && (usage == 0x04 || usage == 0x05)) || usagePage >= 0xFF00;
            if (!relevant) continue;

            (string? prod, string? mfg, ushort inBytes, ushort outBytes, ushort featBytes) = QueryHidMetadata(path);

            results.Add(new RawHidInterfaceInfo(
                hDev,
                path,
                vid,
                pid,
                (ushort)info.hid.dwVersionNumber,
                usagePage,
                usage,
                prod,
                mfg,
                inBytes,
                outBytes,
                featBytes));
        }

        return results;
    }

    private static string GetDevicePath(IntPtr hDevice)
    {
        uint charCount = 0;
        if (Win32InputInterop.GetRawInputDeviceInfoW(hDevice, Win32InputInterop.RIDI_DEVICENAME, IntPtr.Zero, ref charCount) == uint.MaxValue || charCount == 0)
            return string.Empty;

        IntPtr buf = Marshal.AllocHGlobal((int)(charCount * 2 + 2));
        try
        {
            if (Win32InputInterop.GetRawInputDeviceInfoW(hDevice, Win32InputInterop.RIDI_DEVICENAME, buf, ref charCount) == uint.MaxValue)
                return string.Empty;
            return Marshal.PtrToStringUni(buf) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    /// <summary>
    /// Opens the HID handle with zero access (metadata query only) to read product/manufacturer strings
    /// and report lengths without claiming the device or interfering with games.
    /// </summary>
    private static (string? Product, string? Manufacturer, ushort InLen, ushort OutLen, ushort FeatLen) QueryHidMetadata(string path)
    {
        IntPtr handle = Win32InputInterop.CreateFileW(
            path,
            0, // Query-only, zero read/write lock
            Win32InputInterop.FILE_SHARE_READ | Win32InputInterop.FILE_SHARE_WRITE,
            IntPtr.Zero,
            Win32InputInterop.OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (handle == IntPtr.Zero || handle == InvalidHandle)
            return (null, null, 0, 0, 0);

        try
        {
            string? product = ReadHidString(handle, Win32InputInterop.HidD_GetProductString);
            string? manufacturer = ReadHidString(handle, Win32InputInterop.HidD_GetManufacturerString);
            ushort inLen = 0, outLen = 0, featLen = 0;

            if (Win32InputInterop.HidD_GetPreparsedData(handle, out IntPtr preparsed) && preparsed != IntPtr.Zero)
            {
                try
                {
                    if (Win32InputInterop.HidP_GetCaps(preparsed, out var caps) > 0)
                    {
                        inLen = caps.InputReportByteLength;
                        outLen = caps.OutputReportByteLength;
                        featLen = caps.FeatureReportByteLength;
                    }
                }
                finally
                {
                    Win32InputInterop.HidD_FreePreparsedData(preparsed);
                }
            }

            return (product, manufacturer, inLen, outLen, featLen);
        }
        finally
        {
            Win32InputInterop.CloseHandle(handle);
        }
    }

    private delegate bool HidStringGetter(IntPtr handle, IntPtr buf, uint len);

    private static string? ReadHidString(IntPtr handle, HidStringGetter getter)
    {
        const uint bufBytes = 256;
        IntPtr buf = Marshal.AllocHGlobal((int)bufBytes);
        try
        {
            if (!getter(handle, buf, bufBytes)) return null;
            string? text = Marshal.PtrToStringUni(buf)?.Trim();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }
}
