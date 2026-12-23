using BookFast.Web.Common.Authentication;

namespace BookFast.Web.Provider.Authentication;

internal static class ProviderAuthentication
{
    public const string PolicyName = "Provider";

    public const string LoginPath = AuthenticationExtensions.LoginPath;
    public const string LogoutPath = AuthenticationExtensions.LogoutPath;
    public const string ForProvidersPath = "/for-providers";

    public static IServiceCollection AddProviderAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(configuration, new AuthenticationOptions
        {
            ServiceScope = "provider",
            CookieName = ".BookFast.Provider",
            AccessDeniedPath = ForProvidersPath,
            ApplicationName = "BookFast.Provider",
            KeyRingBlobName = "provider-app-keys.xml",
            SessionTableName = "ProviderAppCache",
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyName, policy => policy.RequireRole("tenant_admin", "tenant_user"));

        return services;
    }

    public static void MapProviderAuthenticationEndpoints(this IEndpointRouteBuilder app) => AuthenticationExtensions.MapAuthenticationEndpoints(app);
}
