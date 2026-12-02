using StickLabs.Core.Models;
using StickLabs.Hardware;

namespace StickLabs.Adapters;

/// <summary>
/// Modular hardware adapter for GameSir controllers (USB VID 0x3537).
/// Currently operates in strict Read-Only Audit Mode (Fail-Closed) until per-model
/// onboard write verification is completed in Phase 4.
/// </summary>
public sealed class GameSirHidAdapter : IControllerHardwareAdapter
{
    public const ushort GameSirVendorId = 0x3537;

    private static readonly Dictionary<ushort, (string Name, int MaxHz)> KnownModels = new()
    {
        [0x10B7] = ("GameSir G7 Pro 8K (PC / CE)", 8000),
        [0x10B6] = ("GameSir G7 Pro", 8000),
        [0x10A0] = ("GameSir G7 SE", 1000),
        [0x10A1] = ("GameSir G7 HE", 1000),
        [0x10C0] = ("GameSir Tarantula Pro 8K", 8000),
        [0x1080] = ("GameSir Cyclone 2", 1000),
        [0x1060] = ("GameSir T4 Kaleid", 1000)
    };

    public string AdapterId => "gamesir-hid-v1";
    public string DisplayName => "GameSir HID Adapter (VID 0x3537)";

    public bool CanHandle(ushort vendorId, ushort productId) => vendorId == GameSirVendorId;

    public string ResolveFriendlyName(ushort vendorId, ushort productId, string? osProductName)
    {
        if (KnownModels.TryGetValue(productId, out var known))
            return known.Name;
        return string.IsNullOrWhiteSpace(osProductName)
            ? $"GameSir Controller (PID 0x{productId:X4})"
            : osProductName;
    }

    public ControllerCapabilities BuildCapabilities(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces)
    {
        var vendorIf = interfaces.FirstOrDefault(i => i.IsVendorDefined);
        int maxHz = KnownModels.TryGetValue(productId, out var known) ? known.MaxHz : 1000;

        return new ControllerCapabilities(
            HasUniversalTelemetry: true,
            HasVendorHidChannel: vendorIf is not null,
            SupportsOnboardRead: vendorIf is not null,
            SupportsOnboardWrite: false, // Phase 4 Fail-Closed until verified checksum write test
            SupportsPollingRateConfig: false,
            MaxPollingRateHz: maxHz,
            AdapterName: DisplayName,
            VendorChannelPath: vendorIf?.DevicePath,
            StatusSummary: vendorIf is not null
                ? $"Vendor HID erkannt (UsagePage 0x{vendorIf.UsagePage:X4}, {vendorIf.OutputReportBytes}B Report) · Read Only Audit aktiv"
                : "Universal XInput/HID Modus aktiv");
    }

    public HardwareAuditReport RunReadOnlyAudit(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces)
    {
        var vendorIf = interfaces.FirstOrDefault(i => i.IsVendorDefined);
        string name = ResolveFriendlyName(vendorId, productId, interfaces.FirstOrDefault()?.ProductName);

        return new HardwareAuditReport(
            AdapterId,
            name,
            $"VID_{vendorId:X4} / PID_{productId:X4}",
            vendorIf is not null,
            vendorIf?.DevicePath,
            vendorIf?.InputReportBytes ?? 0,
            vendorIf?.OutputReportBytes ?? 0,
            vendorIf?.FeatureReportBytes ?? 0,
            OnboardWriteEnabled: false,
            SafetyNotice: vendorIf is not null
                ? "Vendor HID Steuerkanal lokal erkannt. Schreibzugriff bleibt im Fail Closed Modus bis zur expliziten Phase 4 Verifikation gesperrt; kein Risiko für Onboard Speicher."
                : "Kein Vendor HID Steuerkanal sichtbar (Controller vermutlich im reinen XInput Modus). Universal Diagnose und 8000 Hz Benchmark sind vollständig verfügbar.");
    }
}

public sealed class UniversalHidAdapter : IControllerHardwareAdapter
{
    private static readonly Dictionary<ushort, string> KnownVendors = new()
    {
        [0x1532] = "Razer",
        [0x045E] = "Microsoft Xbox",
        [0x054C] = "Sony DualSense",
        [0x04B4] = "Flydigi",
        [0x2DC8] = "8BitDo"
    };

    public string AdapterId => "universal-win32-v1";
    public string DisplayName => "Universal Windows Input Adapter";

