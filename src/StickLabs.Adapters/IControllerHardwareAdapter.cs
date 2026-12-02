using StickLabs.Core.Curves;
using StickLabs.Core.Models;
using StickLabs.Hardware;

namespace StickLabs.Adapters;

public sealed record HardwareAuditReport(
    string AdapterId,
    string DeviceName,
    string VidPid,
    bool VendorChannelDetected,
    string? VendorChannelPath,
    ushort InputReportBytes,
    ushort OutputReportBytes,
    ushort FeatureReportBytes,
    bool OnboardWriteEnabled,
    string SafetyNotice);

public sealed record OnboardSlotConfig(
    int Slot,
    int PollingRateHz,
    StickCurveConfig LeftCurve,
    StickCurveConfig RightCurve,
    double LeftTriggerThreshold,
    double RightTriggerThreshold,
    string LeftStickTrajectory,
    string RightStickTrajectory,
    string RawSnapshotHex,
    DateTimeOffset ReadUtc);

public sealed record OnboardBackupRecord(
    string BackupFilePath,
    DateTimeOffset CreatedUtc,
    string DeviceName,
    string VidPid,
    int Slot,
    Dictionary<string, string> RawRegistersHex,
    OnboardSlotConfig Decoded);

public sealed record OnboardWriteResult(
    bool Success,
    int Slot,
    bool VerifiedAfterWrite,
    bool RolledBack,
    string? BackupFilePath,
    string Message,
    OnboardSlotConfig? VerifiedConfig);

public interface IControllerHardwareAdapter
{
    string AdapterId { get; }
    string DisplayName { get; }
    bool CanHandle(ushort vendorId, ushort productId);
    string ResolveFriendlyName(ushort vendorId, ushort productId, string? osProductName);
    ControllerCapabilities BuildCapabilities(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces);
    HardwareAuditReport RunReadOnlyAudit(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces);
    OnboardSlotConfig? ReadOnboardSlot(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, int slot, out string statusMessage);
    OnboardWriteResult WriteOnboardSlotWithBackup(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, int slot, OnboardSlotConfig desired, string backupDirectory);
    OnboardWriteResult RestoreOnboardBackup(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces, string backupFilePath);
}
