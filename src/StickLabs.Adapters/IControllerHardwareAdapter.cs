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

public interface IControllerHardwareAdapter
{
    string AdapterId { get; }
    string DisplayName { get; }
    bool CanHandle(ushort vendorId, ushort productId);
    string ResolveFriendlyName(ushort vendorId, ushort productId, string? osProductName);
    ControllerCapabilities BuildCapabilities(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces);
    HardwareAuditReport RunReadOnlyAudit(ushort vendorId, ushort productId, IReadOnlyList<RawHidInterfaceInfo> interfaces);
}
