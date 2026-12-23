using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace BookFast.Web.Common.Authentication;

public sealed class AuthenticationOptions
{
    /// <summary>The service scope of the app's Identity client (<c>customer</c>, <c>provider</c>).</summary>
    public required string ServiceScope { get; init; }

    public required string CookieName { get; init; }

    /// <summary>Where a signed-in user who fails the app's authorization policy is sent.</summary>
    public required string AccessDeniedPath { get; init; }

    /// <summary>The app's Data Protection application name.</summary>
    public required string ApplicationName { get; init; }

    /// <summary>The blob in the <c>data-protection</c> container that holds the app's key ring.</summary>
    public required string KeyRingBlobName { get; init; }

    /// <summary>The app's SQL distributed-cache table in the web schema.</summary>
    public required string SessionTableName { get; init; }

    /// <summary>Runs before the browser is sent to Identity to sign in. Call <c>HandleResponse</c> to send it somewhere else.</summary>
    public Func<RedirectContext, Task> OnRedirectToIdentityProvider { get; init; }
}

public static class AuthenticationExtensions
{
    public const string LoginPath = "/authentication/login";
    public const string LogoutPath = "/authentication/logout";

    /// <summary>
    /// Backend-for-frontend sign-in against Identity: OpenID Connect authorization code + PKCE for the app's confidential client,
    /// a cookie session, and the session store. Tokens are refreshed on the server. Configuration:
    /// <list type="bullet">
    /// <item><c>Authentication:Authority</c>: Identity's base URL as this app reaches it (discovery, token endpoint).</item>
    /// <item><c>Authentication:PublicAuthority</c> (optional): the URL the <em>browser</em> reaches Identity at, when that differs
    /// (docker-compose: <c>http://identity:8080</c> inside the network, <c>https://localhost:5001</c> outside).</item>
    /// <item><c>Authentication:ClientId</c>, <c>Authentication:ClientSecret</c>: the registration made in Identity.</item>
    /// <item><c>Authentication:SessionLifetime</c> (optional, default 12 hours): how long a sign-in lasts before the user must sign in again.</item>
    /// <item>The session store and the Data Protection keys: see <see cref="SessionStorage"/>.</item>
    /// </list>
    /// </summary>
    public static IServiceCollection AddAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        AuthenticationOptions authenticationOptions)
    {
        var section = configuration.GetSection("Authentication");
        var authority = Required(section, "Authority");
        var publicAuthority = section["PublicAuthority"] is { Length: > 0 } configured ? new Uri(configured) : null;
        var sessionLifetime = section.GetValue("SessionLifetime", TimeSpan.FromHours(12));

        services.AddSingleton(TimeProvider.System);
        
        services.AddSingleton(authenticationOptions);
        
        services.AddSessionStorage(configuration, authenticationOptions, sessionLifetime);
        
        services.AddSingleton<UserTokenManager>();
        services.AddSingleton<CircuitServicesAccessor>();
        services.AddSingleton<CurrentUser>();
        
        services.AddHttpContextAccessor();
        
        services.AddScoped<CircuitHandler>(provider =>
            new CircuitServicesAccessor.Handler(provider, provider.GetRequiredService<CircuitServicesAccessor>()));
        
        services.AddTransient(provider =>
            new AccessTokenHandler(provider.GetRequiredService<CurrentUser>(), provider.GetRequiredService<UserTokenManager>(),
                provider.GetRequiredService<ILogger<AccessTokenHandler>>()));

        services.AddCascadingAuthenticationState();

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                options.Cookie.Name = authenticationOptions.CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.ExpireTimeSpan = sessionLifetime;
                options.SlidingExpiration = false;
                options.AccessDeniedPath = authenticationOptions.AccessDeniedPath;
                options.Events.OnValidatePrincipal = ValidateSessionAsync;
            })
            .AddOpenIdConnect(options =>
            {
                options.Authority = authority;
                options.RequireHttpsMetadata = authority.StartsWith("https", StringComparison.OrdinalIgnoreCase);
                options.ClientId = Required(section, "ClientId");
                options.ClientSecret = Required(section, "ClientSecret");
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.UsePkce = true;
                options.ResponseMode = OpenIdConnectResponseMode.Query;
                options.SaveTokens = false;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = false;
                options.SignedOutRedirectUri = "/";
                options.TokenValidationParameters.NameClaimType = "name";
                options.TokenValidationParameters.RoleClaimType = "role";

                // The code comes back in the query of a top-level redirect, so Lax cookies suffice.
                // The default SameSite=None would need HTTPS.
                foreach (var cookie in new[] { options.CorrelationCookie, options.NonceCookie })
                {
                    cookie.SameSite = SameSiteMode.Lax;
                    cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                }

                options.Scope.Clear();
                foreach (var scope in new[] { "openid", "profile", "email", "roles", "offline_access", authenticationOptions.ServiceScope })
                {
                    options.Scope.Add(scope);
                }

                options.Events.OnRedirectToIdentityProvider = async context =>
                {
                    if (authenticationOptions.OnRedirectToIdentityProvider is { } redirecting)
                    {
                        await redirecting(context);
                        if (context.Handled)
                        {
                            return;
                        }
                    }

                    RebaseOnPublicAuthority(context, publicAuthority);
                };
                options.Events.OnRedirectToIdentityProviderForSignOut = context =>
                {
                    RebaseOnPublicAuthority(context, publicAuthority);
                    
                    // Identity's end-session endpoint needs to know which client the post-logout redirect is for
                    context.ProtocolMessage.ClientId = context.Options.ClientId;

                    return Task.CompletedTask;
                };
                options.Events.OnTokenValidated = StartSessionAsync;
            });

        return services;
    }

    /// <summary>Sign-in (<see cref="LoginPath"/>) and sign-out (<see cref="LogoutPath"/>).</summary>
    public static void MapAuthenticationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(LoginPath, (string returnUrl) =>
            Results.Challenge(
                new AuthenticationProperties { RedirectUri = LocalUrl(returnUrl) },
                [OpenIdConnectDefaults.AuthenticationScheme]));

        // POST so a link on another site cannot sign the user out; the cookie's SameSite=Lax keeps it from being sent cross-site.
        app.MapPost(LogoutPath, async (HttpContext context, IUserTokenStore tokens, ILoggerFactory loggers) =>
        {
            var sessionId = context.User.FindFirstValue(SessionClaim.Type);

            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme);

            if (sessionId is null)
            {
                return;
            }

            try
            {
                await tokens.RemoveAsync(sessionId, context.RequestAborted);
            }
            catch (Exception exception) when (AuthenticationFailures.IsOperational(exception, context.RequestAborted))
            {
                AuthenticationFailures.Log(loggers.CreateLogger(typeof(AuthenticationExtensions)), exception);
            }
        }).RequireAuthorization();
    }

    /// <summary>Only local URLs: the sign-in must not become an open redirect.</summary>
    public static string LocalUrl(string returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && returnUrl[0] == '/' && (returnUrl.Length == 1 || returnUrl[1] is not ('/' or '\\'))
            ? returnUrl
            : "/";

    /// <summary>Returns the address where the browser reaches Identity: <c>Authentication:PublicAuthority</c>.
    /// Falls back to <c>Authentication:Authority</c>.
    /// </summary>
    public static Uri PublicAuthority(IConfiguration configuration) =>
        new(configuration["Authentication:PublicAuthority"] is { Length: > 0 } configured
            ? configured
            : Required(configuration.GetSection("Authentication"), "Authority"));

    private static async Task ValidateSessionAsync(CookieValidatePrincipalContext context)
    {
        var tokens = context.HttpContext.RequestServices.GetRequiredService<UserTokenManager>();

        try
        {
            if (context.Principal is not null && await tokens.GetAccessTokenAsync(context.Principal, context.HttpContext.RequestAborted) is not null)
            {
                return;
            }
        }
        catch (Exception exception) when (AuthenticationFailures.IsOperational(exception, context.HttpContext.RequestAborted))
        {
            AuthenticationFailures.Log(context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(AuthenticationExtensions)), exception);
            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private static async Task StartSessionAsync(TokenValidatedContext context)
    {
        var response = context.TokenEndpointResponse!;
        var sessionId = Guid.NewGuid().ToString("N");

        ((ClaimsIdentity)context.Principal!.Identity!).AddClaim(new Claim(SessionClaim.Type, sessionId));

        var services = context.HttpContext.RequestServices;
        var clock = services.GetRequiredService<TimeProvider>();
        var expiresIn = int.TryParse(response.ExpiresIn, out var seconds) ? seconds : 300;
        try
        {
            await services.GetRequiredService<IUserTokenStore>().SaveAsync(
                sessionId,
                new UserTokens(response.AccessToken, response.RefreshToken, clock.GetUtcNow().AddSeconds(expiresIn)),
                context.HttpContext.RequestAborted);
        }
        catch (Exception exception) when (AuthenticationFailures.IsOperational(exception, context.HttpContext.RequestAborted))
        {
            AuthenticationFailures.Log(services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AuthenticationExtensions)), exception);
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsync("Sign-in could not be completed. Please try again.", context.HttpContext.RequestAborted);
        }
    }

    private static void RebaseOnPublicAuthority(RedirectContext context, Uri publicAuthority)
    {
        if (publicAuthority is null)
        {
            return; // The discovery document's endpoints are already public
        }

        var endpoint = new Uri(context.ProtocolMessage.IssuerAddress);
        context.ProtocolMessage.IssuerAddress = new Uri(publicAuthority, endpoint.PathAndQuery).ToString();
    }

    private static string Required(IConfigurationSection section, string key) =>
        section[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException($"Configuration value '{section.Path}:{key}' is required.");
}
