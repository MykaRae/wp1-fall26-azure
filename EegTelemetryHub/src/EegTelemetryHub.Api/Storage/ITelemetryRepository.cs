using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Api.Storage;

public interface ITelemetryRepository
{
    Task AddAsync(TelemetryReading reading, CancellationToken cancellationToken);

    Task<IReadOnlyList<TelemetryReading>> GetRecentAsync(
        Guid deviceId,
        int limit,
        CancellationToken cancellationToken);
}
