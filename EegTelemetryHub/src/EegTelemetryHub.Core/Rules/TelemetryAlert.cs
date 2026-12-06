namespace EegTelemetryHub.Core.Rules;

public sealed record TelemetryAlert(TelemetryAlertCode Code, AlertSeverity Severity, string Message);

public enum TelemetryAlertCode
{
    ConnectionLost,
    ChannelCountMismatch,
    SampleRateMismatch,
    SignalQualityWarning,
    SignalQualityCritical,
    DroppedPacketsWarning,
    DroppedPacketsCritical
}

public enum AlertSeverity
{
    Warning,
    Critical
}

public enum OperationalStatus
{
    Normal,
    Warning,
    Critical
}

public sealed record TelemetryAssessment(
    OperationalStatus Status,
    IReadOnlyList<TelemetryAlert> Alerts);
