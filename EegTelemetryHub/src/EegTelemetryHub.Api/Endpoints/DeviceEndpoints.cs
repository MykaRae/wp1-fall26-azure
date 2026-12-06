using EegTelemetryHub.Api.Storage;
using EegTelemetryHub.Core.Models;
using Microsoft.Extensions.Logging;

namespace EegTelemetryHub.Api.Endpoints;

public static class DeviceEndpoints
{
    private const string LoggerCategory = "EegTelemetryHub.Api.Endpoints.DeviceEndpoints";

    public static IEndpointRouteBuilder MapDeviceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/devices", GetDevicesAsync);
        endpoints.MapGet("/api/devices/{deviceId:guid}", GetDeviceAsync);
        endpoints.MapPost("/api/devices", CreateDeviceAsync);
        endpoints.MapPut("/api/devices/{deviceId:guid}", UpdateDeviceAsync);
        endpoints.MapDelete("/api/devices/{deviceId:guid}", DeleteDeviceAsync);
        return endpoints;
    }

    private static async Task<IResult> GetDevicesAsync(
        IDeviceRepository devices,
        CancellationToken cancellationToken)
    {
        return Results.Ok(await devices.GetAllAsync(cancellationToken));
    }

    private static async Task<IResult> GetDeviceAsync(
        Guid deviceId,
        IDeviceRepository devices,
        CancellationToken cancellationToken)
    {
        var device = await devices.GetAsync(deviceId, cancellationToken);
        return device is null
            ? NotFound("device_not_found", "The requested device was not found.")
            : Results.Ok(device);
    }

    private static async Task<IResult> CreateDeviceAsync(
        DeviceWriteRequest request,
        IDeviceRepository devices,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        var validationError = Validate(request);
        if (validationError is not null)
        {
            logger.LogWarning("Device profile creation rejected with error code {ErrorCode}.", "invalid_device");
            return validationError;
        }

        var device = new DeviceProfile(
            Guid.NewGuid(),
            request.DisplayName!.Trim(),
            request.ConfiguredChannelCount,
            request.ExpectedSampleRateHz,
            request.IsEnabled);

        if (!await devices.TryAddAsync(device, cancellationToken))
        {
            logger.LogWarning("Device profile creation conflicted for device {DeviceId}.", device.DeviceId);
            return Conflict("device_exists", "A device with this ID already exists.");
        }

        logger.LogInformation("Device profile created for device {DeviceId}.", device.DeviceId);
        return Results.Created($"/api/devices/{device.DeviceId}", device);
    }

    private static async Task<IResult> UpdateDeviceAsync(
        Guid deviceId,
        DeviceWriteRequest request,
        IDeviceRepository devices,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        var validationError = Validate(request);
        if (validationError is not null)
        {
            logger.LogWarning("Device profile update rejected for {DeviceId} with error code {ErrorCode}.", deviceId, "invalid_device");
            return validationError;
        }

        var device = new DeviceProfile(
            deviceId,
            request.DisplayName!.Trim(),
            request.ConfiguredChannelCount,
            request.ExpectedSampleRateHz,
            request.IsEnabled);

        if (!await devices.TryUpdateAsync(device, cancellationToken))
        {
            return NotFound("device_not_found", "The requested device was not found.");
        }

        logger.LogInformation("Device profile updated for device {DeviceId}.", deviceId);
        return Results.Ok(device);
    }

    private static async Task<IResult> DeleteDeviceAsync(
        Guid deviceId,
        IDeviceRepository devices,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger(LoggerCategory);
        if (!await devices.TryDeleteAsync(deviceId, cancellationToken))
        {
            return NotFound("device_not_found", "The requested device was not found.");
        }

        logger.LogInformation("Device profile deleted for device {DeviceId}.", deviceId);
        return Results.NoContent();
    }

    private static IResult? Validate(DeviceWriteRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Trim().Length > 100)
        {
            return BadRequest("invalid_device", "Display name must contain 1 to 100 characters.");
        }

        if (request.ConfiguredChannelCount <= 0)
        {
            return BadRequest("invalid_device", "Configured channel count must be greater than zero.");
        }

        if (request.ExpectedSampleRateHz <= 0)
        {
            return BadRequest("invalid_device", "Expected sample rate must be greater than zero.");
        }

        return null;
    }

    private static IResult BadRequest(string code, string message)
    {
        return Results.BadRequest(new ApiErrorResponse(new ApiError(code, message)));
    }

    private static IResult Conflict(string code, string message)
    {
        return Results.Conflict(new ApiErrorResponse(new ApiError(code, message)));
    }

    private static IResult NotFound(string code, string message)
    {
        return Results.NotFound(new ApiErrorResponse(new ApiError(code, message)));
    }
}
