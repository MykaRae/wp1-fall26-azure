using Azure;
using Azure.Data.Tables;
using EegTelemetryHub.Core.Models;

namespace EegTelemetryHub.Api.Storage;

public sealed class AzureTableDeviceRepository(TableClient tableClient) : IDeviceRepository
{
    private const string PartitionKey = "DEVICES";

    public async Task<IReadOnlyList<DeviceProfile>> GetAllAsync(CancellationToken cancellationToken)
    {
        var filter = TableClient.CreateQueryFilter($"PartitionKey eq {PartitionKey}");
        var devices = new List<DeviceProfile>();

        await foreach (var entity in tableClient.QueryAsync<TableEntity>(
            filter,
            cancellationToken: cancellationToken))
        {
            devices.Add(ToDeviceProfile(entity));
        }

        return devices
            .OrderBy(device => device.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<DeviceProfile?> GetAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        var response = await tableClient.GetEntityIfExistsAsync<TableEntity>(
            PartitionKey,
            deviceId.ToString("N"),
            cancellationToken: cancellationToken);

        if (!response.HasValue || response.Value is null)
        {
            return null;
        }

        return ToDeviceProfile(response.Value);
    }

    public async Task<bool> TryAddAsync(DeviceProfile device, CancellationToken cancellationToken)
    {
        try
        {
            await tableClient.AddEntityAsync(ToTableEntity(device), cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 409)
        {
            return false;
        }
    }

    public async Task<bool> TryUpdateAsync(DeviceProfile device, CancellationToken cancellationToken)
    {
        try
        {
            await tableClient.UpdateEntityAsync(
                ToTableEntity(device),
                ETag.All,
                TableUpdateMode.Replace,
                cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return false;
        }
    }

    public async Task<bool> TryDeleteAsync(Guid deviceId, CancellationToken cancellationToken)
    {
        try
        {
            await tableClient.DeleteEntityAsync(
                PartitionKey,
                deviceId.ToString("N"),
                ETag.All,
                cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return false;
        }
    }

    private static TableEntity ToTableEntity(DeviceProfile device)
    {
        return new TableEntity(PartitionKey, device.DeviceId.ToString("N"))
        {
            [nameof(DeviceProfile.DisplayName)] = device.DisplayName,
            [nameof(DeviceProfile.ConfiguredChannelCount)] = device.ConfiguredChannelCount,
            [nameof(DeviceProfile.ExpectedSampleRateHz)] = device.ExpectedSampleRateHz,
            [nameof(DeviceProfile.IsEnabled)] = device.IsEnabled
        };
    }

    private static DeviceProfile ToDeviceProfile(TableEntity entity)
    {
        return new DeviceProfile(
            Guid.Parse(entity.RowKey),
            entity.GetString(nameof(DeviceProfile.DisplayName))
                ?? throw new InvalidOperationException("Stored device is missing its display name."),
            entity.GetInt32(nameof(DeviceProfile.ConfiguredChannelCount))
                ?? throw new InvalidOperationException("Stored device is missing its configured channel count."),
            entity.GetInt32(nameof(DeviceProfile.ExpectedSampleRateHz))
                ?? throw new InvalidOperationException("Stored device is missing its expected sample rate."),
            entity.GetBoolean(nameof(DeviceProfile.IsEnabled))
                ?? throw new InvalidOperationException("Stored device is missing its enabled state."));
    }
}
