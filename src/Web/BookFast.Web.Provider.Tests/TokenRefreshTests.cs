using System.Net;
using System.Text;
using BookFast.Web.Common.Authentication;

namespace BookFast.Web.Provider.Tests;

public class TokenRefreshTests : IClassFixture<ProviderAppFactory>
{
    private readonly ProviderAppFactory factory;

    public TokenRefreshTests(ProviderAppFactory factory)
    {
        this.factory = factory;
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());
    }

    [Fact]
    public async Task An_access_token_about_to_expire_is_refreshed_on_the_server_before_the_service_call()
    {
        var (client, sessionId) = await SignInWithAccessTokenExpiringIn(TimeSpan.FromSeconds(10));
        factory.Identity.Responder = TokenEndpoint(HttpStatusCode.OK, """
            {"access_token":"new-access-token","refresh_token":"new-refresh-token","expires_in":3600}
            """);

        await client.GetDocumentAsync("/properties");

        Assert.Equal("Bearer new-access-token", factory.PropertyManagement.LastRequest.Headers.Authorization!.ToString());
        var tokens = (await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken))!;
        Assert.Equal("new-access-token", tokens.AccessToken);
        Assert.Equal("new-refresh-token", tokens.RefreshToken);
        Assert.True(tokens.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(50));

        var refresh = factory.Identity.Requests.Last();
        Assert.Equal("https://identity.test/connect/token", refresh.RequestUri!.ToString());
        var form = await refresh.Content!.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("grant_type=refresh_token", form);
        Assert.Contains($"refresh_token={ProviderAppFactory.RefreshToken}", form);
        Assert.Contains("client_id=provider-app", form);
        Assert.Contains("client_secret=test-client-secret", form);
    }

    [Fact]
    public async Task A_refresh_Identity_refuses_ends_the_session_and_asks_the_user_to_sign_in_again()
    {
        var (client, sessionId) = await SignInWithAccessTokenExpiringIn(TimeSpan.FromSeconds(10));
        factory.Identity.Responder = TokenEndpoint(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
        var serviceCallsBefore = factory.PropertyManagement.Requests.Count;

        var page = await client.GetDocumentAsync("/properties");

        Assert.NotNull(page.GetByText("session has expired", exact: false));
        Assert.Null((await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken)));
        Assert.Equal(serviceCallsBefore, factory.PropertyManagement.Requests.Count);
    }

    [Fact]
    public async Task A_service_that_rejects_the_token_asks_the_user_to_sign_in_again()
    {
        var (client, _) = await SignInWithAccessTokenExpiringIn(TimeSpan.FromHours(1));
        factory.PropertyManagement.RespondWith(HttpStatusCode.Unauthorized);

        var page = await client.GetDocumentAsync("/properties");

        Assert.NotNull(page.GetByText("session has expired", exact: false));
    }

    private async Task<(HttpClient Client, string SessionId)> SignInWithAccessTokenExpiringIn(TimeSpan lifetime)
    {
        var client = factory.CreateSignedInClient("tenant_admin");
        var sessionId = client.DefaultRequestHeaders.GetValues(TestAuthHandler.SessionHeader).Single();
        await factory.Tokens.SaveAsync(sessionId, new UserTokens(
            ProviderAppFactory.AccessToken,
            ProviderAppFactory.RefreshToken,
            DateTimeOffset.UtcNow.Add(lifetime)));
        return (client, sessionId);
    }

    private Func<HttpRequestMessage, HttpResponseMessage> TokenEndpoint(HttpStatusCode status, string json)
    {
        var discovery = factory.Identity.Responder;
        return request => request.RequestUri!.AbsolutePath == "/connect/token"
            ? new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : discovery(request);
    }
}
