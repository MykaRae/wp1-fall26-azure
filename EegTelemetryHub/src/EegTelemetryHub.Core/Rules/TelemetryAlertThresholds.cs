namespace EegTelemetryHub.Core.Rules;

public sealed class TelemetryAlertThresholds
{
    public double SignalQualityWarningBelowPercent { get; set; } = 80;
    public double SignalQualityCriticalBelowPercent { get; set; } = 50;
    public int DroppedPacketsWarningAt { get; set; } = 5;
    public int DroppedPacketsCriticalAt { get; set; } = 20;

    public void Validate()
    {
        if (!double.IsFinite(SignalQualityWarningBelowPercent)
            || SignalQualityWarningBelowPercent <= 0
            || SignalQualityWarningBelowPercent > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SignalQualityWarningBelowPercent),
                "The signal-quality warning threshold must be greater than 0 and at most 100.");
        }

        if (!double.IsFinite(SignalQualityCriticalBelowPercent)
            || SignalQualityCriticalBelowPercent < 0
            || SignalQualityCriticalBelowPercent >= SignalQualityWarningBelowPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SignalQualityCriticalBelowPercent),
                "The signal-quality critical threshold must be nonnegative and below the warning threshold.");
        }

        if (DroppedPacketsWarningAt <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DroppedPacketsWarningAt),
                "The dropped-packet warning threshold must be greater than zero.");
        }

        if (DroppedPacketsCriticalAt <= DroppedPacketsWarningAt)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DroppedPacketsCriticalAt),
                "The dropped-packet critical threshold must be above the warning threshold.");
        }
    }
}
