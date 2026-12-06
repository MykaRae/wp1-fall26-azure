using System.Globalization;
using Azure.Data.Tables;
using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Api.Storage;

public sealed class AzureTableTelemetryRepository(TableClient tableClient) : ITelemetryRepository
{
    public async Task AddAsync(TelemetryReading reading, CancellationToken cancellationToken)
    {
        var observedAtUtc = reading.ObservedAtUtc.ToUniversalTime();
        var entity = new TableEntity(
            CreatePartitionKey(reading.DeviceId, observedAtUtc.UtcDateTime),
            CreateRowKey(observedAtUtc))
        {
            [nameof(TelemetryReading.DeviceId)] = reading.DeviceId.ToString("N"),
            [nameof(TelemetryReading.ObservedAtUtc)] = observedAtUtc,
            [nameof(TelemetryReading.ActiveChannelCount)] = reading.ActiveChannelCount,
            [nameof(TelemetryReading.SampleRateHz)] = reading.SampleRateHz,
            [nameof(TelemetryReading.SignalQualityPercent)] = reading.SignalQualityPercent,
            [nameof(TelemetryReading.DroppedPacketCount)] = reading.DroppedPacketCount,
            [nameof(TelemetryReading.ConnectionState)] = reading.ConnectionState.ToString()
        };

        await tableClient.AddEntityAsync(entity, cancellationToken);
    }

    public async Task<IReadOnlyList<TelemetryReading>> GetRecentAsync(
        Guid deviceId,
        int limit,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var sinceUtc = now.AddHours(-24);
        var todayUtc = now.UtcDateTime.Date;
        var readings = new List<TelemetryReading>(limit);

        foreach (var day in new[] { todayUtc, todayUtc.AddDays(-1) })
        {
            var remaining = limit - readings.Count;
            if (remaining <= 0)
            {
                break;
            }

            var partitionKey = CreatePartitionKey(deviceId, day);
            var filter = TableClient.CreateQueryFilter($"PartitionKey eq {partitionKey}");

            await foreach (var entity in tableClient.QueryAsync<TableEntity>(
                filter,
                maxPerPage: remaining,
                cancellationToken: cancellationToken))
            {
                var reading = ToTelemetryReading(entity);
                if (reading.ObservedAtUtc < sinceUtc)
                {
                    break;
                }

                readings.Add(reading);
                if (readings.Count >= limit)
                {
                    break;
                }
            }
        }

        return readings
            .OrderByDescending(reading => reading.ObservedAtUtc)
            .Take(limit)
            .ToArray();
    }

    private static string CreatePartitionKey(Guid deviceId, DateTime observedAtUtc)
    {
        return $"{deviceId:N}_{observedAtUtc.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}";
    }

    private static string CreateRowKey(DateTimeOffset observedAtUtc)
    {
        var reverseTicks = DateTime.MaxValue.Ticks - observedAtUtc.UtcDateTime.Ticks;
        return $"{reverseTicks:D19}_{Guid.NewGuid():N}";
    }

    private static TelemetryReading ToTelemetryReading(TableEntity entity)
    {
        var connectionStateValue = entity.GetString(nameof(TelemetryReading.ConnectionState))
            ?? throw new InvalidOperationException("Stored telemetry is missing its connection state.");

        if (!Enum.TryParse<DeviceConnectionState>(connectionStateValue, out var connectionState)
            || !Enum.IsDefined(connectionState))
        {
            throw new InvalidOperationException("Stored telemetry has an unsupported connection state.");
        }

        return new TelemetryReading(
            Guid.Parse(entity.GetString(nameof(TelemetryReading.DeviceId))
                ?? throw new InvalidOperationException("Stored telemetry is missing its device ID.")),
            entity.GetDateTimeOffset(nameof(TelemetryReading.ObservedAtUtc))
                ?? throw new InvalidOperationException("Stored telemetry is missing its observation timestamp."),
            entity.GetInt32(nameof(TelemetryReading.ActiveChannelCount))
                ?? throw new InvalidOperationException("Stored telemetry is missing its active channel count."),
            entity.GetInt32(nameof(TelemetryReading.SampleRateHz))
                ?? throw new InvalidOperationException("Stored telemetry is missing its sample rate."),
            entity.GetDouble(nameof(TelemetryReading.SignalQualityPercent))
                ?? throw new InvalidOperationException("Stored telemetry is missing its signal-quality score."),
            entity.GetInt32(nameof(TelemetryReading.DroppedPacketCount))
                ?? throw new InvalidOperationException("Stored telemetry is missing its dropped-packet count."),
            connectionState);
    }
}
