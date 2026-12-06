using System.Net;
using System.Net.Http.Json;
using Azure;
using EegTelemetryHub.Api.Endpoints;
using EegTelemetryHub.Core.Models;
using Microsoft.Extensions.Logging;

namespace EegTelemetryHub.Tests;

public sealed class TelemetryApiTests
{
    [Fact]
    public async Task Device_endpoints_support_create_read_update_and_delete()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();

        var createdResponse = await client.PostAsJsonAsync("/api/devices", NewDeviceRequest());

        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<DeviceProfile>();
        Assert.NotNull(created);

        var readResponse = await client.GetAsync($"/api/devices/{created.DeviceId}");
        Assert.Equal(HttpStatusCode.OK, readResponse.StatusCode);
        var stored = await readResponse.Content.ReadFromJsonAsync<DeviceProfile>();
        Assert.Equal("Mock EEG", stored?.DisplayName);

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/devices/{created.DeviceId}",
            NewDeviceRequest(displayName: "Updated mock EEG"));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var list = await client.GetFromJsonAsync<List<DeviceProfile>>("/api/devices");
        Assert.Equal("Updated mock EEG", Assert.Single(list!).DisplayName);

        var deleteResponse = await client.DeleteAsync($"/api/devices/{created.DeviceId}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/devices/{created.DeviceId}")).StatusCode);
    }

    [Fact]
    public async Task Telemetry_ingest_validates_and_persists_readings_for_recent_queries()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();
        var deviceId = await CreateDeviceAsync(client);
        var request = new
        {
            observedAtUtc = DateTimeOffset.UtcNow,
            activeChannelCount = 8,
            sampleRateHz = 256,
            signalQualityPercent = 90,
            droppedPacketCount = 0,
            connectionState = DeviceConnectionState.Connected
        };

        var ingestResponse = await client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/telemetry",
            request);

        Assert.Equal(HttpStatusCode.Created, ingestResponse.StatusCode);
        Assert.Single(storage.Telemetry.Readings);
        var information = Assert.Single(
            storage.Logs.Entries,
            entry => entry.Category == "EegTelemetryHub.Api.Endpoints.TelemetryEndpoints"
                && entry.Level == LogLevel.Information
                && entry.Message.Contains("Telemetry ingested", StringComparison.Ordinal));
        Assert.Contains(
            information.State,
            value => value.Key == "IngestedPacketCount" && Equals(value.Value, 1));

        var recentReadings = await client.GetFromJsonAsync<List<TelemetryReading>>(
            $"/api/devices/{deviceId}/telemetry?limit=10");
        Assert.Equal(request.signalQualityPercent, Assert.Single(recentReadings!).SignalQualityPercent);
    }

    [Fact]
    public async Task Device_status_returns_the_latest_reading_and_its_alert_assessment()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();
        var deviceId = await CreateDeviceAsync(client);
        await client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/telemetry",
            new
            {
                observedAtUtc = DateTimeOffset.UtcNow,
                activeChannelCount = 8,
                sampleRateHz = 256,
                signalQualityPercent = 49,
                droppedPacketCount = 0,
                connectionState = DeviceConnectionState.Connected
            });

        var response = await client.GetAsync($"/api/devices/{deviceId}/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var status = await response.Content.ReadFromJsonAsync<TelemetryStatusResponse>();
        Assert.NotNull(status?.LatestReading);
        Assert.Equal("Critical", status?.Assessment?.Status.ToString());
    }

    [Fact]
    public async Task Invalid_telemetry_returns_a_consistent_error_and_is_not_stored()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();
        var deviceId = await CreateDeviceAsync(client);

        var response = await client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/telemetry",
            new
            {
                observedAtUtc = DateTimeOffset.UtcNow,
                activeChannelCount = 8,
                sampleRateHz = 256,
                signalQualityPercent = 101,
                droppedPacketCount = 0,
                connectionState = DeviceConnectionState.Connected
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("invalid_telemetry", error?.Error.Code);
        Assert.Empty(storage.Telemetry.Readings);
        var warning = Assert.Single(
            storage.Logs.Entries,
            entry => entry.Category == "EegTelemetryHub.Api.Endpoints.TelemetryEndpoints"
                && entry.Level == LogLevel.Warning
                && entry.Message.Contains("validation errors", StringComparison.Ordinal));
        Assert.DoesNotContain("101", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(
            warning.State,
            value => value.Value?.ToString()?.Contains("101", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Storage_failure_is_logged_and_rethrown_as_a_server_error()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();
        var deviceId = await CreateDeviceAsync(client);
        var storageFailure = new RequestFailedException(503, "Simulated storage outage.");
        storage.Telemetry.AddFailure = storageFailure;

        var response = await client.PostAsJsonAsync(
            $"/api/devices/{deviceId}/telemetry",
            new
            {
                observedAtUtc = DateTimeOffset.UtcNow,
                activeChannelCount = 8,
                sampleRateHz = 256,
                signalQualityPercent = 90,
                droppedPacketCount = 0
            });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(
            storage.Logs.Entries,
            entry => entry.Category == "EegTelemetryHub.Api.Endpoints.TelemetryEndpoints"
                && entry.Level == LogLevel.Error
                && ReferenceEquals(entry.Exception, storageFailure));
    }

    [Fact]
    public async Task Telemetry_ingest_requires_an_existing_enabled_device()
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();
        var reading = new
        {
            observedAtUtc = DateTimeOffset.UtcNow,
            activeChannelCount = 8,
            sampleRateHz = 256,
            signalQualityPercent = 90,
            droppedPacketCount = 0
        };

        var missingDeviceResponse = await client.PostAsJsonAsync(
            $"/api/devices/{Guid.NewGuid()}/telemetry",
            reading);
        Assert.Equal(HttpStatusCode.NotFound, missingDeviceResponse.StatusCode);

        var disabledDeviceId = await CreateDeviceAsync(client, isEnabled: false);
        var disabledDeviceResponse = await client.PostAsJsonAsync(
            $"/api/devices/{disabledDeviceId}/telemetry",
            reading);
        Assert.Equal(HttpStatusCode.Conflict, disabledDeviceResponse.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Recent_readings_reject_limits_outside_the_supported_range(int limit)
    {
        using var storage = new FakeApiStorage();
        using var client = storage.CreateClient();

        var response = await client.GetAsync(
            $"/api/devices/{Guid.NewGuid()}/telemetry?limit={limit}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();
        Assert.Equal("invalid_limit", error?.Error.Code);
    }

    private static async Task<Guid> CreateDeviceAsync(HttpClient client, bool isEnabled = true)
    {
        var response = await client.PostAsJsonAsync(
            "/api/devices",
            NewDeviceRequest(isEnabled: isEnabled));
        response.EnsureSuccessStatusCode();
        var device = await response.Content.ReadFromJsonAsync<DeviceProfile>();
        return device!.DeviceId;
    }

    private static object NewDeviceRequest(
        string displayName = "Mock EEG",
        bool isEnabled = true)
    {
        return new
        {
            displayName,
            configuredChannelCount = 8,
            expectedSampleRateHz = 256,
            isEnabled
        };
    }
}
