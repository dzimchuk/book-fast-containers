using System.Web;

namespace BookFast.Web.Guest.Tests;

public class HeaderTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task An_anonymous_visitor_sees_Sign_in_and_Sign_up_that_come_back_to_the_page()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var document = await factory.CreateAnonymousClient().GetDocumentAsync("/search?q=lisbon&city=Lisbon");

        var header = document.GetByRole("banner");
        var signIn = header.Link("Sign in");
        var signUp = header.Link("Sign up");
        Assert.Equal("/search?q=lisbon&city=Lisbon", HttpUtility.ParseQueryString(new Uri("http://x" + signIn.GetAttribute("href")).Query)["returnUrl"]);
        Assert.StartsWith("/authentication/login?", signIn.GetAttribute("href"));
        Assert.StartsWith("/authentication/register?", signUp.GetAttribute("href"));
        Assert.Equal("/search?q=lisbon&city=Lisbon", HttpUtility.ParseQueryString(new Uri("http://x" + signUp.GetAttribute("href")).Query)["returnUrl"]);
        Assert.Null(header.QueryButton("Sign out"));
    }

    [Fact]
    public async Task A_signed_in_Guest_sees_an_account_link_and_Sign_out_instead()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync("/search");

        var header = document.GetByRole("banner");
        Assert.Equal("https://identity.test/Identity/Account/Manage", header.Link("Account").GetAttribute("href"));
        // Signing out is a POST to the logout endpoint, so the form's action and method are the contract.
        var signOut = header.Button("Sign out").Closest("form")!;
        Assert.Equal("/authentication/logout", signOut.GetAttribute("action"));
        Assert.Equal("post", signOut.GetAttribute("method"));
        Assert.Null(header.QueryLink("Sign in"));
        Assert.Null(header.QueryLink("Sign up"));
        Assert.Equal(GuestRoutes.MyReservations, header.Link("My reservations").GetAttribute("href"));
    }

    [Fact]
    public async Task An_anonymous_visitor_is_not_offered_My_reservations()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var document = await factory.CreateAnonymousClient().GetDocumentAsync("/search");

        var header = document.GetByRole("banner");
        Assert.NotNull(header.Link("Sign in"));
        Assert.Null(header.QueryLink("My reservations"));
    }

    [Fact]
    public async Task The_home_page_header_has_the_same_links()
    {
        var document = await factory.CreateAnonymousClient().GetDocumentAsync("/");

        var header = document.GetByRole("banner");
        Assert.NotNull(header.Link("Sign in"));
        Assert.NotNull(header.Link("Sign up"));
    }
}
