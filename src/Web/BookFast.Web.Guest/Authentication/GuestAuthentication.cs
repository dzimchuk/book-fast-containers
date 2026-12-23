using BookFast.Web.Common.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

namespace BookFast.Web.Guest.Authentication;

internal static class GuestAuthentication
{
    public const string PolicyName = "Customer";

    public const string RegisterPath = "/authentication/register";
    
    // Marks a challenge that starts at Identity's registration page instead of its sign-in page.
    private const string SignUpItem = "bookfast.signup";

    public static IServiceCollection AddGuestAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(configuration, new Common.Authentication.AuthenticationOptions
        {
            ServiceScope = "customer",
            CookieName = ".BookFast.Guest",
            AccessDeniedPath = GuestRoutes.UseAGuestAccount,
            ApplicationName = "BookFast.Guest",
            KeyRingBlobName = "guest-app-keys.xml",
            SessionTableName = "GuestAppCache",
            OnRedirectToIdentityProvider = context =>
            {
                if (context.Properties.Items.ContainsKey(SignUpItem))
                {
                    SendToRegistration(context, context.HttpContext.RequestServices.GetRequiredService<IdentityLinks>());
                }

                return Task.CompletedTask;
            },
        });

        services.AddSingleton(new IdentityLinks(AuthenticationExtensions.PublicAuthority(configuration)));

        services.AddAuthorizationBuilder()
            .AddPolicy(PolicyName, policy => policy.RequireRole("customer"));

        return services;
    }

    public static void MapGuestAuthenticationEndpoints(this IEndpointRouteBuilder app)
    {
        AuthenticationExtensions.MapAuthenticationEndpoints(app);

        app.MapGet(RegisterPath, (string? returnUrl) =>
            Results.Challenge(
                new AuthenticationProperties { RedirectUri = AuthenticationExtensions.LocalUrl(returnUrl), Items = { [SignUpItem] = "true" } },
                [OpenIdConnectDefaults.AuthenticationScheme]));
    }

    private static void SendToRegistration(RedirectContext context, IdentityLinks identity)
    {
        context.Properties.Items.Remove(SignUpItem);

        context.Properties.Items[OpenIdConnectDefaults.RedirectUriForCodePropertiesKey] = context.ProtocolMessage.RedirectUri;
        context.ProtocolMessage.State = context.Options.StateDataFormat.Protect(context.Properties);
        var authorizeUrl = new Uri(context.ProtocolMessage.CreateAuthenticationRequestUrl());

        context.Response.Redirect(identity.Register(authorizeUrl.PathAndQuery));
        context.HandleResponse();
    }
}
