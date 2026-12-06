namespace EegTelemetryHub.Core.Models;

public sealed record DeviceProfile(
    Guid DeviceId,
    string DisplayName,
    int ConfiguredChannelCount,
    int ExpectedSampleRateHz,
    bool IsEnabled = true);
