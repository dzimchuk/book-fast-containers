using System.Net;
using Bunit;

namespace BookFast.Web.Provider.Tests;

public class AccommodationFormTests : AccommodationComponentTests
{
    private const string ExistingId = "0d9c7a64-5b1e-4c7e-9a52-2f6a4f1f6b10";

    [Fact]
    public async Task Creating_an_accommodation_sends_the_form_to_the_propertys_accommodations_and_lists_it()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));

        cut.Button("New accommodation").Click();
        cut.Input("Name").Change("Sea View Suite");
        cut.Input("Description").Change("Overlooks the bay");
        cut.Input("Bedrooms").Change("2");
        cut.Input("Quantity").Change("4");
        cut.Input("Minimum price").Change("120.50");
        cut.Input("Maximum price").Change("180");
        cut.Input("Currency").Change("eur");
        cut.Input("Kitchenette").Change(true);
        cut.Input("WiFi").Change(true);
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject("Sea View Suite", minPrice: AccommodationJson.Money(120.5m, "EUR")));
        cut.Button("Create accommodation").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Sea View Suite saved", exact: false)));
        var post = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Equal(AccommodationsUrl, post.RequestUri!.ToString());
        var body = await BodyOf(post);
        Assert.Equal("Sea View Suite", body.GetProperty("name").GetString());
        Assert.Equal("Overlooks the bay", body.GetProperty("description").GetString());
        Assert.Equal(2, body.GetProperty("bedrooms").GetInt32());
        Assert.Equal(4, body.GetProperty("quantity").GetInt32());
        var range = body.GetProperty("priceRange");
        Assert.Equal(120.5m, range.GetProperty("minPrice").GetProperty("amount").GetDecimal());
        Assert.Equal("EUR", range.GetProperty("minPrice").GetProperty("currency").GetString());
        Assert.Equal(180m, range.GetProperty("maxPrice").GetProperty("amount").GetDecimal());
        Assert.Equal("EUR", range.GetProperty("maxPrice").GetProperty("currency").GetString());
        Assert.Equal(["Kitchenette", "WiFi"], body.GetProperty("facilities").EnumerateArray().Select(f => f.GetString()).Order());
        Assert.NotNull(cut.Row("Sea View Suite"));
        Assert.Null(cut.QueryRegion("New accommodation"));
    }

    [Fact]
    public async Task Only_the_facilities_that_apply_to_an_accommodation_are_offered()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));

        cut.Button("New accommodation").Click();

        var offered = cut.Region("Facilities")
            .QueryAllByRole("checkbox").Select(checkbox => checkbox.AccessibleName()).Order();
        Assert.Equal(["Air conditioning", "Kitchenette", "Refrigerator", "WiFi"], offered);
    }

    [Fact]
    public async Task After_a_save_the_provider_is_told_it_becomes_searchable_and_bookable_shortly_not_instantly()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
        cut.Button("New accommodation").Click();
        cut.Input("Name").Change("Sea View Suite");

        cut.Button("Create accommodation").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("shortly, not instantly", exact: false)));
    }

    [Fact]
    public async Task The_form_explains_that_an_accommodation_without_a_price_range_is_not_bookable()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));

        cut.Button("New accommodation").Click();

        var priceGroup = cut.Region("Price range");
        Assert.Contains("not bookable", priceGroup.TextContent);
    }

    [Fact]
    public async Task Without_any_price_the_accommodation_is_sent_without_a_price_range()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
        cut.Button("New accommodation").Click();
        cut.Input("Name").Change("Garden Room");

        cut.Button("Create accommodation").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Garden Room saved", exact: false)));
        var body = await BodyOf(PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Post));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("priceRange").ValueKind);
    }

    [Fact]
    public async Task Validation_problems_from_PropertyManagement_appear_next_to_the_matching_fields()
    {
        CommandResponder = _ => Respond(HttpStatusCode.BadRequest, PropertyManagementJson.Validation(
            ("LengthValidator", "'Name' must be between 3 and 100 characters. You entered 2 characters."),
            ("GreaterThanOrEqualValidator", "'Quantity' must be greater than or equal to '1'."),
            ("PriceRangeIncoherentBounds", "'Min Price' must not be greater than 'Max Price'."),
            ("InvalidCurrency", "'Currency' is not a valid ISO 4217 currency code."),
            ("FacilityNotAccommodationScoped", "'Pool' is not a valid facility for an accommodation.")));
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
        cut.Button("New accommodation").Click();
        cut.Input("Name").Change("ab");

        cut.Button("Create accommodation").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("between 3 and 100", exact: false)));
        Assert.Contains("'Name' must be between 3 and 100 characters", cut.FieldOf("Name").TextContent);
        Assert.Contains("'Quantity' must be greater than or equal to '1'.", cut.FieldOf("Quantity").TextContent);
        Assert.Contains("'Currency' is not a valid ISO 4217", cut.FieldOf("Currency").TextContent);
        var priceGroup = cut.Region("Price range");
        Assert.Contains("'Min Price' must not be greater than 'Max Price'.", priceGroup.TextContent);
        Assert.Contains("'Pool' is not a valid facility", cut.Region("Facilities").TextContent);
        Assert.Null(cut.QueryByText("saved", exact: false));
        Assert.NotNull(cut.Region("New accommodation"));
        Assert.DoesNotContain("must be greater", cut.FieldOf("Bedrooms").TextContent);
    }

    [Fact]
    public async Task A_failure_that_names_no_field_is_shown_at_the_top_of_the_form()
    {
        CommandResponder = _ => Respond(HttpStatusCode.BadRequest, PropertyManagementJson.Validation(("SomethingElse", "Something odd is wrong.")));
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
        cut.Button("New accommodation").Click();

        cut.Button("Create accommodation").Click();

        await cut.WaitForAssertionAsync(() => Assert.Contains("Something odd is wrong.", cut.Region("New accommodation").TextContent));
    }

    [Fact]
    public async Task Editing_an_accommodation_starts_from_what_it_has_and_keeps_its_photos()
    {
        AccommodationList = AccommodationJson.List(AccommodationJson.AccommodationObject(
            "Sea View Suite",
            id: ExistingId,
            bedrooms: 2,
            quantity: 4,
            minPrice: AccommodationJson.Money(120m, "EUR"),
            facilities: ["Kitchenette"],
            images: ["https://photos.test/sea-view/front.jpg"]));
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Row("Sea View Suite")));

        cut.Button("Edit Sea View Suite").Click();

        Assert.Equal("Sea View Suite", cut.Input("Name").GetAttribute("value"));
        Assert.Equal("2", cut.Input("Bedrooms").GetAttribute("value"));
        Assert.Equal("4", cut.Input("Quantity").GetAttribute("value"));
        Assert.Equal(120m, decimal.Parse(cut.Input("Minimum price").GetAttribute("value")!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("EUR", cut.Input("Currency").GetAttribute("value"));

        cut.Input("Quantity").Change("5");
        cut.Button("Save changes").Click();

        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.GetByText("Sea View Suite saved", exact: false)));
        var put = PropertyManagement.Requests.Single(r => r.Method == HttpMethod.Put);
        Assert.Equal($"{AccommodationsUrl}/{ExistingId}", put.RequestUri!.ToString());
        var body = await BodyOf(put);
        Assert.Equal(5, body.GetProperty("quantity").GetInt32());
        Assert.Equal(["Kitchenette"], body.GetProperty("facilities").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(["https://photos.test/sea-view/front.jpg"], body.GetProperty("images").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal(120m, body.GetProperty("priceRange").GetProperty("minPrice").GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task Cancelling_closes_the_form_without_calling_the_service()
    {
        var cut = RenderPropertyPage();
        await cut.WaitForAssertionAsync(() => Assert.NotNull(cut.Heading("No accommodations yet")));
        cut.Button("New accommodation").Click();
        var callsBefore = PropertyManagement.Requests.Count;

        cut.Button("Cancel").Click();

        Assert.Null(cut.QueryRegion("New accommodation"));
        Assert.NotNull(cut.Heading("No accommodations yet"));
        Assert.Equal(callsBefore, PropertyManagement.Requests.Count);
    }
}
