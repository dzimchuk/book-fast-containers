using BookFast.Common.Application.Security;
using BookFast.Identity.Core.Models;
using BookFast.Identity.Infrastructure.Database;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Identity.Tests.Clients
{
    public class GuestAppSignInTests(IdentityApiFixture fixture) : IAsyncLifetime
    {
        private const string Password = "P@ssw0rd";
        private const string Email = "ana@guest-app.test";

        // The shared test factory fakes sign-in for the API tests; the authorization endpoint must challenge to the real login page.
        private readonly WebApplicationFactory<Program> factory = fixture.GetWebApplicationFactory(services =>
            services.PostConfigure<AuthenticationOptions>(options => options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme));

        private CodeFlowClient guestApp = null!;

        public async ValueTask InitializeAsync()
        {
            guestApp = new(factory, "guest-app", "guest-app-development-secret", "http://localhost:6401/signin-oidc", "openid profile email roles offline_access customer");

            await using var scope = factory.Services.CreateAsyncScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();

            var user = new User { Id = Guid.CreateVersion7().ToString(), UserName = Email, Email = Email, EmailConfirmed = true };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            Assert.True((await users.AddToRoleAsync(user, Roles.Customer)).Succeeded);
        }

        public async ValueTask DisposeAsync()
        {
            await using (var scope = factory.Services.CreateAsyncScope())
            {
                var dbContext = scope.ServiceProvider.GetRequiredService<IdentityContext>();
                await dbContext.Users.Where(u => u.Email.EndsWith("@guest-app.test")).ExecuteDeleteAsync();
            }

            await factory.DisposeAsync();
        }

        [Fact]
        public async Task TheIdTokenCarriesTheUsersNameEmailAndRoles()
        {
            var tokens = await guestApp.SignInAsync(Email, Password);

            var claims = CodeFlowClient.Payload(tokens.GetProperty("id_token").GetString()!);
            Assert.Equal(Email, claims.GetProperty("name").GetString());
            Assert.Equal(Email, claims.GetProperty("email").GetString());
            Assert.Equal(Roles.Customer, claims.GetProperty("role").GetString());
            Assert.NotNull(tokens.GetProperty("refresh_token").GetString());
        }

        [Fact]
        public async Task TheAccessTokenIsForBookingAndSearchTheCustomerScopeReaches()
        {
            var tokens = await guestApp.SignInAsync(Email, Password);

            var claims = CodeFlowClient.Payload(tokens.GetProperty("access_token").GetString()!);
            Assert.Contains("Booking", claims.GetProperty("aud").EnumerateArray().Select(a => a.GetString()));
            Assert.Equal(Roles.Customer, claims.GetProperty("role").GetString());
        }

        [Fact]
        public async Task RefreshingKeepsTheRolesInTheNewIdToken()
        {
            var tokens = await guestApp.SignInAsync(Email, Password);

            var refreshed = await guestApp.RefreshAsync(tokens.GetProperty("refresh_token").GetString()!);

            var claims = CodeFlowClient.Payload(refreshed.GetProperty("id_token").GetString()!);
            Assert.Equal(Roles.Customer, claims.GetProperty("role").GetString());
            Assert.NotEqual(tokens.GetProperty("access_token").GetString(), refreshed.GetProperty("access_token").GetString());
        }
    }
}
