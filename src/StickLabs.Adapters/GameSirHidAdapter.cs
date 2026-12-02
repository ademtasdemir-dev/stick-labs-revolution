using System.Text.Json;
using StickLabs.Core.Curves;
using StickLabs.Core.Models;
using StickLabs.Hardware;

namespace StickLabs.Adapters;

/// <summary>
/// Modular hardware adapter for GameSir controllers (USB VID 0x3537).
/// Supports verified 64-byte HID onboard Read, Pre-Write Backup, Chunked Write,
/// Byte-for-Byte Verify after Write, and Automatic Rollback for GameSir G7 Pro 8K PC variants.
/// </summary>
public sealed class GameSirHidAdapter : IControllerHardwareAdapter
{
    public const ushort GameSirVendorId = 0x3537;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly HashSet<ushort> VerifiedG7Pro8KPids =
    [
        0x10B7, 0x10B9, // Championship Edition (wired / dongle)
        0x10C7, 0x10C8, // Nioh Edition
        0x10C5, 0x10C6, // Aimlabs Edition
        0x1032, 0x1033, // Royal2 Edition
        0x1034, 0x1035, // Black Edition
        0x0913, 0x0914  // White Edition
    ];

    private static readonly Dictionary<ushort, (string Name, int MaxHz)> KnownModels = new()
    {
        [0x10B7] = ("GameSir G7 Pro 8K (PC / CE)", 8000),
        [0x10B9] = ("GameSir G7 Pro 8K (Dongle)", 8000),
        [0x10C7] = ("GameSir G7 Pro 8K (Nioh)", 8000),
        [0x10C5] = ("GameSir G7 Pro 8K (Aimlabs)", 8000),
        [0x1032] = ("GameSir G7 Pro 8K (Royal2)", 8000),
        [0x1034] = ("GameSir G7 Pro 8K (Black)", 8000),
        [0x0913] = ("GameSir G7 Pro 8K (White)", 8000),
        [0x10A0] = ("GameSir G7 SE", 1000),
        [0x10A1] = ("GameSir G7 HE", 1000),
        [0x10C0] = ("GameSir Tarantula Pro 8K", 8000),
        [0x1080] = ("GameSir Cyclone 2", 1000),
        [0x1060] = ("GameSir T4 Kaleid", 1000)
    };

    private readonly object _hidLock = new();

    public string AdapterId => "gamesir-g7pro8k-hid-v2";
    public string DisplayName => "GameSir 8K Onboard Adapter (VID 0x3537)";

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
        var vendorIf = SelectVendorCommandInterface(interfaces);
        int maxHz = KnownModels.TryGetValue(productId, out var known) ? known.MaxHz : 1000;
        bool verified8k = VerifiedG7Pro8KPids.Contains(productId) && vendorIf is not null;

