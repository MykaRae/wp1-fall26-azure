using Npgsql;

public sealed class DatabaseConnectionFactory(
    NpgsqlDataSource dataSource,
    string host)
{
    public string Host { get; } = host;

    public ValueTask<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        dataSource.OpenConnectionAsync(cancellationToken);
}
