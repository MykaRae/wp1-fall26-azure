using EegTelemetryHub.Core.Models;
using EegTelemetryHub.Core.Rules;

namespace EegTelemetryHub.Api.Endpoints;

public sealed record TelemetryStatusResponse(
    TelemetryReading? LatestReading,
    TelemetryAssessment? Assessment);
