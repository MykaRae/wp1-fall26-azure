using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Core.Rules;

public sealed class TelemetryAlertEvaluator
{
    private readonly TelemetryAlertThresholds _thresholds;

    public TelemetryAlertEvaluator(TelemetryAlertThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        thresholds.Validate();
        _thresholds = thresholds;
    }

    public TelemetryAssessment Evaluate(TelemetryReading reading, DeviceProfile device)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(device);

        if (reading.DeviceId != device.DeviceId)
        {
            throw new ArgumentException("The reading must belong to the supplied device.", nameof(reading));
        }

        var alerts = new List<TelemetryAlert>();

        if (reading.ConnectionState == DeviceConnectionState.Disconnected)
        {
            alerts.Add(new(
                TelemetryAlertCode.ConnectionLost,
                AlertSeverity.Critical,
                "The simulated device is disconnected."));
        }

        if (reading.ActiveChannelCount < device.ConfiguredChannelCount)
        {
            alerts.Add(new(
                TelemetryAlertCode.ChannelCountMismatch,
                AlertSeverity.Warning,
                "Fewer channels are active than the device profile expects."));
        }

        if (reading.SampleRateHz != device.ExpectedSampleRateHz)
        {
            alerts.Add(new(
                TelemetryAlertCode.SampleRateMismatch,
                AlertSeverity.Warning,
                "The sample rate differs from the device profile."));
        }

        if (reading.SignalQualityPercent < _thresholds.SignalQualityCriticalBelowPercent)
        {
            alerts.Add(new(
                TelemetryAlertCode.SignalQualityCritical,
                AlertSeverity.Critical,
                "The simulated signal-quality score is below the critical threshold."));
        }
        else if (reading.SignalQualityPercent < _thresholds.SignalQualityWarningBelowPercent)
        {
            alerts.Add(new(
                TelemetryAlertCode.SignalQualityWarning,
                AlertSeverity.Warning,
                "The simulated signal-quality score is below the warning threshold."));
        }

        if (reading.DroppedPacketCount >= _thresholds.DroppedPacketsCriticalAt)
        {
            alerts.Add(new(
                TelemetryAlertCode.DroppedPacketsCritical,
                AlertSeverity.Critical,
                "The dropped-packet count reached the critical threshold."));
        }
        else if (reading.DroppedPacketCount >= _thresholds.DroppedPacketsWarningAt)
        {
            alerts.Add(new(
                TelemetryAlertCode.DroppedPacketsWarning,
                AlertSeverity.Warning,
                "The dropped-packet count reached the warning threshold."));
        }

        var status = alerts.Any(alert => alert.Severity == AlertSeverity.Critical)
            ? OperationalStatus.Critical
            : alerts.Count > 0
                ? OperationalStatus.Warning
                : OperationalStatus.Normal;

        return new TelemetryAssessment(status, alerts);
    }
}
