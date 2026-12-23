using System.Net;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public class AccommodationsPageTests : AccommodationComponentTests
{
    [Fact]
    public async Task A_propertys_page_lists_its_accommodations_with_the_fields_that_matter()
    {
        AccommodationList = AccommodationJson.List(
            AccommodationJson.AccommodationObject("Sea View Suite", bedrooms: 2, quantity: 4, minPrice: AccommodationJson.Money(120m, "EUR"), maxPrice: AccommodationJson.Money(180m, "EUR"), facilities: ["Kitchenette", "WiFi"]),
            AccommodationJson.AccommodationObject("Garden Room", bedrooms: null, quantity: 1));

        var cut = RenderPropertyPage();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));
        Assert.NotNull(cut.Heading("Miramar Suites", level: 1));
        var suite = cut.Row("Sea View Suite").VisibleText();
        Assert.Contains("120 EUR – 180 EUR", suite);
        Assert.Contains("Kitchenette", suite);
        Assert.NotNull(cut.Row("Garden Room"));
        Assert.NotNull(cut.GetByText("2 accommodations"));
    }

    [Fact]
    public async Task An_accommodation_without_a_price_range_is_marked_not_bookable_in_the_list()
    {
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject("Garden Room"));

        var cut = RenderPropertyPage();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Garden Room")));
        Assert.Contains("Not bookable", cut.Row("Garden Room").VisibleText());
    }

    [Fact]
    public async Task A_property_without_accommodations_says_so()
    {
        var cut = RenderPropertyPage();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
    }

    [Fact]
    public async Task The_accommodations_of_this_property_are_requested_from_PropertyManagement()
    {
        RenderPropertyPage();

        await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        Assert.Contains(PropertyManagement.Requests, r => r.RequestUri!.GetLeftPart(UriPartial.Path) == AccommodationsUrl);
    }

    [Fact]
    public async Task A_property_that_is_not_theirs_shows_not_found_instead_of_a_form()
    {
        PropertyManagement.Responder = _ => Respond(HttpStatusCode.NotFound, PropertyManagementJson.Problem("Properties.PropertyNotFound", 404, "Property not found."));

        var cut = RenderPropertyPage();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("Property not found")));
        Assert.Null(cut.QueryButton("New accommodation"));
    }

    [Fact]
    public async Task An_unreachable_service_shows_a_friendly_message()
    {
        PropertyManagement.RespondWith(HttpStatusCode.InternalServerError);

        var cut = RenderPropertyPage();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("isn't available right now", exact: false)));
    }
}
