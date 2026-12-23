using System.Security.Claims;
using BookFast.Web.Common.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Testing;

public static class ComponentSessions
{
    public static void AddComponentSession(this IServiceCollection services)
    {
        services.AddAuthentication(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Authority"] = "https://identity.test/",
            ["Authentication:ClientId"] = "component-test",
            ["Authentication:ClientSecret"] = "test-only",
        }).Build(), new AuthenticationOptions
        {
            ServiceScope = "test",
            CookieName = "test",
            AccessDeniedPath = "/denied",
            ApplicationName = "test",
            KeyRingBlobName = "test",
            SessionTableName = "test",
        });
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionClaim.Type, "test-session")], "test")),
            },
        });
        services.AddSingleton<IUserTokenStore, Tokens>();
    }

    private sealed class Tokens : IUserTokenStore
    {
        public Task<UserTokens?> FindAsync(string sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<UserTokens?>(new("test-access-token", null, DateTimeOffset.MaxValue));
        public Task SaveAsync(string sessionId, UserTokens tokens, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
        public Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
