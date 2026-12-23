using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Hosting;

namespace BookFast.Web.Common.Tests;

internal sealed class Replica : IAsyncDisposable
{
    public const string AccessToken = "access-token-for-the-service";
    public const string RefreshToken = "refresh-token-for-identity";

    private readonly WebApplication app;

    private Replica(WebApplication app, HttpClient client)
    {
        this.app = app;
        Client = client;
    }

    public HttpClient Client { get; }

    public IServiceProvider Services => app.Services;

    public static async Task<Replica> StartAsync(string sessionsConnectionString, string keysPath, FakeHandler identity, FakeHandler service,
        bool createTables = true, string tableName = "GuestAppCache", Action<IServiceCollection>? configureServices = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = createTables ? Environments.Development : Environments.Production,
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Authority"] = FakeHandler.Authority,
            ["Authentication:ClientId"] = "guest-app",
            ["Authentication:ClientSecret"] = "test-client-secret",
            ["ConnectionStrings:Sessions"] = sessionsConnectionString,
            ["DataProtection:KeysPath"] = keysPath,
        });

        builder.Services.AddAuthentication(builder.Configuration, new Authentication.AuthenticationOptions
        {
            ServiceScope = "customer",
            CookieName = ".BookFast.Test",
            AccessDeniedPath = "/denied",
            ApplicationName = "BookFast.Test",
            KeyRingBlobName = "test-app-keys.xml",
            SessionTableName = tableName,
        });
        builder.Services.AddAuthorization();
        builder.Services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, options =>
            options.BackchannelHttpHandler = identity);
        builder.Services.AddHttpClient("service")
            .AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => service);
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        try
        {
            await app.InitializeSessionStorageAsync(TestContext.Current.CancellationToken);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapAuthenticationEndpoints();

        // What the OpenID Connect callback does once Identity has answered: a session id in the cookie, the tokens in the store.
        app.MapPost("/test/sign-in", async (HttpContext context, IUserTokenStore tokens, int accessTokenLifetimeSeconds) =>
        {
            var sessionId = Guid.NewGuid().ToString("N");
            await tokens.SaveAsync(sessionId, new UserTokens(AccessToken, RefreshToken, DateTimeOffset.UtcNow.AddSeconds(accessTokenLifetimeSeconds)),
                context.RequestAborted);

            var identity = new ClaimsIdentity([new Claim("sub", "guest-1"), new Claim(SessionClaim.Type, sessionId)], "Test", "name", "role");
            await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
            return Results.Json(sessionId);
        });

        app.MapGet("/test/call-service", async (IHttpClientFactory clients) =>
        {
            using var client = clients.CreateClient("service");
            try
            {
                using var response = await client.GetAsync("http://service.test/api/reservations", TestContext.Current.CancellationToken);
                return Results.StatusCode((int)response.StatusCode);
            }
            catch (AuthenticationException exception)
            {
                return Results.StatusCode(exception.StatusCode);
            }
        }).RequireAuthorization();

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new Replica(app, app.GetTestClient());
    }

    /// <summary>Signs in on this replica and returns the browser's cookie and the session id in it.</summary>
    public async Task<(string Cookie, string SessionId)> SignInAsync(TimeSpan accessTokenLifetime)
    {
        using var response = await Client.PostAsync(
            $"/test/sign-in?accessTokenLifetimeSeconds={(int)accessTokenLifetime.TotalSeconds}", content: null, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        var cookie = response.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith(".BookFast.Test="));
        var sessionId = (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Trim('"');
        return (cookie.Split(';')[0], sessionId);
    }

    /// <summary>Opens the page that calls the service, as the browser holding <paramref name="cookie"/>.</summary>
    public async Task<HttpResponseMessage> CallServiceAsync(string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/test/call-service");
        request.Headers.Add("Cookie", cookie);
        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}

/// <summary>A fake Identity (discovery and token endpoint) or service, recording what it was sent.</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    public const string Authority = "https://identity.test/";

    private readonly List<(HttpRequestMessage Request, string? Body)> requests = [];

    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

    public IReadOnlyList<(HttpRequestMessage Request, string? Body)> Requests
    {
        get
        {
            lock (requests)
            {
                return requests.ToList();
            }
        }
    }

    /// <summary>Identity's discovery document, and <paramref name="tokenResponse"/> from its token endpoint.</summary>
    public static FakeHandler Identity(string tokenResponse = """{"error":"invalid_grant"}""", HttpStatusCode tokenStatus = HttpStatusCode.BadRequest) => new()
    {
        Responder = request => request.RequestUri!.AbsolutePath switch
        {
            "/.well-known/openid-configuration" => Json(HttpStatusCode.OK, $$"""
                {
                  "issuer": "{{Authority}}",
                  "authorization_endpoint": "{{Authority}}connect/authorize",
                  "token_endpoint": "{{Authority}}connect/token",
                  "end_session_endpoint": "{{Authority}}connect/logout",
                  "jwks_uri": "{{Authority}}.well-known/jwks"
                }
                """),
            "/.well-known/jwks" => Json(HttpStatusCode.OK, """{"keys":[]}"""),
            "/connect/token" => Json(tokenStatus, tokenResponse),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        },
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (requests)
        {
            requests.Add((request, body));
        }

        return Responder(request);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
