using EegTelemetryHub.Core.Models;
using EegTelemetryHub.Core.Rules;
using Microsoft.Extensions.Configuration;

namespace EegTelemetryHub.Tests;

public sealed class TelemetryConfigurationTests
{
    [Fact]
    public void Alert_thresholds_bind_from_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TelemetryAlertThresholds:SignalQualityWarningBelowPercent"] = "70",
                ["TelemetryAlertThresholds:SignalQualityCriticalBelowPercent"] = "40"
            })
            .Build();
        var thresholds = configuration
            .GetSection("TelemetryAlertThresholds")
            .Get<TelemetryAlertThresholds>();
        Assert.NotNull(thresholds);

        var evaluator = new TelemetryAlertEvaluator(thresholds);
        var deviceId = Guid.NewGuid();
        var device = new DeviceProfile(deviceId, "Mock EEG", 8, 256);
        var reading = new TelemetryReading(
            deviceId,
            DateTimeOffset.UtcNow,
            8,
            256,
            75,
            0,
            DeviceConnectionState.Connected);

        var assessment = evaluator.Evaluate(reading, device);

        Assert.Equal(OperationalStatus.Normal, assessment.Status);
        Assert.Empty(assessment.Alerts);
    }
}
