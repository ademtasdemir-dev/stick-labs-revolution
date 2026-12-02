namespace StickLabs.Core.Models;

public readonly record struct StickVector(
    double X,
    double Y,
    double Magnitude,
    double AngleDeg,
    short RawX,
    short RawY);

public sealed record ControllerCapabilities(
    bool HasUniversalTelemetry,
    bool HasVendorHidChannel,
    bool SupportsOnboardRead,
    bool SupportsOnboardWrite,
    bool SupportsPollingRateConfig,
    int MaxPollingRateHz,
    string AdapterName,
    string? VendorChannelPath,
    string StatusSummary);

public sealed record ControllerDeviceInfo(
    string Id,
    string Name,
    ushort VendorId,
    ushort ProductId,
    string VidHex,
    string PidHex,
    string Transport,
    int? XInputSlot,
    bool IsConnected,
    ControllerCapabilities Capabilities);

public sealed record ControllerStateFrame(
    long TimestampTicks,
    string DeviceId,
    string InputSource,
    StickVector LeftStick,
    StickVector RightStick,
    double LeftTrigger,
    double RightTrigger,
    uint ButtonsMask,
    IReadOnlyList<string> ActiveButtons,
    double LivePollingHz,
    double LiveIntervalMs,
    double LiveP99IntervalMs);
