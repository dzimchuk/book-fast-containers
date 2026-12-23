using System.Net;
using System.Web;

namespace BookFast.Web.Provider.Tests;

public class SignInTests(ProviderAppFactory factory) : IClassFixture<ProviderAppFactory>
{
    [Fact]
    public async Task An_anonymous_visitor_is_sent_to_Identitys_sign_in_with_the_code_flow_and_PKCE()
    {
        var response = await factory.CreateAnonymousClient().GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("https://identity.test/connect/authorize", location.GetLeftPart(UriPartial.Path));
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal("provider-app", query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.NotEqual("form_post", query["response_mode"]);
        Assert.False(string.IsNullOrEmpty(query["code_challenge"]));
        Assert.Equal("http://localhost/signin-oidc", query["redirect_uri"]);
        Assert.Equal(
            ["email", "offline_access", "openid", "profile", "provider", "roles"],
            query["scope"]!.Split(' ').Order());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/properties")]
    public async Task Every_page_requires_sign_in(string url)
    {
        var response = await factory.CreateAnonymousClient().GetAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://identity.test/connect/authorize", response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("customer")]
    [InlineData("global_admin")]
    public async Task A_signed_in_user_without_a_tenant_role_is_told_the_app_is_for_providers(string role)
    {
        var client = factory.CreateSignedInClient(role);

        var response = await client.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/for-providers", response.Headers.Location!.AbsolutePath);

        var page = await client.GetDocumentAsync("/for-providers");
        Assert.NotNull(page.Heading("This app is for providers"));
        Assert.Empty(factory.PropertyManagement.Requests);
    }

    [Fact]
    public async Task Sign_out_asks_Identity_to_end_the_session_and_forgets_the_tokens()
    {
        var client = factory.CreateSignedInClient("tenant_admin");

        var response = await client.PostAsync("/authentication/logout", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://identity.test/connect/logout", response.Headers.Location!.ToString());
        var query = HttpUtility.ParseQueryString(response.Headers.Location.Query);
        Assert.Null(query["id_token_hint"]);
        Assert.Equal("provider-app", query["client_id"]);
        Assert.Equal("http://localhost/signout-callback-oidc", query["post_logout_redirect_uri"]);
        var sessionId = client.DefaultRequestHeaders.GetValues(TestAuthHandler.SessionHeader).Single();
        Assert.Null((await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken)));
    }
}
