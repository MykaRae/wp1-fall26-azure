using Azure.Core;
using Azure.Identity;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var database = builder.Configuration.GetSection("Database");
var dbHost = database["Host"]
    ?? throw new InvalidOperationException("Database:Host is required.");
var managedIdentityClientId = database["ManagedIdentityClientId"];
var connectionSettings = new NpgsqlConnectionStringBuilder
{
    Host = dbHost,
    Port = database.GetValue("Port", 5432),
    Database = database["Name"] ?? throw new InvalidOperationException("Database:Name is required."),
    Username = database["Username"] ?? throw new InvalidOperationException("Database:Username is required."),
    SslMode = string.IsNullOrWhiteSpace(managedIdentityClientId) ? SslMode.Disable : SslMode.VerifyFull
};

var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionSettings.ConnectionString);
if (!string.IsNullOrWhiteSpace(managedIdentityClientId))
{
    var credential = new ManagedIdentityCredential(
        ManagedIdentityId.FromUserAssignedClientId(managedIdentityClientId));
    builder.Services.AddSingleton<ManagedIdentityCredential>(_ => credential);
    dataSourceBuilder.UsePeriodicPasswordProvider(
        async (_, cancellationToken) =>
        {
            var token = await credential.GetTokenAsync(
                new TokenRequestContext(["https://ossrdbms-aad.database.windows.net/.default"]),
                cancellationToken);
            return token.Token;
        },
        successRefreshInterval: TimeSpan.FromMinutes(50),
        failureRefreshInterval: TimeSpan.FromSeconds(10));
}

var dataSource = dataSourceBuilder.Build();
builder.Services.AddSingleton<NpgsqlDataSource>(_ => dataSource);
var connectionFactory = new DatabaseConnectionFactory(dataSource, dbHost);
builder.Services.AddSingleton(connectionFactory);
builder.Services.AddScoped<IServiceRecordService>(services =>
    new ServiceRecordService(
        connectionFactory,
        services.GetRequiredService<ILogger<ServiceRecordService>>()));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// In Azure, provision the schema separately so the runtime identity needs no DDL permissions.
if (string.IsNullOrWhiteSpace(managedIdentityClientId))
{
    await using var connection = await connectionFactory.OpenConnectionAsync(CancellationToken.None);
    await using var command = connection.CreateCommand();
    command.CommandText =
        """
        CREATE TABLE IF NOT EXISTS service_records (
            id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            service_name VARCHAR(200) NOT NULL,
            environment VARCHAR(100) NOT NULL,
            status VARCHAR(100) NOT NULL,
            created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
        );
        """;
    await command.ExecuteNonQueryAsync();
}

app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("healthy")));
app.MapServiceRecords();

await app.RunAsync();

public sealed record HealthResponse(string Status);
