using Azure.Data.Tables;
using Azure.Identity;
using EegTelemetryHub.Api.Endpoints;
using EegTelemetryHub.Api.Storage;
using EegTelemetryHub.Core.Rules;
using Microsoft.Extensions.Configuration;

var builder = WebApplication.CreateBuilder(args);
var alertThresholds = builder.Configuration
    .GetSection("TelemetryAlertThresholds")
    .Get<TelemetryAlertThresholds>() ?? new TelemetryAlertThresholds();
builder.Services.AddSingleton(new TelemetryAlertEvaluator(alertThresholds));

var storage = builder.Configuration.GetSection("Storage");
var devicesTableName = storage["DevicesTableName"] ?? "EegDevices";
var telemetryTableName = storage["TelemetryTableName"] ?? "EegTelemetry";

builder.Services.AddSingleton(_ =>
{
    var tableServiceUri = builder.Configuration["Storage:TableServiceUri"];
    if (!Uri.TryCreate(tableServiceUri, UriKind.Absolute, out var serviceUri)
        || serviceUri.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException(
            "Configure Storage:TableServiceUri with the HTTPS endpoint of your Azure Table Storage account.");
    }

    return new TableServiceClient(serviceUri, new DefaultAzureCredential());
});
builder.Services.AddSingleton<IDeviceRepository>(services =>
    new AzureTableDeviceRepository(
        services.GetRequiredService<TableServiceClient>().GetTableClient(devicesTableName)));
builder.Services.AddSingleton<ITelemetryRepository>(services =>
    new AzureTableTelemetryRepository(
        services.GetRequiredService<TableServiceClient>().GetTableClient(telemetryTableName)));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("healthy")));
app.MapDeviceEndpoints();
app.MapTelemetryEndpoints();

await app.RunAsync();

public sealed record HealthResponse(string Status);

public partial class Program
{
}
