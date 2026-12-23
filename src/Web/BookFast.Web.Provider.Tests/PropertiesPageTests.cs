using System.Net;
using System.Web;

namespace BookFast.Web.Provider.Tests;

public class PropertiesPageTests(ProviderAppFactory factory) : IClassFixture<ProviderAppFactory>
{
    [Theory]
    [InlineData("tenant_admin")]
    [InlineData("tenant_user")]
    public async Task A_tenant_user_sees_the_properties_PropertyManagement_returns_for_them(string role)
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List(
            PropertyManagementJson.PropertyObject("Miramar Suites", facilities: ["WiFi", "Pool"]),
            PropertyManagementJson.PropertyObject("Alfama Lofts", city: "Porto")));

        var page = await factory.CreateSignedInClient(role).GetDocumentAsync("/properties");

        Assert.Contains("Pool", page.Row("Miramar Suites").VisibleText());
        Assert.Contains("Porto", page.Row("Alfama Lofts").VisibleText());
        Assert.NotNull(page.GetByText("2 properties in your catalogue"));
    }

    [Fact]
    public async Task The_home_page_is_the_property_list()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites")));

        var page = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/");

        Assert.NotNull(page.Row("Miramar Suites"));
    }

    [Fact]
    public async Task The_service_is_called_with_the_providers_access_token_and_the_requested_page()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());

        await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties?page=3");

        var request = factory.PropertyManagement.LastRequest;
        Assert.Equal("http://property-management.test/api/properties", request.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal($"Bearer {ProviderAppFactory.AccessToken}", request.Headers.Authorization!.ToString());
        var query = HttpUtility.ParseQueryString(request.RequestUri.Query);
        Assert.Equal("3", query["pageNumber"]);
        Assert.Equal("20", query["pageSize"]);
    }

    [Fact]
    public async Task No_token_reaches_the_browser()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites")));

        var response = await factory.CreateSignedInClient("tenant_admin").GetAsync("/properties", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var everythingTheBrowserGets = string.Join(
            "\n",
            response.Headers.Concat(response.Content.Headers).Select(h => $"{h.Key}: {string.Join(',', h.Value)}"))
            + await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (var secret in new[] { ProviderAppFactory.AccessToken, ProviderAppFactory.RefreshToken })
        {
            Assert.DoesNotContain(secret, everythingTheBrowserGets);
        }
    }

    [Fact]
    public async Task An_empty_catalogue_says_so()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List());

        var page = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties");

        Assert.NotNull(page.Heading("No properties yet"));
    }

    [Fact]
    public async Task An_unreachable_service_shows_a_friendly_message_instead_of_an_error_page()
    {
        factory.PropertyManagement.RespondWith(HttpStatusCode.InternalServerError);

        using var client = factory.CreateSignedInClient("tenant_admin");
        using var response = await client.GetAsync("/properties", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var page = await response.ReadDocumentAsync();

        Assert.NotNull(page.GetByText("isn't available right now", exact: false));
    }

    [Fact]
    public async Task A_local_transport_fault_returns_500_without_exposing_diagnostics()
    {
        factory.PropertyManagement.Responder = _ => throw new HttpRequestException("private-connection-details");
        using var client = factory.CreateSignedInClient("tenant_admin");

        using var response = await client.GetAsync("/properties", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("private-connection-details", html);
        var page = await response.ReadDocumentAsync();
        Assert.NotNull(page.GetByText("isn't available right now", exact: false));
    }

    [Fact]
    public async Task A_catalogue_of_several_pages_has_previous_and_next_links()
    {
        factory.PropertyManagement.RespondWithJson($$"""
            {"pageNumber":2,"totalPages":3,"totalRecords":50,"records":[{{PropertyManagementJson.Property("Miramar Suites")}}]}
            """);

        var page = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties?page=2");

        var pager = page.Region("Pages");
        var previous = pager.Link("Previous", exact: false);
        var next = pager.Link("Next", exact: false);
        Assert.Equal(("prev", "/properties?page=1"), (previous.GetAttribute("rel"), previous.GetAttribute("href")));
        Assert.Equal(("next", "/properties?page=3"), (next.GetAttribute("rel"), next.GetAttribute("href")));
    }

    [Fact]
    public async Task A_single_page_has_no_pager()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites")));

        var page = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties");

        Assert.NotNull(page.Row("Miramar Suites"));
        Assert.Null(page.QueryRegion("Pages"));
    }
}
