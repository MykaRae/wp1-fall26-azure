using EegTelemetryHub.Core.Models;
using EegTelemetryHub.Core.Rules;
using EegTelemetryHub.Core.Validation;

namespace EegTelemetryHub.Tests;

public sealed class TelemetryDomainTests
{
    private static readonly Guid DeviceId = Guid.Parse("1cda9496-825f-44d0-999f-e6558a890b96");
    private readonly DeviceProfile _device = new(DeviceId, "Mock EEG", 8, 256);
    private readonly TelemetryAlertEvaluator _evaluator = new(new TelemetryAlertThresholds());

    [Fact]
    public void Validator_accepts_a_valid_reading()
    {
        var result = TelemetryValidator.Validate(CreateReading(), _device);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData(80, OperationalStatus.Normal)]
    [InlineData(79.99, OperationalStatus.Warning)]
    [InlineData(50, OperationalStatus.Warning)]
    [InlineData(49.99, OperationalStatus.Critical)]
    public void Signal_quality_thresholds_have_explicit_boundaries(
        double quality,
        OperationalStatus expectedStatus)
    {
        var assessment = _evaluator.Evaluate(
            CreateReading(signalQualityPercent: quality),
            _device);

        Assert.Equal(expectedStatus, assessment.Status);
    }

    [Theory]
    [InlineData(4, OperationalStatus.Normal)]
    [InlineData(5, OperationalStatus.Warning)]
    [InlineData(19, OperationalStatus.Warning)]
    [InlineData(20, OperationalStatus.Critical)]
    public void Dropped_packet_thresholds_have_explicit_boundaries(
        int droppedPackets,
        OperationalStatus expectedStatus)
    {
        var assessment = _evaluator.Evaluate(
            CreateReading(droppedPacketCount: droppedPackets),
            _device);

        Assert.Equal(expectedStatus, assessment.Status);
    }

    [Fact]
    public void Evaluator_uses_configurable_thresholds()
    {
        var evaluator = new TelemetryAlertEvaluator(new TelemetryAlertThresholds
        {
            SignalQualityWarningBelowPercent = 70,
            SignalQualityCriticalBelowPercent = 40
        });

        var assessment = evaluator.Evaluate(
            CreateReading(signalQualityPercent: 69),
            _device);

        Assert.Equal(OperationalStatus.Warning, assessment.Status);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.SignalQualityWarning);
    }

    [Fact]
    public void Critical_alert_takes_precedence_and_all_alerts_are_returned()
    {
        var assessment = _evaluator.Evaluate(
            CreateReading(
                activeChannelCount: 7,
                signalQualityPercent: 49,
                droppedPacketCount: 5,
                connectionState: DeviceConnectionState.Disconnected),
            _device);

        Assert.Equal(OperationalStatus.Critical, assessment.Status);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.ConnectionLost);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.ChannelCountMismatch);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.SignalQualityCritical);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.DroppedPacketsWarning);
    }

    [Fact]
    public void Sample_rate_mismatch_creates_a_warning()
    {
        var assessment = _evaluator.Evaluate(
            CreateReading(sampleRateHz: 250),
            _device);

        Assert.Equal(OperationalStatus.Warning, assessment.Status);
        Assert.Contains(assessment.Alerts, alert => alert.Code == TelemetryAlertCode.SampleRateMismatch);
    }

    [Fact]
    public void Evaluator_rejects_a_reading_for_a_different_device()
    {
        var reading = CreateReading() with { DeviceId = Guid.NewGuid() };

        Assert.Throws<ArgumentException>(() => _evaluator.Evaluate(reading, _device));
    }

    [Fact]
    public void Validator_reports_invalid_telemetry_fields()
    {
        var reading = CreateReading(
            activeChannelCount: 9,
            sampleRateHz: 0,
            signalQualityPercent: double.NaN,
            droppedPacketCount: -1) with
        {
            ObservedAtUtc = default
        };

        var result = TelemetryValidator.Validate(reading, _device);

        Assert.False(result.IsValid);
        Assert.Equal(5, result.Errors.Count);
    }

    [Fact]
    public void Validator_rejects_a_disabled_device_profile()
    {
        var disabledDevice = _device with { IsEnabled = false };

        var result = TelemetryValidator.Validate(CreateReading(), disabledDevice);

        Assert.Contains("The device profile is disabled.", result.Errors);
    }

    [Fact]
    public void Alert_thresholds_reject_an_invalid_order()
    {
        var thresholds = new TelemetryAlertThresholds
        {
            SignalQualityWarningBelowPercent = 50,
            SignalQualityCriticalBelowPercent = 50
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => new TelemetryAlertEvaluator(thresholds));
    }

    private static TelemetryReading CreateReading(
        int activeChannelCount = 8,
        int sampleRateHz = 256,
        double signalQualityPercent = 90,
        int droppedPacketCount = 0,
        DeviceConnectionState connectionState = DeviceConnectionState.Connected)
    {
        return new TelemetryReading(
            DeviceId,
            DateTimeOffset.UtcNow,
            activeChannelCount,
            sampleRateHz,
            signalQualityPercent,
            droppedPacketCount,
            connectionState);
    }
}
