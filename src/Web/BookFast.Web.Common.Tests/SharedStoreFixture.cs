using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace BookFast.Web.Common.Tests;

public sealed class SharedStoreFixture : IAsyncLifetime
{
    private readonly MsSqlContainer database = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    public string SessionsConnectionString { get; private set; } = "";

    public string KeysPath { get; } = Path.Combine(Path.GetTempPath(), "bookfast-web-keys-" + Guid.NewGuid().ToString("N"));

    public async ValueTask InitializeAsync()
    {
        await database.StartAsync(TestContext.Current.CancellationToken);

        await using (var connection = new SqlConnection(database.GetConnectionString()))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = new SqlCommand("CREATE DATABASE bookfast", connection);
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        SessionsConnectionString = new SqlConnectionStringBuilder(database.GetConnectionString()) { InitialCatalog = "bookfast" }.ConnectionString;
        Directory.CreateDirectory(KeysPath);
    }

    public async ValueTask DisposeAsync()
    {
        await database.DisposeAsync();
        Directory.Delete(KeysPath, recursive: true);
    }
}
