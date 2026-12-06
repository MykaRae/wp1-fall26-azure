using EegTelemetryHub.Api.Storage;
using EegTelemetryHub.Core.Models;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace EegTelemetryHub.Tests;

internal sealed class FakeApiStorage : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;

    public FakeApiStorage()
    {
        Devices = new FakeDeviceRepository();
        Telemetry = new FakeTelemetryRepository();
        Logs = new InMemoryLoggerProvider();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IDeviceRepository>();
                services.RemoveAll<ITelemetryRepository>();
                services.AddSingleton<IDeviceRepository>(Devices);
                services.AddSingleton<ITelemetryRepository>(Telemetry);
                services.AddLogging(logging => logging.AddProvider(Logs));
            }));
    }

    public FakeDeviceRepository Devices { get; }
    public FakeTelemetryRepository Telemetry { get; }
    public InMemoryLoggerProvider Logs { get; }

    public HttpClient CreateClient()
    {
        return _factory.CreateClient();
    }

    public void Dispose()
    {
        _factory.Dispose();
    }
}

internal sealed class FakeDeviceRepository : IDeviceRepository
{
    private readonly Dictionary<Guid, DeviceProfile> _devices = [];

    public Task<IReadOnlyList<DeviceProfile>> GetAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<DeviceProfile>>(_devices.Values.ToArray());
    }

    public Task<DeviceProfile?> GetAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _devices.TryGetValue(deviceId, out var device);
        return Task.FromResult(device);
    }

    public Task<bool> TryAddAsync(DeviceProfile device, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_devices.TryAdd(device.DeviceId, device));
    }

    public Task<bool> TryUpdateAsync(DeviceProfile device, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_devices.ContainsKey(device.DeviceId))
        {
            return Task.FromResult(false);
        }

        _devices[device.DeviceId] = device;
        return Task.FromResult(true);
    }

    public Task<bool> TryDeleteAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_devices.Remove(deviceId));
    }
}

internal sealed class FakeTelemetryRepository : ITelemetryRepository
{
    private readonly List<TelemetryReading> _readings = [];

    public IReadOnlyList<TelemetryReading> Readings => _readings;
    public Exception? AddFailure { get; set; }

    public Task AddAsync(TelemetryReading reading, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (AddFailure is not null)
        {
            return Task.FromException(AddFailure);
        }

        _readings.Add(reading);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TelemetryReading>> GetRecentAsync(
        Guid deviceId,
        int limit,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var readings = _readings
            .Where(reading => reading.DeviceId == deviceId && reading.ObservedAtUtc >= DateTimeOffset.UtcNow.AddHours(-24))
            .OrderByDescending(reading => reading.ObservedAtUtc)
            .Take(limit)
            .ToArray();
        return Task.FromResult<IReadOnlyList<TelemetryReading>>(readings);
    }
}
