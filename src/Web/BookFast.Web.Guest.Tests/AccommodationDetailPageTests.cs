using System.Net;

namespace BookFast.Web.Guest.Tests;

public class AccommodationDetailPageTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task Detail_page_shows_the_accommodation_its_property_and_the_nightly_price()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(
            id: id,
            name: "Sea View Suite",
            description: "Bright suite facing the harbour.",
            propertyName: "Harbour Hotel",
            propertyDescription: "A family-run hotel on the old quay.",
            city: "Lisbon",
            country: "Portugal",
            latitude: 38.7,
            longitude: -9.1,
            bedrooms: 2,
            images: ["https://photos.test/a.jpg", "https://photos.test/b.jpg"],
            facilities: ["WiFi", "AirConditioning"],
            price: "120.5",
            currency: "USD").ToJsonString());

        var document = await factory.CreateClient().GetDocumentAsync($"/accommodations/{id}");

        Assert.Equal($"http://search.test/api/search/{id}", factory.Search.LastRequest.RequestUri!.ToString());
        Assert.NotNull(document.Heading("Sea View Suite", level: 1));
        var page = document.GetByRole("main").VisibleText();
        Assert.Contains("Bright suite facing the harbour.", page);
        Assert.Contains("2 bedrooms", page);
        Assert.Contains("Harbour Hotel", page);
        Assert.Contains("A family-run hotel on the old quay.", page);
        Assert.Contains("Lisbon, Portugal", page);
        Assert.Contains("$120.50", page);
        Assert.Equal(
            ["https://photos.test/a.jpg", "https://photos.test/b.jpg"],
            document.QueryAllByRole("img", "Sea View Suite").Select(i => i.GetAttribute("src")));
        Assert.Equal(["WiFi", "Air conditioning"], document.Region("Facilities").QueryAllByRole("listitem").Select(item => item.VisibleText()));
        var map = document.Link("View on map").GetAttribute("href")!;
        Assert.StartsWith("https://www.openstreetmap.org/", map);
        Assert.Contains("38.7", map);
        Assert.Contains("-9.1", map);
    }

    [Fact]
    public async Task Detail_page_without_photos_bedrooms_or_location_still_renders()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id, bedrooms: null, images: []).ToJsonString());

        var document = await factory.CreateClient().GetDocumentAsync($"/accommodations/{id}");

        Assert.NotNull(document.Heading("Sea View Suite", level: 1));
        Assert.Empty(document.QueryAllByRole("img", "Sea View Suite"));
        Assert.DoesNotContain("bedroom", document.GetByRole("main").VisibleText());
        Assert.Null(document.QueryLink("View on map"));
    }

    [Fact]
    public async Task Detail_page_is_complete_HTML_with_no_interactive_circuit()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id, name: "Sea View Suite").ToJsonString());

        var html = await factory.CreateClient().GetStringAsync($"/accommodations/{id}", TestContext.Current.CancellationToken);

        Assert.Contains("Sea View Suite", html);
        Assert.DoesNotContain("<!--Blazor:", html);
    }

    [Fact]
    public async Task Title_and_meta_description_come_from_the_accommodation_and_property()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(
            id: id,
            name: "Sea View Suite",
            description: "Bright suite facing the harbour.",
            propertyName: "Harbour Hotel",
            city: "Lisbon").ToJsonString());

        var document = await factory.CreateClient().GetDocumentAsync($"/accommodations/{id}");

        Assert.Equal("Sea View Suite at Harbour Hotel, Lisbon — BookFast", document.Title);
        var description = document.QuerySelector("meta[name='description']")!.GetAttribute("content")!;
        Assert.Contains("Sea View Suite", description);
        Assert.Contains("Harbour Hotel", description);
        Assert.Contains("Bright suite facing the harbour.", description);
    }

    [Fact]
    public async Task Unknown_or_not_bookable_accommodation_shows_not_found_with_status_404_and_a_way_back_to_search()
    {
        factory.Search.RespondWith(HttpStatusCode.NotFound);

        var response = await factory.CreateClient().GetAsync($"/accommodations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var document = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(html);
        var notFound = document.Status();
        Assert.Contains("couldn't find", notFound.VisibleText());
        Assert.Equal("/search", notFound.Link("Browse stays").GetAttribute("href"));
    }

    [Fact]
    public async Task A_malformed_accommodation_id_is_not_found()
    {
        var response = await factory.CreateClient().GetAsync("/accommodations/not-a-guid", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Search_failure_shows_an_error_message_with_500()
    {
        factory.Search.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateClient().GetAsync($"/accommodations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("temporarily unavailable", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Book_form_is_a_plain_GET_to_the_review_page_with_native_date_and_units_fields()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Accommodation(id: id).ToJsonString());

        var document = await factory.CreateClient().GetDocumentAsync($"/accommodations/{id}");

        // Action, method, field names and types, hidden fields and constraints are the form's contract with the review page.
        var form = document.Region("Book");
        Assert.Equal("get", form.GetAttribute("method"), ignoreCase: true);
        Assert.Equal("/book", form.GetAttribute("action"));
        Assert.Equal(id.ToString(), form.QuerySelector("input[type='hidden'][name='accommodation']")!.GetAttribute("value"));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var checkIn = form.Input("Check-in");
        var checkOut = form.Input("Check-out");
        Assert.Equal(("date", "checkIn"), (checkIn.GetAttribute("type"), checkIn.GetAttribute("name")));
        Assert.Equal(("date", "checkOut"), (checkOut.GetAttribute("type"), checkOut.GetAttribute("name")));
        Assert.NotNull(checkIn.GetAttribute("required"));
        Assert.NotNull(checkOut.GetAttribute("required"));
        Assert.True(DateOnly.Parse(checkIn.GetAttribute("min")!) >= today.AddDays(-1));
        Assert.True(DateOnly.Parse(checkOut.GetAttribute("min")!) > DateOnly.Parse(checkIn.GetAttribute("min")!));

        var units = form.Input("Units");
        Assert.Equal(("number", "units"), (units.GetAttribute("type"), units.GetAttribute("name")));
        Assert.Equal("1", units.GetAttribute("min"));
        Assert.Equal("1", units.GetAttribute("value"));
        Assert.NotNull(units.GetAttribute("required"));
        Assert.Equal("submit", form.Button("Book").GetAttribute("type"));
    }
}
