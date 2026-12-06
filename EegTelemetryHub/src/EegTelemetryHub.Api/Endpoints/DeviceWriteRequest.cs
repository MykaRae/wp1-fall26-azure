namespace EegTelemetryHub.Api.Endpoints;

public sealed record DeviceWriteRequest
{
    public string? DisplayName { get; init; }
    public int ConfiguredChannelCount { get; init; }
    public int ExpectedSampleRateHz { get; init; }
    public bool IsEnabled { get; init; } = true;
}