    public bool CanHandle(ushort vendorId, ushort productId) => true;

    public string ResolveFriendlyName(ushort vendorId, ushort productId, string? osProductName)
    {
        if (!string.IsNullOrWhiteSpace(osProductName)) return osProductName;
        if (KnownVendors.TryGetValue(vendorId, out string? brand))
            return $"{brand} Controller (0x{productId:X4})";
        return $"USB Gamecontroller (VID_{vendorId:X4} / PID_{productId:X4})";
    }

    public ControllerCapabilities BuildCapabilities(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces) =>
        new(
            HasUniversalTelemetry: true,
            HasVendorHidChannel: interfaces.Any(i => i.IsVendorDefined),
            SupportsOnboardRead: false,
            SupportsOnboardWrite: false,
            SupportsPollingRateConfig: false,
            MaxPollingRateHz: 1000,
            AdapterName: DisplayName,
            VendorChannelPath: interfaces.FirstOrDefault(i => i.IsVendorDefined)?.DevicePath,
            StatusSummary: "Universal Modus: Live Telemetrie, Circularity, Polling Benchmark, Kurven Simulation & OBS Overlay aktiv");

    public HardwareAuditReport RunReadOnlyAudit(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces)
    {
        var first = interfaces.FirstOrDefault();
        return new HardwareAuditReport(
            AdapterId,
            ResolveFriendlyName(vendorId, productId, first?.ProductName),
            $"VID_{vendorId:X4} / PID_{productId:X4}",
            interfaces.Any(i => i.IsVendorDefined),
            interfaces.FirstOrDefault(i => i.IsVendorDefined)?.DevicePath,
            first?.InputReportBytes ?? 0,
            first?.OutputReportBytes ?? 0,
            first?.FeatureReportBytes ?? 0,
            OnboardWriteEnabled: false,
            SafetyNotice: "Universeller Diagnose Modus aktiv. Alle Mess, Kurven Simulations und OBS Overlay Funktionen stehen ohne Treiberänderungen bereit.");
    }
}

public sealed class AdapterRegistry
{
    private readonly IReadOnlyList<IControllerHardwareAdapter> _adapters =
    [
        new GameSirHidAdapter(),
        new UniversalHidAdapter()
    ];

    public IControllerHardwareAdapter Resolve(ushort vendorId, ushort productId) =>
        _adapters.First(a => a.CanHandle(vendorId, productId));

    public IReadOnlyList<ControllerDeviceInfo> DiscoverControllers()
    {
        var allInterfaces = HidDeviceEnumerator.EnumerateHidInterfaces();
        var grouped = allInterfaces
            .GroupBy(i => (i.VendorId, i.ProductId))
            .Where(g => g.Any(i => i.IsGamepadOrJoystick) || g.Key.VendorId == GameSirHidAdapter.GameSirVendorId)
            .ToList();

        var devices = new List<ControllerDeviceInfo>();
        int xSlot = 0;

        foreach (var group in grouped)
        {
            var items = group.ToList();
            var adapter = Resolve(group.Key.VendorId, group.Key.ProductId);
            string? osName = items.Select(i => i.ProductName).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            string name = adapter.ResolveFriendlyName(group.Key.VendorId, group.Key.ProductId, osName);
            var caps = adapter.BuildCapabilities(group.Key.VendorId, group.Key.ProductId, items);

            devices.Add(new ControllerDeviceInfo(
                Id: $"{group.Key.VendorId:X4}:{group.Key.ProductId:X4}",
                Name: name,
                VendorId: group.Key.VendorId,
                ProductId: group.Key.ProductId,
                VidHex: $"0x{group.Key.VendorId:X4}",
                PidHex: $"0x{group.Key.ProductId:X4}",
                Transport: "USB HID / XInput",
                XInputSlot: xSlot < 4 ? xSlot++ : null,
                IsConnected: true,
                Capabilities: caps));
        }

        return devices;
    }

    public HardwareAuditReport? RunAuditForDevice(ushort vendorId, ushort productId)
    {
        var matching = HidDeviceEnumerator.EnumerateHidInterfaces()
            .Where(i => i.VendorId == vendorId && i.ProductId == productId)
            .ToList();
        if (matching.Count == 0) return null;
        return Resolve(vendorId, productId).RunReadOnlyAudit(vendorId, productId, matching);
    }
}
