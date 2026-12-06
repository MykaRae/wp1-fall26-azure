using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Api.Endpoints;

public sealed record TelemetryIngestRequest
{
    public DateTimeOffset ObservedAtUtc { get; init; }
    public int ActiveChannelCount { get; init; }
    public int SampleRateHz { get; init; }
    public double SignalQualityPercent { get; init; }
    public int DroppedPacketCount { get; init; }
    public DeviceConnectionState ConnectionState { get; init; } = DeviceConnectionState.Connected;
}
