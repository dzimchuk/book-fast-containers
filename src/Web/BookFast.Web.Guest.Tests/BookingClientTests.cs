using BookFast.Web.Common.Http;
using System.Net;
using System.Security.Claims;
using System.Text;
using BookFast.Web.Common.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using BookFast.Common.SeedWork;
using BookFast.Web.Guest.Booking;
using Microsoft.Extensions.Logging.Abstractions;

namespace BookFast.Web.Guest.Tests;

public class BookingClientTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    private readonly FakeServiceHandler service = new();

    [Fact]
    public async Task A_service_call_carries_the_signed_in_Guests_access_token()
    {
        service.RespondWithJson("[]");
        var sessionId = await SignIn(TimeSpan.FromHours(1));

        await CallAsync(sessionId);

        Assert.Equal($"Bearer {GuestAppFactory.AccessToken}", service.LastRequest.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task An_access_token_about_to_expire_is_refreshed_on_the_server_first()
    {
        service.RespondWithJson("[]");
        var sessionId = await SignIn(TimeSpan.FromSeconds(10));
        factory.Identity.Responder = TokenEndpoint("""{"access_token":"new-access-token","refresh_token":"new-refresh-token","expires_in":3600}""");

        await CallAsync(sessionId);

        Assert.Equal("Bearer new-access-token", service.LastRequest.Headers.Authorization!.ToString());
        var tokens = (await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken))!;
        Assert.Equal("new-refresh-token", tokens.RefreshToken);
        var form = await factory.Identity.Requests.Last().Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("grant_type=refresh_token", form);
        Assert.Contains($"refresh_token={GuestAppFactory.RefreshToken}", form);
        Assert.Contains("client_id=guest-app", form);
        Assert.Contains("client_secret=test-client-secret", form);
    }

    [Fact]
    public async Task A_refresh_Identity_refuses_ends_the_session()
    {
        var sessionId = await SignIn(TimeSpan.FromSeconds(10));
        factory.Identity.Responder = TokenEndpoint("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest);

        Assert.True((await CallAsync(sessionId)).Error.RequiresSignIn());

        Assert.Null((await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken)));
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task A_service_that_rejects_the_token_means_the_Guest_must_sign_in_again()
    {
        service.RespondWith(HttpStatusCode.Unauthorized);
        var sessionId = await SignIn(TimeSpan.FromHours(1));

        Assert.True((await CallAsync(sessionId)).Error.RequiresSignIn());
    }

    [Fact]
    public async Task Without_a_session_there_is_no_call()
    {
        Assert.True((await CallAsync(sessionId: null)).Error.RequiresSignIn());

        Assert.Empty(service.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_client"}""", 500)]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""", 500)]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":"temporarily_unavailable"}""", 429)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"server_error"}""", 503)]
    [InlineData(HttpStatusCode.OK, "{}", 500)]
    [InlineData(HttpStatusCode.OK, "not json", 500)]
    public async Task A_refresh_fault_is_an_error_not_an_expired_session(HttpStatusCode status, string body, int expectedStatus)
    {
        var sessionId = await SignIn(TimeSpan.FromSeconds(10));
        factory.Identity.Responder = TokenEndpoint(body, status);

        var result = await CallAsync(sessionId);

        Assert.True(result.IsFailure);
        Assert.False(result.Error.RequiresSignIn());
        Assert.Equal(expectedStatus, result.Error.StatusCode());
        Assert.NotNull((await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken)));
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task An_empty_reservation_list_is_a_success()
    {
        service.RespondWithJson("[]");

        var result = await CallAsync(await SignIn(TimeSpan.FromHours(1)));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task Missing_or_malformed_required_bodies_are_failures_not_empty_lists(string body)
    {
        service.RespondWithJson(body);

        var result = await CallAsync(await SignIn(TimeSpan.FromHours(1)));

        Assert.True(result.IsFailure);
        Assert.Equal(500, result.Error.StatusCode());
        Assert.False(result.Error.RequiresSignIn());
    }

    [Fact]
    public async Task Forbidden_is_not_an_expired_session()
    {
        service.RespondWith(HttpStatusCode.Forbidden);
        var sessionId = await SignIn(TimeSpan.FromHours(1));

        var result = await CallAsync(sessionId);

        Assert.Equal(403, result.Error.StatusCode());
        Assert.False(result.Error.RequiresSignIn());
    }

    [Fact]
    public async Task Transport_faults_are_safe_results()
    {
        service.Responder = _ => throw new HttpRequestException("private connection details");
        var result = await CallAsync(await SignIn(TimeSpan.FromHours(1)));

        Assert.Equal(500, result.Error.StatusCode());
        Assert.DoesNotContain("private", result.Error.Description);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_an_operation_failure()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CallWithCancellationAsync(null, cancellation.Token));
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task A_timeout_is_a_failure_not_caller_cancellation()
    {
        service.Responder = _ => throw new TaskCanceledException("timeout", new TimeoutException());

        var result = await CallAsync(await SignIn(TimeSpan.FromHours(1)));

        Assert.Equal(500, result.Error.StatusCode());
        Assert.False(result.Error.RequiresSignIn());
    }

    private async Task<string> SignIn(TimeSpan accessTokenLifetime)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        await factory.Tokens.SaveAsync(sessionId, new UserTokens(GuestAppFactory.AccessToken, GuestAppFactory.RefreshToken, DateTimeOffset.UtcNow.Add(accessTokenLifetime)),
            TestContext.Current.CancellationToken);
        return sessionId;
    }

    // Makes a call the way a page would: through the handler, as the user of the current request.
    private Task<Result<List<GuestReservation>>> CallAsync(string? sessionId) =>
        CallWithCancellationAsync(sessionId, TestContext.Current.CancellationToken);

    private async Task<Result<List<GuestReservation>>> CallWithCancellationAsync(string? sessionId, CancellationToken cancellationToken)
    {
        var claims = new List<Claim> { new("role", "customer") };
        if (sessionId is not null)
        {
            claims.Add(new Claim(SessionClaim.Type, sessionId));
        }

        factory.Services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test", "name", "role")),
        };

        var handler = factory.Services.GetRequiredService<AccessTokenHandler>();
        handler.InnerHandler = service;
        using var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://booking.test/api/") };
        var booking = new BookingClient(client, NullLogger<BookingClient>.Instance);
        return await booking.ListReservationsAsync(cancellationToken);
    }

    private Func<HttpRequestMessage, HttpResponseMessage> TokenEndpoint(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var discovery = factory.Identity.Responder;
        return request => request.RequestUri!.AbsolutePath == "/connect/token"
            ? new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : discovery(request);
    }
}
