using System.Net;
using System.Text.Json;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Provider.Booking;
using BookFast.Web.Provider.PropertyManagement;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Provider.Tests;

public sealed class ProviderAppFactory : WebApplicationFactory<Program>
{
    public const string Authority = "https://identity.test/";
    public const string AccessToken = "access-token-9f3b1c-must-never-reach-the-browser";
    public const string RefreshToken = "refresh-token-4d7a2e-must-never-reach-the-browser";

    public FakeServiceHandler PropertyManagement { get; } = new();

    public FakeServiceHandler Booking { get; } = new();

    public FakeServiceHandler Identity { get; } = new();

    public FakeBlobHandler BlobStorage { get; } = new();

    public IUserTokenStore Tokens => Services.GetRequiredService<IUserTokenStore>();

    public ProviderAppFactory()
    {
        Identity.Responder = request => request.RequestUri!.AbsolutePath switch
        {
            "/.well-known/openid-configuration" => Json($$"""
                {
                  "issuer": "{{Authority}}",
                  "authorization_endpoint": "{{Authority}}connect/authorize",
                  "token_endpoint": "{{Authority}}connect/token",
                  "end_session_endpoint": "{{Authority}}connect/logout",
                  "jwks_uri": "{{Authority}}.well-known/jwks"
                }
                """),
            "/.well-known/jwks" => Json("""{"keys":[]}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        };
    }

    public HttpClient CreateSignedInClient(params string[] roles)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        Tokens.SaveAsync(sessionId, new UserTokens(AccessToken, RefreshToken, DateTimeOffset.UtcNow.AddHours(1))).GetAwaiter().GetResult();

        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, string.Join(',', roles));
        client.DefaultRequestHeaders.Add(TestAuthHandler.SessionHeader, sessionId);
        return client;
    }

    public HttpClient CreateAnonymousClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Services:PropertyManagement:BaseUrl", "http://property-management.test/api");
        builder.UseSetting("Services:Booking:BaseUrl", "http://booking.test/api");
        builder.UseSetting("Authentication:Authority", Authority);
        builder.UseSetting("Authentication:ClientId", "provider-app");
        builder.UseSetting("Authentication:ClientSecret", "test-client-secret");

        builder.ConfigureServices(services =>
        {
            services.AddHttpClient<PropertyManagementClient>().ConfigurePrimaryHttpMessageHandler(() => PropertyManagement);
            services.AddHttpClient<BookingClient>().ConfigurePrimaryHttpMessageHandler(() => Booking);
            services.AddHttpClient<CatalogueNamesClient>().ConfigurePrimaryHttpMessageHandler(() => PropertyManagement);
            services.AddHttpClient<Photos.PhotoStorageClient>().ConfigurePrimaryHttpMessageHandler(() => BlobStorage);
            services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });
            services.PostConfigure((Microsoft.AspNetCore.Authentication.AuthenticationOptions options) => options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName);
            services.Configure(OpenIdConnectDefaults.AuthenticationScheme, (OpenIdConnectOptions options) =>
                options.BackchannelHttpHandler = Identity);
        });
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement), System.Text.Encoding.UTF8, "application/json") };
}
