using System.Net;
using System.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BookFast.Web.Guest.Tests;

public class SignInTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    private static readonly Guid AccommodationId = Guid.Parse("0f8b5c1e-2a43-4d7e-9a61-6b0d3c2e8f11");
    private static readonly string ReviewUrl = $"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=2";

    [Fact]
    public async Task An_anonymous_visitor_opening_a_review_URL_is_sent_to_Identitys_sign_in_with_the_code_flow_and_PKCE()
    {
        var response = await factory.CreateAnonymousClient().GetAsync(ReviewUrl, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("https://identity.test/connect/authorize", location.GetLeftPart(UriPartial.Path));
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.Equal("guest-app", query["client_id"]);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.NotEqual("form_post", query["response_mode"]);
        Assert.False(string.IsNullOrEmpty(query["code_challenge"]));
        Assert.Equal("http://localhost/signin-oidc", query["redirect_uri"]);
        Assert.Equal(
            ["customer", "email", "offline_access", "openid", "profile", "roles"],
            query["scope"]!.Split(' ').Order());
    }

    [Fact]
    public async Task After_signing_in_the_visitor_returns_to_the_same_review_URL_with_dates_and_units()
    {
        var response = await factory.CreateAnonymousClient().GetAsync(ReviewUrl, TestContext.Current.CancellationToken);

        Assert.Equal(ReviewUrl, ReturnUrlOf(response.Headers.Location!));
    }

    [Theory]
    [InlineData("/book?accommodation=1&checkIn=2030-03-01", "/book?accommodation=1&checkIn=2030-03-01")]
    [InlineData("https://evil.test/", "/")]
    [InlineData("//evil.test/", "/")]
    [InlineData("", "/")]
    public async Task The_sign_in_link_only_returns_to_local_URLs(string returnUrl, string expected)
    {
        var response = await factory.CreateAnonymousClient()
            .GetAsync($"/authentication/login?returnUrl={Uri.EscapeDataString(returnUrl)}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(expected, ReturnUrlOf(response.Headers.Location!));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/search")]
    public async Task Browsing_stays_anonymous(string url)
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var response = await factory.CreateAnonymousClient().GetAsync(url, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("tenant_admin")]
    [InlineData("global_admin")]
    public async Task A_signed_in_user_without_the_customer_role_is_told_to_use_a_guest_account(string role)
    {
        var client = factory.CreateSignedInClient(role);

        var accommodationId = Guid.NewGuid();

        var response = await client.GetAsync($"/book?accommodation={accommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=2", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/use-a-guest-account", response.Headers.Location!.AbsolutePath);

        var page = await client.GetDocumentAsync("/use-a-guest-account");
        var explanation = page.Status();
        Assert.NotNull(explanation.Heading("Use a guest account to book"));
        Assert.Equal("/authentication/logout", explanation.Button("Sign out").Closest("form")!.GetAttribute("action"));
        Assert.DoesNotContain(factory.Search.Requests, request => request.RequestUri!.AbsolutePath.EndsWith(accommodationId.ToString()));
    }

    [Fact]
    public async Task A_guest_is_let_through_to_the_review_page()
    {
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: AccommodationId).ToJsonString());

        var response = await factory.CreateSignedInClient("customer").GetAsync(ReviewUrl, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Sign_out_asks_Identity_to_end_the_session_and_forgets_the_tokens()
    {
        var client = factory.CreateSignedInClient("customer");

        var response = await client.PostAsync("/authentication/logout", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://identity.test/connect/logout", response.Headers.Location!.ToString());
        var query = HttpUtility.ParseQueryString(response.Headers.Location.Query);
        Assert.Null(query["id_token_hint"]);
        Assert.Equal("guest-app", query["client_id"]);
        Assert.Equal("http://localhost/signout-callback-oidc", query["post_logout_redirect_uri"]);
        var sessionId = client.DefaultRequestHeaders.GetValues(TestAuthHandler.SessionHeader).Single();
        Assert.Null((await factory.Tokens.FindAsync(sessionId, TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Sign_up_opens_Identitys_registration_page_whose_return_URL_leads_back_into_the_sign_in()
    {
        var response = await factory.CreateAnonymousClient()
            .GetAsync($"/authentication/register?returnUrl={Uri.EscapeDataString(ReviewUrl)}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var register = response.Headers.Location!;
        Console.WriteLine("REG " + register);
        Assert.Equal("https://identity.test/Identity/Account/Register", register.GetLeftPart(UriPartial.Path));

        var afterRegistering = new Uri("https://identity.test" + HttpUtility.ParseQueryString(register.Query)["returnUrl"]);
        Assert.Equal("/connect/authorize", afterRegistering.AbsolutePath);
        var query = HttpUtility.ParseQueryString(afterRegistering.Query);
        Assert.Equal("guest-app", query["client_id"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(ReviewUrl, ReturnUrlOf(afterRegistering));
        Assert.Equal("http://localhost/signin-oidc", StateOf(afterRegistering).Items["OpenIdConnect.Code.RedirectUri"]);
        Assert.False(string.IsNullOrEmpty(StateOf(afterRegistering).Items["code_verifier"]));
    }

    private string ReturnUrlOf(Uri authorizeUrl) => StateOf(authorizeUrl).RedirectUri!;

    private AuthenticationProperties StateOf(Uri authorizeUrl)
    {
        var state = HttpUtility.ParseQueryString(authorizeUrl.Query)["state"]!;
        var options = factory.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        return options.StateDataFormat.Unprotect(state)!;
    }
}