        return new ControllerCapabilities(
            HasUniversalTelemetry: true,
            HasVendorHidChannel: vendorIf is not null,
            SupportsOnboardRead: verified8k,
            SupportsOnboardWrite: verified8k,
            SupportsPollingRateConfig: verified8k,
            MaxPollingRateHz: maxHz,
            AdapterName: DisplayName,
            VendorChannelPath: vendorIf?.DevicePath,
            StatusSummary: verified8k
                ? $"Onboard Read/Write bereit (UsagePage 0x{vendorIf!.UsagePage:X4}, 64B Report, Pre Write Backup Pflicht)"
                : vendorIf is not null
                    ? $"Vendor HID erkannt (UsagePage 0x{vendorIf.UsagePage:X4}) · Modell nicht für 8K Write freigegeben (Fail Closed)"
                    : "Universal XInput/HID Modus aktiv");
    }

    public HardwareAuditReport RunReadOnlyAudit(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces)
    {
        var vendorIf = SelectVendorCommandInterface(interfaces);
        string name = ResolveFriendlyName(vendorId, productId, interfaces.FirstOrDefault()?.ProductName);
        bool verified8k = VerifiedG7Pro8KPids.Contains(productId) && vendorIf is not null;

        return new HardwareAuditReport(
            AdapterId,
            name,
            $"VID_{vendorId:X4} / PID_{productId:X4}",
            vendorIf is not null,
            vendorIf?.DevicePath,
            vendorIf?.InputReportBytes ?? 0,
            vendorIf?.OutputReportBytes ?? 0,
            vendorIf?.FeatureReportBytes ?? 0,
            OnboardWriteEnabled: verified8k,
            SafetyNotice: verified8k
                ? "Verifiziertes GameSir G7 Pro 8K Modell auf 64B HID Kanal erkannt. Jeder Schreibvorgang erzwingt ein Pre Write Rohdaten Backup, Byte für Byte Rücklese Prüfung und automatischen Rollback bei Abweichung."
                : "Fail Closed Schutz aktiv: Für diese PID liegt keine verifizierte 8K Registerkarte vor. Nur Universal Diagnose ist freigegeben.");
    }

    public OnboardSlotConfig? ReadOnboardSlot(
        ushort vendorId,
        ushort productId,
        IReadOnlyList<RawHidInterfaceInfo> interfaces,
        int slot,
        out string statusMessage)
    {
        if (!VerifiedG7Pro8KPids.Contains(productId))
        {
            statusMessage = $"PID 0x{productId:X4} ist nicht in der verifizierten G7 Pro 8K Geräteliste.";
            return null;
        }

        var vendorIf = SelectVendorCommandInterface(interfaces);
        if (vendorIf is null)
        {
            statusMessage = "Kein 64 Byte Vendor HID Kanal (UsagePage 0xFFF0) gefunden.";
            return null;
        }

        byte bank = (byte)Math.Clamp(slot, 1, 4);
        lock (_hidLock)
        {
            try
            {
                using var transport = HidVendorTransport.Open(vendorIf.DevicePath, Math.Max(64, (int)vendorIf.OutputReportBytes));
                var rawRegs = ReadAllTrackedRegisters(transport, bank, out string? readErr);
                if (rawRegs is null)
                {
                    statusMessage = readErr ?? "Controller antwortete nicht auf Register Leseanfrage (0x0F 0x04).";
                    return null;
                }

                var decoded = DecodeRegisters(bank, rawRegs);
                statusMessage = $"Slot {bank} erfolgreich vom Onboard Speicher gelesen ({decoded.PollingRateHz} Hz).";
                return decoded;
            }
            catch (Exception ex)
            {
                statusMessage = $"HID Lesefehler: {ex.Message}";
                return null;
            }
        }
    }

    public OnboardWriteResult WriteOnboardSlotWithBackup(
        ushort vendorId,
        ushort productId,
        IReadOnlyList<RawHidInterfaceInfo> interfaces,
        int slot,
        OnboardSlotConfig desired,
        string backupDirectory)
    {
        if (!VerifiedG7Pro8KPids.Contains(productId))
            return new OnboardWriteResult(false, slot, false, false, null, "Fail Closed: Modell nicht für Onboard Write verifiziert.", null);

        var vendorIf = SelectVendorCommandInterface(interfaces);
        if (vendorIf is null)
            return new OnboardWriteResult(false, slot, false, false, null, "Vendor HID Kanal nicht gefunden.", null);

        byte bank = (byte)Math.Clamp(slot, 1, 4);
        string deviceName = ResolveFriendlyName(vendorId, productId, vendorIf.ProductName);
        Directory.CreateDirectory(backupDirectory);

        lock (_hidLock)
        {
            try
            {
                using var transport = HidVendorTransport.Open(vendorIf.DevicePath, Math.Max(64, (int)vendorIf.OutputReportBytes));

                // STEP 1: MANDATORY PRE-WRITE READ & IMMUTABLE BACKUP
                var originalRegs = ReadAllTrackedRegisters(transport, bank, out string? readErr);
                if (originalRegs is null)
                {
                    return new OnboardWriteResult(
                        false, bank, false, false, null,
                        $"Abbruch vor Schreibvorgang (Fail Closed): Originalzustand von Slot {bank} konnte nicht gelesen werden ({readErr}). Keine Bytes geschrieben.",
                        null);
                }

                var originalDecoded = DecodeRegisters(bank, originalRegs);
                string backupPath = Path.Combine(backupDirectory, $"GameSir_Slot{bank}_{DateTime.Now:yyyyMMdd_HHmmss}.json");
                var backupRec = new OnboardBackupRecord(
                    backupPath,
                    DateTimeOffset.UtcNow,
                    deviceName,
                    $"VID_{vendorId:X4}/PID_{productId:X4}",
                    bank,
                    originalRegs.ToDictionary(kv => $"0x{kv.Key:X4}", kv => Convert.ToHexString(kv.Value)),
                    originalDecoded);

                string tmpPath = backupPath + ".tmp";
                File.WriteAllText(tmpPath, JsonSerializer.Serialize(backupRec, JsonOpts));
                File.Move(tmpPath, backupPath, overwrite: true);

                // STEP 2: BUILD DESIRED REGISTER PAYLOADS
                var targetRegs = EncodeDesiredRegisters(desired, originalRegs);

                // STEP 3: SERIALIZED CHUNKED WRITE WITH PACING
                if (!WriteRegisterMap(transport, bank, targetRegs, out string? writeErr))
                {
                    bool rolled = WriteRegisterMap(transport, bank, originalRegs, out _);
                    return new OnboardWriteResult(
                        false, bank, false, rolled, backupPath,
                        $"Schreibfehler: {writeErr}. Automatischer Rollback: {(rolled ? "erfolgreich" : "fehlgeschlagen")}.",
                        null);
                }

                // STEP 4: MANDATORY VERIFY AFTER WRITE (BYTE-FOR-BYTE)
                Thread.Sleep(40);
                var verifyRegs = ReadAllTrackedRegisters(transport, bank, out string? verifyErr);
                string mismatchDetail = string.Empty;
                if (verifyRegs is null || !RegistersMatch(targetRegs, verifyRegs, out mismatchDetail))
                {
                    bool rolled = WriteRegisterMap(transport, bank, originalRegs, out _);
                    return new OnboardWriteResult(
                        false, bank, false, rolled, backupPath,
                        $"Verifikation nach Schreiben fehlgeschlagen ({verifyErr ?? mismatchDetail}). Originalzustand automatisch wiederhergestellt: {(rolled ? "JA" : "NEIN")}.",
                        null);
                }

                var verifiedConfig = DecodeRegisters(bank, verifyRegs);
                return new OnboardWriteResult(
                    true, bank, true, false, backupPath,
                    $"Slot {bank} erfolgreich in den Onboard Speicher geschrieben, Byte für Byte verifiziert und Pre Write Backup gesichert.",
                    verifiedConfig);
            }
            catch (Exception ex)
            {
                return new OnboardWriteResult(false, bank, false, false, null, $"HID Schreibfehler: {ex.Message}", null);
            }
        }
    }

    public OnboardWriteResult RestoreOnboardBackup(
        ushort vendorId,
        ushort productId,
        IReadOnlyList<RawHidInterfaceInfo> interfaces,
        string backupFilePath)
    {
        if (!File.Exists(backupFilePath))
            return new OnboardWriteResult(false, 1, false, false, backupFilePath, "Backup Datei nicht gefunden.", null);

        var rec = JsonSerializer.Deserialize<OnboardBackupRecord>(File.ReadAllText(backupFilePath), JsonOpts);
        if (rec is null || rec.RawRegistersHex.Count == 0)
            return new OnboardWriteResult(false, 1, false, false, backupFilePath, "Backup Datei ist ungültig.", null);

        var vendorIf = SelectVendorCommandInterface(interfaces);
        if (vendorIf is null || !VerifiedG7Pro8KPids.Contains(productId))
            return new OnboardWriteResult(false, rec.Slot, false, false, backupFilePath, "Verifizierter Vendor HID Kanal nicht verbunden.", null);

        var regs = new Dictionary<ushort, byte[]>();
        foreach (var kv in rec.RawRegistersHex)
        {
            ushort addr = Convert.ToUInt16(kv.Key.Replace("0x", ""), 16);
            regs[addr] = Convert.FromHexString(kv.Value);
        }

        byte bank = (byte)Math.Clamp(rec.Slot, 1, 4);
        lock (_hidLock)
        {
            try
            {
                using var transport = HidVendorTransport.Open(vendorIf.DevicePath, Math.Max(64, (int)vendorIf.OutputReportBytes));
                if (!WriteRegisterMap(transport, bank, regs, out string? err))
                    return new OnboardWriteResult(false, bank, false, false, backupFilePath, $"Rollback Schreibfehler: {err}", null);

                Thread.Sleep(40);
                var verifyRegs = ReadAllTrackedRegisters(transport, bank, out _);
                bool ok = verifyRegs is not null && RegistersMatch(regs, verifyRegs, out _);
                return new OnboardWriteResult(
                    ok, bank, ok, true, backupFilePath,
                    ok ? $"Hardware Backup für Slot {bank} vollständig wiederhergestellt und verifiziert." : "Rollback geschrieben, Rücklese Verifikation unvollständig.",
                    verifyRegs is not null ? DecodeRegisters(bank, verifyRegs) : null);
            }
            catch (Exception ex)
            {
                return new OnboardWriteResult(false, bank, false, false, backupFilePath, $"Rollback Fehler: {ex.Message}", null);
            }
        }
    }

    private static RawHidInterfaceInfo? SelectVendorCommandInterface(IReadOnlyList<RawHidInterfaceInfo> interfaces) =>
        interfaces.FirstOrDefault(i => i.UsagePage == 0xFFF0 && i.OutputReportBytes >= 64)
        ?? interfaces.FirstOrDefault(i => i.IsVendorDefined && i.OutputReportBytes >= 64)
        ?? interfaces.FirstOrDefault(i => i.IsVendorDefined);

    private static Dictionary<ushort, byte[]>? ReadAllTrackedRegisters(HidVendorTransport transport, byte bank, out string? error)
    {
        error = null;
        // Send brief heartbeat so the controller activates its command listener
        transport.WriteReport(GameSirG7Pro8KProtocol.BuildHeartbeatPacket());
        Thread.Sleep(25);
        transport.FlushInput();

        var requests = new (ushort Addr, byte Len)[]
        {
            (GameSirG7Pro8KProtocol.RegPollRate, 1),
            (GameSirG7Pro8KProtocol.RegLtDzMin, 4),   // LT min (2B) + max (2B)
            (GameSirG7Pro8KProtocol.RegRtDzMin, 4),   // RT min (2B) + max (2B)
            (GameSirG7Pro8KProtocol.RegLsTraj, 25),   // 0x0395..0x03AD (Traj + DZ + ADZ + Curve 14B)
            (GameSirG7Pro8KProtocol.RegRsTraj, 25)    // 0x03B9..0x03D1 (Traj + DZ + ADZ + Curve 14B)
        };

        var result = new Dictionary<ushort, byte[]>();
        foreach (var (addr, len) in requests)
        {
            byte[]? got = ReadSingleRegisterWithRetry(transport, bank, addr, len);
            if (got is null)
            {
                error = $"Timeout beim Lesen von Bank {bank} Register 0x{addr:X4} ({len}B).";
                return null;
            }
            result[addr] = got;
            Thread.Sleep(18);
        }
        return result;
    }

    private static byte[]? ReadSingleRegisterWithRetry(HidVendorTransport transport, byte bank, ushort addr, byte len)
    {
        byte[] req = GameSirG7Pro8KProtocol.BuildReadPacket(bank, addr, len);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (!transport.WriteReport(req, 400))
                continue;

            var deadline = DateTime.UtcNow.AddMilliseconds(450);
            while (DateTime.UtcNow < deadline)
            {
                byte[]? pkt = transport.ReadReport(150);
                if (pkt is null) break;
                if (GameSirG7Pro8KProtocol.TryParseReadReply(pkt, bank, addr, len, out byte[] data))
                    return data;
            }
            Thread.Sleep(25);
        }
        return null;
    }

    private static bool WriteRegisterMap(HidVendorTransport transport, byte bank, Dictionary<ushort, byte[]> regs, out string? error)
    {
        error = null;
        foreach (var kv in regs)
        {
            byte[] pkt = GameSirG7Pro8KProtocol.BuildWritePacket(bank, kv.Key, kv.Value);
            if (!transport.WriteReport(pkt, 500))
            {
                error = $"Schreiben auf Register 0x{kv.Key:X4} fehlgeschlagen.";
                return false;
            }
            Thread.Sleep(25); // Required controller pacing (prevents dropped back-to-back commands)
        }
        return true;
    }

    private static Dictionary<ushort, byte[]> EncodeDesiredRegisters(OnboardSlotConfig desired, Dictionary<ushort, byte[]> baseline)
    {
        var target = new Dictionary<ushort, byte[]>();

        target[GameSirG7Pro8KProtocol.RegPollRate] = [GameSirG7Pro8KProtocol.EncodePollingRate(desired.PollingRateHz)];

        byte[] lt = (byte[])baseline[GameSirG7Pro8KProtocol.RegLtDzMin].Clone();
        var ltMin = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(desired.LeftTriggerThreshold);
        lt[0] = ltMin[0];
        lt[1] = ltMin[1];
        target[GameSirG7Pro8KProtocol.RegLtDzMin] = lt;

        byte[] rt = (byte[])baseline[GameSirG7Pro8KProtocol.RegRtDzMin].Clone();
        var rtMin = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(desired.RightTriggerThreshold);
        rt[0] = rtMin[0];
        rt[1] = rtMin[1];
        target[GameSirG7Pro8KProtocol.RegRtDzMin] = rt;

        target[GameSirG7Pro8KProtocol.RegLsTraj] = PatchStickBlock(
            baseline[GameSirG7Pro8KProtocol.RegLsTraj],
            desired.LeftCurve,
            desired.LeftStickTrajectory);

        target[GameSirG7Pro8KProtocol.RegRsTraj] = PatchStickBlock(
            baseline[GameSirG7Pro8KProtocol.RegRsTraj],
            desired.RightCurve,
            desired.RightStickTrajectory);

        return target;
    }

    private static byte[] PatchStickBlock(byte[] baseline25, StickCurveConfig curve, string trajectory)
    {
        // Offsets relative to RegLsTraj (0x0395):
        // +0: Traj (1B), +2: DzMin (2B), +4: DzMax (2B), +6: AdzMin (2B), +8: AdzMax (2B), +11..+24: Curve (14B)
        byte[] block = (byte[])baseline25.Clone();
        block[0] = trajectory.Equals("Raw", StringComparison.OrdinalIgnoreCase) ? (byte)0x01 : (byte)0x00;

        var dzMin = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(curve.InnerDeadzone);
        var dzMax = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(curve.OuterDeadzone);
        var adzMin = GameSirG7Pro8KProtocol.EncodeDeadzoneWide(curve.AntiDeadzone);

        block[2] = dzMin[0]; block[3] = dzMin[1];
        block[4] = dzMax[0]; block[5] = dzMax[1];
        block[6] = adzMin[0]; block[7] = adzMin[1];

        byte[] curve14 = GameSirG7Pro8KProtocol.EncodeStickCurve5Pt(curve);
        Array.Copy(curve14, 0, block, 11, 14);
        return block;
    }

    private static OnboardSlotConfig DecodeRegisters(byte bank, Dictionary<ushort, byte[]> regs)
    {
        int hz = GameSirG7Pro8KProtocol.DecodePollingRate(regs[GameSirG7Pro8KProtocol.RegPollRate][0]);
        byte[] lt = regs[GameSirG7Pro8KProtocol.RegLtDzMin];
        byte[] rt = regs[GameSirG7Pro8KProtocol.RegRtDzMin];
        byte[] ls = regs[GameSirG7Pro8KProtocol.RegLsTraj];
        byte[] rs = regs[GameSirG7Pro8KProtocol.RegRsTraj];

        double ltMin = GameSirG7Pro8KProtocol.DecodeDeadzoneWide(lt[0], lt[1]);
        double rtMin = GameSirG7Pro8KProtocol.DecodeDeadzoneWide(rt[0], rt[1]);

        var leftCurve = GameSirG7Pro8KProtocol.DecodeStickCurve5Pt(
            ls.AsSpan(11, 14),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(ls[2], ls[3]),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(ls[4], ls[5]),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(ls[6], ls[7]),
            "Onboard Links");

        var rightCurve = GameSirG7Pro8KProtocol.DecodeStickCurve5Pt(
            rs.AsSpan(11, 14),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(rs[2], rs[3]),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(rs[4], rs[5]),
            GameSirG7Pro8KProtocol.DecodeDeadzoneWide(rs[6], rs[7]),
            "Onboard Rechts");

        string snapshotHex = string.Join(" | ", regs.Select(kv => $"0x{kv.Key:X4}:{Convert.ToHexString(kv.Value)}"));

        return new OnboardSlotConfig(
            bank,
            hz,
            leftCurve,
            rightCurve,
            ltMin,
            rtMin,
            ls[0] == 1 ? "Raw" : "Circle",
            rs[0] == 1 ? "Raw" : "Circle",
            snapshotHex,
            DateTimeOffset.UtcNow);
    }

    private static bool RegistersMatch(Dictionary<ushort, byte[]> expected, Dictionary<ushort, byte[]> actual, out string detail)
    {
        foreach (var kv in expected)
        {
            if (!actual.TryGetValue(kv.Key, out byte[]? got) || !kv.Value.AsSpan().SequenceEqual(got))
            {
                detail = $"Abweichung an Register 0x{kv.Key:X4}";
                return false;
            }
        }
        detail = string.Empty;
        return true;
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
        [0x37D7] = "Flydigi",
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

    public OnboardSlotConfig? ReadOnboardSlot(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, int slot, out string statusMessage)
    {
        statusMessage = "Onboard Lesen wird für dieses Modell aktuell nicht unterstützt (Universal Modus).";
        return null;
    }

    public OnboardWriteResult WriteOnboardSlotWithBackup(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, int slot, OnboardSlotConfig desired, string backupDirectory) =>
        new(false, slot, false, false, null, "Onboard Schreiben wird für dieses Modell aktuell nicht unterstützt (Universal Modus).", null);

    public OnboardWriteResult RestoreOnboardBackup(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, string backupFilePath) =>
        new(false, 1, false, false, backupFilePath, "Onboard Wiederherstellung für dieses Modell nicht verfügbar.", null);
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
        var matching = GetInterfaces(vendorId, productId);
        if (matching.Count == 0) return null;
        return Resolve(vendorId, productId).RunReadOnlyAudit(vendorId, productId, matching);
    }

    public OnboardSlotConfig? ReadOnboardSlot(ushort vendorId, ushort productId, int slot, out string message)
    {
        var matching = GetInterfaces(vendorId, productId);
        if (matching.Count == 0)
        {
            message = "Controller HID Schnittstelle nicht gefunden.";
            return null;
        }
        return Resolve(vendorId, productId).ReadOnboardSlot(vendorId, productId, matching, slot, out message);
    }

    public OnboardWriteResult WriteOnboardSlotWithBackup(ushort vendorId, ushort productId, int slot, OnboardSlotConfig desired, string backupDir)
    {
        var matching = GetInterfaces(vendorId, productId);
        if (matching.Count == 0)
            return new OnboardWriteResult(false, slot, false, false, null, "Controller HID Schnittstelle nicht gefunden.", null);
        return Resolve(vendorId, productId).WriteOnboardSlotWithBackup(vendorId, productId, matching, slot, desired, backupDir);
    }

    public OnboardWriteResult RestoreOnboardBackup(ushort vendorId, ushort productId, string backupFilePath)
    {
        var matching = GetInterfaces(vendorId, productId);
        if (matching.Count == 0)
            return new OnboardWriteResult(false, 1, false, false, backupFilePath, "Controller HID Schnittstelle nicht gefunden.", null);
        return Resolve(vendorId, productId).RestoreOnboardBackup(vendorId, productId, matching, backupFilePath);
    }

    private static List<RawHidInterfaceInfo> GetInterfaces(ushort vendorId, ushort productId) =>
        HidDeviceEnumerator.EnumerateHidInterfaces()
            .Where(i => i.VendorId == vendorId && i.ProductId == productId)
            .ToList();
}
