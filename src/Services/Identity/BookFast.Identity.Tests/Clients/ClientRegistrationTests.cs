using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace BookFast.Identity.Tests.Clients
{
    public class ClientRegistrationTests(IdentityApiFixture fixture) : IAsyncLifetime
    {
        private readonly WebApplicationFactory<Program> factory = fixture.GetWebApplicationFactory();

        public ValueTask InitializeAsync() => ValueTask.CompletedTask;

        public async ValueTask DisposeAsync() => await factory.DisposeAsync();

        [Theory]
        [InlineData("provider-app", "provider", "customer")]
        [InlineData("guest-app", "customer", "provider")]
        public async Task AppClient_IsAConfidentialCodeFlowClientWithPkceAndRefreshTokens(string clientId, string appScope, string otherAppsScope)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

            var application = await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken);

            Assert.NotNull(application);
            Assert.Equal(ClientTypes.Confidential, await manager.GetClientTypeAsync(application, TestContext.Current.CancellationToken));
            Assert.Equal(ConsentTypes.Implicit, await manager.GetConsentTypeAsync(application, TestContext.Current.CancellationToken));
            Assert.True(await manager.HasRequirementAsync(application, Requirements.Features.ProofKeyForCodeExchange, TestContext.Current.CancellationToken));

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
        [InlineData("provider-app", 5501, 6501)]
        [InlineData("guest-app", 5401, 6401)]
        public async Task AppClient_RedirectsBackToItsApp(string clientId, int composePort, int localPort)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken);

            Assert.NotNull(application);
            var redirectUris = await manager.GetRedirectUrisAsync(application, TestContext.Current.CancellationToken);
            var postLogoutUris = await manager.GetPostLogoutRedirectUrisAsync(application, TestContext.Current.CancellationToken);

            Assert.Contains($"http://localhost:{composePort}/signin-oidc", redirectUris);
            Assert.Contains($"http://localhost:{localPort}/signin-oidc", redirectUris);
            Assert.Contains($"http://localhost:{composePort}/signout-callback-oidc", postLogoutUris);
            Assert.Contains($"http://localhost:{localPort}/signout-callback-oidc", postLogoutUris);
        }

        [Theory]
        [InlineData("provider-app")]
        [InlineData("guest-app")]
        public async Task AppClient_AuthenticatesWithItsDevelopmentSecret(string clientId)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            var application = await manager.FindByClientIdAsync(clientId, TestContext.Current.CancellationToken);

            Assert.NotNull(application);
            Assert.True(await manager.ValidateClientSecretAsync(application, $"{clientId}-development-secret", TestContext.Current.CancellationToken));
            Assert.False(await manager.ValidateClientSecretAsync(application, "wrong", TestContext.Current.CancellationToken));
        }
    }
}
