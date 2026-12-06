using Azure;
using EegTelemetryHub.Api.Storage;
using EegTelemetryHub.Core.Models;
using EegTelemetryHub.Core.Rules;
using EegTelemetryHub.Core.Validation;
using Microsoft.Extensions.Logging;

namespace EegTelemetryHub.Api.Endpoints;

public static class TelemetryEndpoints
{
    private const int DefaultLimit = 50;
    private const int MaximumLimit = 100;
    private const string LoggerCategory = "EegTelemetryHub.Api.Endpoints.TelemetryEndpoints";

    public static IEndpointRouteBuilder MapTelemetryEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/devices/{deviceId:guid}/telemetry", IngestAsync);
        endpoints.MapGet("/api/devices/{deviceId:guid}/telemetry", GetRecentAsync);
        endpoints.MapGet("/api/devices/{deviceId:guid}/status", GetStatusAsync);
        return endpoints;
    }

    private static async Task<IResult> IngestAsync(
        Guid deviceId,
        TelemetryIngestRequest request,
        IDeviceRepository devices,
        ITelemetryRepository telemetry,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        var device = await devices.GetAsync(deviceId, cancellationToken);
        if (device is null)
        {
            logger.LogWarning("Telemetry packet rejected for unknown device {DeviceId}.", deviceId);
            return Results.NotFound(new ApiErrorResponse(
                new ApiError("device_not_found", "The requested device was not found.")));
        }

        if (!device.IsEnabled)
        {
            logger.LogWarning("Telemetry packet rejected for disabled device {DeviceId}.", deviceId);
            return Results.Conflict(new ApiErrorResponse(
                new ApiError("device_disabled", "Telemetry cannot be ingested for a disabled device.")));
        }

        var reading = new TelemetryReading(
            deviceId,
            request.ObservedAtUtc,
            request.ActiveChannelCount,
            request.SampleRateHz,
            request.SignalQualityPercent,
            request.DroppedPacketCount,
            request.ConnectionState);
        var validation = TelemetryValidator.Validate(reading, device);
        if (!validation.IsValid)
        {
            logger.LogWarning(
                "Telemetry packet rejected for device {DeviceId} with {ValidationErrorCount} validation errors: {ValidationErrors}",
                deviceId,
                validation.Errors.Count,
                string.Join("; ", validation.Errors));
            return Results.BadRequest(new ApiErrorResponse(
                new ApiError("invalid_telemetry", string.Join(" ", validation.Errors))));
        }

        try
        {
            await telemetry.AddAsync(reading, cancellationToken);
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(exception, "Azure Table Storage failed to persist telemetry for device {DeviceId}.", deviceId);
            throw;
        }

        logger.LogInformation(
            "Telemetry ingested for device {DeviceId}; {IngestedPacketCount} packet accepted.",
            deviceId,
            1);
        return Results.Created($"/api/devices/{deviceId}/telemetry", reading);
    }

    private static async Task<IResult> GetRecentAsync(
        Guid deviceId,
        int? limit,
        ITelemetryRepository telemetry,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        var resultLimit = limit ?? DefaultLimit;
        if (resultLimit < 1 || resultLimit > MaximumLimit)
        {
            return Results.BadRequest(new ApiErrorResponse(
                new ApiError("invalid_limit", $"Limit must be between 1 and {MaximumLimit}.")));
        }

        try
        {
            var readings = await telemetry.GetRecentAsync(deviceId, resultLimit, cancellationToken);
            return Results.Ok(readings);
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(exception, "Azure Table Storage failed to query telemetry for device {DeviceId}.", deviceId);
            throw;
        }
    }

    private static async Task<IResult> GetStatusAsync(
        Guid deviceId,
        IDeviceRepository devices,
        ITelemetryRepository telemetry,
        TelemetryAlertEvaluator evaluator,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        try
        {
            var device = await devices.GetAsync(deviceId, cancellationToken);
            if (device is null)
            {
                return Results.NotFound(new ApiErrorResponse(
                    new ApiError("device_not_found", "The requested device was not found.")));
            }

            var latestReadings = await telemetry.GetRecentAsync(deviceId, 1, cancellationToken);
            if (latestReadings.Count == 0)
            {
                return Results.Ok(new TelemetryStatusResponse(null, null));
            }

            var latestReading = latestReadings[0];
            var assessment = evaluator.Evaluate(latestReading, device);
            return Results.Ok(new TelemetryStatusResponse(latestReading, assessment));
        }
        catch (RequestFailedException exception)
        {
            logger.LogError(exception, "Azure Table Storage failed to load status for device {DeviceId}.", deviceId);
            throw;
        }
    }
}
