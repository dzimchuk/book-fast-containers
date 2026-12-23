using System.Net;

namespace BookFast.Web.Provider.Tests;

public class PropertyAccommodationsAppTests(ProviderAppFactory factory) : IClassFixture<ProviderAppFactory>
{
    private const string PropertyId = "5a0d3c1e-7b24-4d58-9f0e-8c3b2a6d4e11";

    [Fact]
    public async Task The_property_list_links_each_property_to_its_page()
    {
        factory.PropertyManagement.RespondWithJson(PropertyManagementJson.List(PropertyManagementJson.PropertyObject("Miramar Suites", id: PropertyId)));

        var page = await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync("/properties");

        Assert.Equal($"/properties/{PropertyId}", page.Link("Accommodations of Miramar Suites").GetAttribute("href"));
    }

    [Theory]
    [InlineData("tenant_admin")]
    [InlineData("tenant_user")]
    public async Task A_tenant_user_sees_the_accommodations_PropertyManagement_returns_for_the_property(string role)
    {
        RespondAsCatalogue(AccommodationJson.List(
            AccommodationJson.AccommodationObject("Sea View Suite", minPrice: AccommodationJson.Money(120m, "EUR")),
            AccommodationJson.AccommodationObject("Garden Room")));

        var page = await factory.CreateSignedInClient(role).GetDocumentAsync($"/properties/{PropertyId}");

        Assert.NotNull(page.Heading("Miramar Suites", level: 1));
        Assert.NotNull(page.Row("Sea View Suite"));
        Assert.Contains("Not bookable", page.Row("Garden Room").VisibleText());
        Assert.NotNull(page.GetByText("2 accommodations"));
    }

    [Fact]
    public async Task The_service_is_called_with_the_providers_access_token_for_this_property()
    {
        RespondAsCatalogue(AccommodationJson.List());

        await factory.CreateSignedInClient("tenant_admin").GetDocumentAsync($"/properties/{PropertyId}?page=2");

        var request = factory.PropertyManagement.Requests.Last(r => r.RequestUri!.AbsolutePath.EndsWith("/accommodations"));
        Assert.Equal($"http://property-management.test/api/properties/{PropertyId}/accommodations", request.RequestUri!.GetLeftPart(UriPartial.Path));
        Assert.Equal($"Bearer {ProviderAppFactory.AccessToken}", request.Headers.Authorization!.ToString());
        Assert.Contains("pageNumber=2", request.RequestUri.Query);
    }

    [Fact]
    public async Task An_upstream_failure_retains_its_status_and_a_friendly_error()
    {
        factory.PropertyManagement.RespondWith(HttpStatusCode.ServiceUnavailable);
        using var client = factory.CreateSignedInClient("tenant_admin");

        using var response = await client.GetAsync($"/properties/{PropertyId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var page = await response.ReadDocumentAsync();
        Assert.NotNull(page.GetByText("isn't available right now", exact: false));
    }

    [Fact]
    public async Task The_page_needs_a_sign_in()
    {
        var response = await factory.CreateAnonymousClient().GetAsync($"/properties/{PropertyId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    [Fact]
    public async Task A_user_without_a_tenant_role_is_sent_to_the_for_providers_page_and_nothing_is_fetched()
    {
        var requestsBefore = factory.PropertyManagement.Requests.Count;
        var response = await factory.CreateSignedInClient("customer").GetAsync($"/properties/{PropertyId}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/for-providers", response.Headers.Location!.AbsolutePath);
        Assert.Equal(requestsBefore, factory.PropertyManagement.Requests.Count);
    }

    private void RespondAsCatalogue(string accommodations) =>
        factory.PropertyManagement.Responder = request => request.RequestUri!.AbsolutePath.EndsWith("/accommodations")
            ? Json(accommodations)
            : Json(System.Text.Json.JsonSerializer.Serialize(PropertyManagementJson.PropertyObject("Miramar Suites", id: PropertyId)));

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}
