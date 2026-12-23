using System.Buffers.Binary;
using System.Security.Cryptography;
using BookFast.Identity.Infrastructure.Database;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace BookFast.Identity.Tests.Clients
{
    public class ClientSqlTests(IdentityApiFixture fixture) : IAsyncLifetime
    {
        private const string Secret = "a-deployed-secret";
        private const string AppUrl = "https://bookfast-app-test.example.azurecontainerapps.io";

        private static readonly string[] AppClients = ["provider-app", "guest-app"];

        private readonly WebApplicationFactory<Program> factory = fixture.GetWebApplicationFactory();

        public async ValueTask InitializeAsync() => await DeleteAppClientsAsync();

        public async ValueTask DisposeAsync()
        {
            await DeleteAppClientsAsync();
            await factory.DisposeAsync();
        }

        [Theory]
        [InlineData("provider-app", "provider", "customer")]
        [InlineData("guest-app", "customer", "provider")]
        public async Task AppClient_IsRegisteredWithTheSameFlowsAndScopesAsInDevelopment(string clientId, string appScope, string otherAppsScope)
        {
            await RunScriptForAsync(clientId, AppUrl, HashSecret(Secret));

            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken);

            Assert.NotNull(application);
            Assert.Equal(ClientTypes.Confidential, await manager.GetClientTypeAsync(application, TestContext.Current.CancellationToken));
            Assert.Equal(ConsentTypes.Implicit, await manager.GetConsentTypeAsync(application, TestContext.Current.CancellationToken));
            Assert.True(await manager.HasRequirementAsync(application, Requirements.Features.ProofKeyForCodeExchange, TestContext.Current.CancellationToken));
            Assert.True(await manager.ValidateClientSecretAsync(application, Secret, TestContext.Current.CancellationToken));
            Assert.Equal([$"{AppUrl}/signin-oidc"], await manager.GetRedirectUrisAsync(application, TestContext.Current.CancellationToken));
            Assert.Equal([$"{AppUrl}/signout-callback-oidc"], await manager.GetPostLogoutRedirectUrisAsync(application, TestContext.Current.CancellationToken));

            foreach (var permission in new[]
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.EndSession,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
                Permissions.Scopes.Profile,
                Permissions.Scopes.Roles,
                Permissions.Prefixes.Scope + Scopes.OfflineAccess,
                Permissions.Prefixes.Scope + appScope,
            })
            {
                Assert.True(await manager.HasPermissionAsync(application, permission, TestContext.Current.CancellationToken), permission);
            }

            Assert.False(await manager.HasPermissionAsync(application, Permissions.Prefixes.Scope + otherAppsScope, TestContext.Current.CancellationToken));
            Assert.False(await manager.HasPermissionAsync(application, Permissions.GrantTypes.ClientCredentials, TestContext.Current.CancellationToken));
        }

        [Theory]
        [InlineData("provider-app")]
        [InlineData("guest-app")]
        public async Task AppClient_RunningTheScriptAgainPicksUpANewSecretAndUrl(string clientId)
        {
            await RunScriptForAsync(clientId, AppUrl, HashSecret(Secret));

            await RunScriptForAsync(clientId, "https://moved.example.com", HashSecret("rotated"));

            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken);

            Assert.NotNull(application);
            Assert.True(await manager.ValidateClientSecretAsync(application, "rotated", TestContext.Current.CancellationToken));
            Assert.False(await manager.ValidateClientSecretAsync(application, Secret, TestContext.Current.CancellationToken));
            Assert.Equal(["https://moved.example.com/signin-oidc"], await manager.GetRedirectUrisAsync(application, TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task AppClients_AreLeftAloneWhenNotConfigured()
        {
            await RunScriptAsync("", "", "", "");

            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

            foreach (var clientId in AppClients)
            {
                Assert.Null(await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken));
            }
        }

        [Fact]
        public async Task ConfiguringOneAppLeavesTheOtherAlone()
        {
            await RunScriptForAsync("guest-app", AppUrl, HashSecret(Secret));

            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

            Assert.NotNull(await manager.FindByClientIdAsync("guest-app", TestContext.Current.CancellationToken));
            Assert.Null(await manager.FindByClientIdAsync("provider-app", TestContext.Current.CancellationToken));
        }

        [Theory]
        [InlineData("provider-app")]
        [InlineData("guest-app")]
        public async Task AppClient_UrlWithoutSecretIsRejected(string clientId)
        {
            await Assert.ThrowsAnyAsync<Exception>(() => RunScriptForAsync(clientId, AppUrl, ""));
        }

        private async Task DeleteAppClientsAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IdentityContext>();

            // Other tests sign in with the clients, which leaves tokens and authorizations that reference them.
            await dbContext.Database.ExecuteSqlRawAsync("""
                DELETE FROM [identity].[openiddict_tokens] WHERE application_id IN (SELECT id FROM [identity].[openiddict_applications] WHERE client_id IN ('provider-app', 'guest-app'));
                DELETE FROM [identity].[openiddict_authorizations] WHERE application_id IN (SELECT id FROM [identity].[openiddict_applications] WHERE client_id IN ('provider-app', 'guest-app'));
                DELETE FROM [identity].[openiddict_applications] WHERE client_id IN ('provider-app', 'guest-app');
                """);
        }

        private Task RunScriptForAsync(string clientId, string appUrl, string appSecretHash) =>
            clientId == "guest-app"
                ? RunScriptAsync("", "", appUrl, appSecretHash)
                : RunScriptAsync(appUrl, appSecretHash, "", "");

        private async Task RunScriptAsync(string providerAppUrl, string providerAppSecretHash, string guestAppUrl, string guestAppSecretHash)
        {
            var script = (await File.ReadAllTextAsync(FindScript(), TestContext.Current.CancellationToken))
                .Replace("$(IdentityUrl)", "https://identity.example.com")
                .Replace("$(PropertyManagementUrl)", "https://property-management.example.com")
                .Replace("$(SearchUrl)", "https://search.example.com")
                .Replace("$(BookingUrl)", "https://booking.example.com")
                .Replace("$(ProviderAppUrl)", providerAppUrl)
                .Replace("$(ProviderAppSecretHash)", providerAppSecretHash)
                .Replace("$(GuestAppUrl)", guestAppUrl)
                .Replace("$(GuestAppSecretHash)", guestAppSecretHash);

            await using var scope = factory.Services.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<IdentityContext>();

            await dbContext.Database.ExecuteSqlRawAsync(script);
        }

        private static string HashSecret(string secret)
        {
            var salt = RandomNumberGenerator.GetBytes(32);
            var key = Rfc2898DeriveBytes.Pbkdf2(secret, salt, 100_000, HashAlgorithmName.SHA512, 64);

            var payload = new byte[13 + salt.Length + key.Length];
            payload[0] = 0x01;
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(1), 2);
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(5), 100_000);
            BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(9), (uint)salt.Length);
            salt.CopyTo(payload, 13);
            key.CopyTo(payload, 13 + salt.Length);

            return Convert.ToBase64String(payload);
        }

        private static string FindScript()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".infrastructure", "sql", "OpenIddictClients.sql")))
            {
                directory = directory.Parent;
            }

            return directory is null
                ? throw new FileNotFoundException("OpenIddictClients.sql not found above the test output directory.")
                : Path.Combine(directory.FullName, ".infrastructure", "sql", "OpenIddictClients.sql");
        }
    }
}
