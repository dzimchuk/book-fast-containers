using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BookFast.Web.Common.Tests;

public class AccessTokenHandlerTests : IDisposable
{
    private readonly ServiceProvider services;
    private readonly RecordingHandler backend = new();
    private readonly TokenStore store = new();
    private readonly LogCapture logs = new();

    public AccessTokenHandlerTests()
    {
        var registrations = new ServiceCollection();
        registrations.AddLogging(builder => builder.AddProvider(logs));
        registrations.AddAuthentication(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Authority"] = "https://identity.test/",
            ["Authentication:ClientId"] = "test",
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
        registrations.AddDataProtection().UseEphemeralDataProtectionProvider();
        registrations.AddSingleton<IUserTokenStore>(store);
        registrations.AddHttpClient("backend")
            .AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => backend);
        services = registrations.BuildServiceProvider();
    }

    [Fact]
    public async Task Reused_handlers_resolve_each_callers_tokens_without_shared_default_headers()
    {
        var factory = services.GetRequiredService<IHttpClientFactory>();
        using var first = factory.CreateClient("backend");
        using var second = factory.CreateClient("backend");

        SignIn("first");
        using var firstResponse = await first.GetAsync("http://backend.test/", TestContext.Current.CancellationToken);
        SignIn("second");
        using var secondResponse = await second.GetAsync("http://backend.test/", TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "Bearer first", "Bearer second" }, backend.Authorizations);
        Assert.Null(first.DefaultRequestHeaders.Authorization);
        Assert.Null(second.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task Missing_sessions_stop_the_request_with_an_authentication_exception()
    {
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext();
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("backend");

        var exception = await Assert.ThrowsAsync<AuthenticationException>(() =>
            client.GetAsync("http://backend.test/", TestContext.Current.CancellationToken));

        Assert.True(exception.RequiresSignIn);
        Assert.Equal(401, exception.StatusCode);
        Assert.Empty(backend.Authorizations);
    }

    [Fact]
    public async Task Store_faults_are_wrapped_once_and_logged_without_sensitive_messages()
    {
        SignIn("first");
        var cause = new IOException("private-store-secret");
        store.Failure = cause;
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("backend");

        var exception = await Assert.ThrowsAsync<AuthenticationException>(() =>
            client.GetAsync("http://backend.test/", TestContext.Current.CancellationToken));

        Assert.False(exception.RequiresSignIn);
        Assert.Equal(500, exception.StatusCode);
        Assert.Same(cause, exception.InnerException);
        Assert.Empty(backend.Authorizations);
        Assert.Contains(logs.Messages, message => message.Contains(nameof(IOException), StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Messages, message => message.Contains("private-store-secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Backend_transport_faults_are_not_mislabeled_as_authentication_faults()
    {
        SignIn("first");
        var cause = new HttpRequestException("private-backend-details");
        backend.Failure = cause;
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("backend");

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.GetAsync("http://backend.test/", TestContext.Current.CancellationToken));

        Assert.Same(cause, exception);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Backend_statuses_reach_the_client_unchanged(HttpStatusCode status)
    {
        SignIn("first");
        backend.Status = status;
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("backend");

        using var response = await client.GetAsync("http://backend.test/", TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Single(backend.Authorizations);
    }

    private void SignIn(string session) =>
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionClaim.Type, session)], "test")),
        };

    public void Dispose()
    {
        services.Dispose();
        backend.Dispose();
    }

    private sealed class TokenStore : IUserTokenStore
    {
        public Exception? Failure { get; set; }
        public Task<UserTokens?> FindAsync(string sessionId, CancellationToken cancellationToken = default) =>
            Failure is { } failure ? Task.FromException<UserTokens?>(failure)
                : Task.FromResult<UserTokens?>(new(sessionId, null, DateTimeOffset.UtcNow.AddHours(1)));
        public Task SaveAsync(string sessionId, UserTokens tokens, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string?> Authorizations { get; } = [];
        public Exception? Failure { get; set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Authorizations.Add(request.Headers.Authorization?.ToString());
            return Failure is { } failure ? Task.FromException<HttpResponseMessage>(failure)
                : Task.FromResult(new HttpResponseMessage(Status));
        }
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public List<string> Messages { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
        public void Dispose() { }
    }
}
