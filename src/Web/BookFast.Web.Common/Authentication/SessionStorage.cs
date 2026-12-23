using Azure.Storage.Blobs;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Builder;
using System.Data;

namespace BookFast.Web.Common.Authentication;

/// <summary>
/// A web app's session storage:
/// <list type="bullet">
/// <item><c>ConnectionStrings:Sessions</c>: the SQL Server database of the session store.</item>
/// <item><c>ConnectionStrings:Storage</c>: the storage account to persist the app's Data Protection key ring.</item>
/// <item><c>DataProtection:KeysPath</c> (a directory) for the app's Data Protection key ring (if <c>ConnectionStrings:Storage</c> is not provided).</item>
/// </list>
/// </summary>
public static class SessionStorage
{
    public const string Schema = "web";
    public const string KeyRingContainer = "data-protection";

    internal static IServiceCollection AddSessionStorage(
        this IServiceCollection services,
        IConfiguration configuration,
        AuthenticationOptions authenticationOptions,
        TimeSpan sessionLifetime)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName(authenticationOptions.ApplicationName);
        if (configuration.GetConnectionString("Storage") is { Length: > 0 } storage)
        {
            var container = new BlobContainerClient(storage, KeyRingContainer);
            container.CreateIfNotExists();
            dataProtection.PersistKeysToAzureBlobStorage(container.GetBlobClient(authenticationOptions.KeyRingBlobName));
        }
        else if (configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        if (configuration.GetConnectionString("Sessions") is { Length: > 0 } sessions)
        {
            services.AddDistributedSqlServerCache(options =>
            {
                options.ConnectionString = sessions;
                options.SchemaName = Schema;
                options.TableName = authenticationOptions.SessionTableName;
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }

        // Blazor keeps the state of paused circuits in HybridCache when there is one, so a circuit resumes on any replica.
        services.AddHybridCache();

        services.AddSingleton<IUserTokenStore>(provider => new DistributedUserTokenStore(
            provider.GetRequiredService<IDistributedCache>(),
            provider.GetRequiredService<IDataProtectionProvider>(),
            sessionLifetime,
            provider.GetRequiredService<ILogger<DistributedUserTokenStore>>()));

        return services;
    }

    public static async Task InitializeSessionStorageAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        if (!app.Environment.IsDevelopment() || app.Configuration.GetConnectionString("Sessions") is not { Length: > 0 } connectionString)
        {
            return;
        }

        var settings = new SqlConnectionStringBuilder(connectionString);
        var database = settings.InitialCatalog;
        var table = app.Services.GetRequiredService<AuthenticationOptions>().SessionTableName;
        if (string.IsNullOrWhiteSpace(database) || database.Length > 128 || string.IsNullOrWhiteSpace(table) || table.Length > 128)
        {
            throw new InvalidOperationException("Session storage requires a database name and a table name of at most 128 characters.");
        }

        settings.InitialCatalog = "master";
        settings.Pooling = false;
        await using var master = new SqlConnection(settings.ConnectionString);
        await master.OpenAsync(cancellationToken);
        await using (var command = new SqlCommand($"""
            DECLARE @lock int;
            EXEC @lock = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 30000;
            IF @lock < 0 THROW 51000, 'Could not acquire the session database initialization lock.', 1;
            IF DB_ID(@database) IS NULL
            BEGIN
                BEGIN TRY
                    DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(@database);
                    EXEC(@sql);
                END TRY
                BEGIN CATCH
                    IF ERROR_NUMBER() <> 1801 OR DB_ID(@database) IS NULL THROW;
                END CATCH;
            END;
            """, master))
        {
            command.Parameters.Add("@resource", SqlDbType.NVarChar, 255).Value = "BookFast.SessionDatabase:" + database;
            command.Parameters.Add("@database", SqlDbType.NVarChar, 128).Value = database;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var tables = new SqlCommand($"""
            DECLARE @lock int;
            EXEC @lock = sp_getapplock @Resource = 'BookFast.SessionTables', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 30000;
            IF @lock < 0 THROW 51000, 'Could not acquire the session table initialization lock.', 1;
            IF SCHEMA_ID(N'web') IS NULL EXEC(N'CREATE SCHEMA [web] AUTHORIZATION [dbo]');
            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE schema_id = SCHEMA_ID(N'web') AND name = @table)
            BEGIN
                CREATE TABLE [web].{Quote(table)} (
                    [Id] nvarchar(449) COLLATE SQL_Latin1_General_CP1_CS_AS NOT NULL PRIMARY KEY,
                    [Value] varbinary(max) NOT NULL,
                    [ExpiresAtTime] datetimeoffset NOT NULL,
                    [SlidingExpirationInSeconds] bigint NULL,
                    [AbsoluteExpiration] datetimeoffset NULL
                );
                CREATE NONCLUSTERED INDEX [IX_ExpiresAtTime] ON [web].{Quote(table)} ([ExpiresAtTime]);
            END;
            """, connection, transaction);
        tables.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = table;
        await tables.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        app.Logger.LogInformation("Session table initialized in schema {Schema}.", Schema);
    }

    private static string Quote(string identifier) => "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
}
