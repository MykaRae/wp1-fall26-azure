namespace EegTelemetryHub.Core.Models;

public sealed record TelemetryReading(
    Guid DeviceId,
    DateTimeOffset ObservedAtUtc,
    int ActiveChannelCount,
    int SampleRateHz,
    double SignalQualityPercent,
    int DroppedPacketCount,
    DeviceConnectionState ConnectionState);

public enum DeviceConnectionState
{
    Connected,
    Disconnected
}
