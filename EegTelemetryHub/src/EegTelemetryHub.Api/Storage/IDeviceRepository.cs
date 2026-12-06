using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Api.Storage;

public interface IDeviceRepository
{
    Task<IReadOnlyList<DeviceProfile>> GetAllAsync(CancellationToken cancellationToken);

    Task<DeviceProfile?> GetAsync(Guid deviceId, CancellationToken cancellationToken);

    Task<bool> TryAddAsync(DeviceProfile device, CancellationToken cancellationToken);

    Task<bool> TryUpdateAsync(DeviceProfile device, CancellationToken cancellationToken);

    Task<bool> TryDeleteAsync(Guid deviceId, CancellationToken cancellationToken);
}
