using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Core.Validation;

public static class TelemetryValidator
{
    public static TelemetryValidationResult Validate(TelemetryReading reading, DeviceProfile device)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(device);

        var errors = new List<string>();

        if (device.DeviceId == Guid.Empty)
        {
            errors.Add("The device profile must have a non-empty ID.");
        }

        if (reading.DeviceId == Guid.Empty)
        {
            errors.Add("The reading must have a non-empty device ID.");
        }
        else if (reading.DeviceId != device.DeviceId)
        {
            errors.Add("The reading device ID must match the device profile.");
        }

        if (!device.IsEnabled)
        {
            errors.Add("The device profile is disabled.");
        }

        if (device.ConfiguredChannelCount <= 0)
        {
            errors.Add("The configured channel count must be greater than zero.");
        }

        if (device.ExpectedSampleRateHz <= 0)
        {
            errors.Add("The expected sample rate must be greater than zero.");
        }

        if (reading.ObservedAtUtc == default)
        {
            errors.Add("The observation timestamp is required.");
        }

        if (reading.ActiveChannelCount < 0
            || reading.ActiveChannelCount > device.ConfiguredChannelCount)
        {
            errors.Add("The active channel count must be between zero and the configured channel count.");
        }

        if (reading.SampleRateHz <= 0)
        {
            errors.Add("The sample rate must be greater than zero.");
        }

        if (!double.IsFinite(reading.SignalQualityPercent)
            || reading.SignalQualityPercent < 0
            || reading.SignalQualityPercent > 100)
        {
            errors.Add("The signal-quality score must be a finite value between 0 and 100.");
        }

        if (reading.DroppedPacketCount < 0)
        {
            errors.Add("The dropped-packet count cannot be negative.");
        }

        if (!Enum.IsDefined(reading.ConnectionState))
        {
            errors.Add("The connection state is not supported.");
        }

        return new TelemetryValidationResult(errors);
    }
}
