using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Common.Tests;

public class SessionInitializationTests(SharedStoreFixture store) : IClassFixture<SharedStoreFixture>
{
    [Fact]
    public async Task An_app_creates_a_missing_database_and_only_its_configured_table()
    {
        var connectionString = NewDatabase();
        await using var first = await StartAsync(connectionString, "Guest]Cache");
        var tokens = first.Services.GetRequiredService<IUserTokenStore>();
        await tokens.SaveAsync("session", new UserTokens("access", "refresh", DateTimeOffset.UtcNow.AddHours(1)),
            TestContext.Current.CancellationToken);
        Assert.Equal("access", (await tokens.FindAsync("session", TestContext.Current.CancellationToken))!.AccessToken);
        Assert.Equal(1, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'web')"));

        await using var repeated = await StartAsync(connectionString, "Guest]Cache");
        Assert.Equal("access", (await repeated.Services.GetRequiredService<IUserTokenStore>()
            .FindAsync("session", TestContext.Current.CancellationToken))!.AccessToken);
    }

    [Fact]
    public async Task Concurrent_apps_can_initialize_the_same_missing_database()
    {
        var connectionString = NewDatabase();
        var apps = await Task.WhenAll(StartAsync(connectionString, "GuestAppCache"), StartAsync(connectionString, "ProviderAppCache"),
            StartAsync(connectionString, "GuestAppCache"));
        try
        {
            Assert.Equal(2, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'web')"));
        }
        finally
        {
            foreach (var app in apps)
            {
                await app.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task Initialization_coexists_with_an_independent_database_creator()
    {
        var connectionString = NewDatabase();
        var settings = new SqlConnectionStringBuilder(connectionString);
        var database = settings.InitialCatalog;
        settings.InitialCatalog = "master";
        await using var master = new SqlConnection(settings.ConnectionString);
        await master.OpenAsync(TestContext.Current.CancellationToken);
        await using var create = new SqlCommand($"CREATE DATABASE [{database.Replace("]", "]]", StringComparison.Ordinal)}]", master);

        var initialization = StartAsync(connectionString, "GuestAppCache");
        try
        {
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        catch (SqlException exception) when (exception.Number == 1801)
        {
            // The web initializer won the race to create this database.
        }

        await using var app = await initialization;
        Assert.Equal(1, await ScalarAsync(connectionString, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'web')"));
    }

    [Fact]
    public async Task Development_without_a_connection_string_uses_memory_without_database_initialization()
    {
        var service = new FakeHandler();
        await using var app = await Replica.StartAsync("", store.KeysPath, FakeHandler.Identity(), service);
        var (cookie, _) = await app.SignInAsync(TimeSpan.FromHours(1));

        using var response = await app.CallServiceAsync(cookie);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.Single(service.Requests);
    }

    [Fact]
    public async Task Production_does_not_create_a_missing_database()
    {
        var connectionString = NewDatabase();
        await using var app = await Replica.StartAsync(connectionString, store.KeysPath, FakeHandler.Identity(), new FakeHandler(), createTables: false);
        var settings = new SqlConnectionStringBuilder(connectionString);
        var database = settings.InitialCatalog;
        settings.InitialCatalog = "master";
        await using var connection = new SqlConnection(settings.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand("SELECT DB_ID(@database)", connection);
        command.Parameters.AddWithValue("@database", database);
        Assert.Equal(DBNull.Value, await command.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Development_and_deployment_tables_have_equivalent_cache_schemas()
    {
        var connectionString = NewDatabase();
        await using var app = await StartAsync(connectionString, "DevelopmentCache");
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, ".infrastructure")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var script = await File.ReadAllTextAsync(Path.Combine(root.FullName, ".infrastructure", "sql", "WebSessions.sql"), TestContext.Current.CancellationToken);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(script, connection);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);

        const string shape = """
            SELECT c.name, TYPE_NAME(c.user_type_id) AS [type], c.max_length, c.is_nullable, c.collation_name,
                i.type AS index_type, i.is_primary_key, ic.key_ordinal
            FROM sys.columns c
            LEFT JOIN sys.index_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            LEFT JOIN sys.indexes i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
            WHERE c.object_id = OBJECT_ID(@table)
            ORDER BY c.column_id, i.type FOR JSON PATH
            """;
        var expected = await ShapeAsync("GuestAppCache");
        Assert.Equal(expected, await ShapeAsync("DevelopmentCache"));
        Assert.Equal(expected, await ShapeAsync("ProviderAppCache"));

        async Task<string> ShapeAsync(string table)
        {
            await using var query = new SqlCommand(shape, connection);
            query.Parameters.AddWithValue("@table", "web." + table);
            return (string)(await query.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        }
    }

    [Fact]
    public async Task A_real_database_connection_fault_aborts_initialization()
    {
        await Assert.ThrowsAsync<SqlException>(() => Replica.StartAsync(
            "Server=tcp:127.0.0.1,1;Initial Catalog=bookfast;User ID=sa;Password=unused;Connect Timeout=1;ConnectRetryCount=0;TrustServerCertificate=true",
            store.KeysPath, FakeHandler.Identity(), new FakeHandler()));
    }

    private string NewDatabase() => new SqlConnectionStringBuilder(store.SessionsConnectionString)
    {
        InitialCatalog = "web_test_" + Guid.NewGuid().ToString("N"),
    }.ConnectionString;

    private Task<Replica> StartAsync(string connectionString, string table) =>
        Replica.StartAsync(connectionString, store.KeysPath, FakeHandler.Identity(), new FakeHandler(), tableName: table);

    private static async Task<int> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand(sql, connection);
        return (int)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
