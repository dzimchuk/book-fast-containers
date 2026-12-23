using System.Net;
using BookFast.Web.Common.Http;
using BookFast.Web.Guest.Search;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Guest.Tests;

public class SearchResultsPageTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task Result_card_shows_name_property_location_photo_facilities_bedrooms_and_nightly_price()
    {
        var id = Guid.NewGuid();
        factory.Search.RespondWithJson(SearchJson.Page(1, SearchJson.Accommodation(
            id: id,
            name: "Sea View Suite",
            propertyName: "Harbour Hotel",
            city: "Lisbon",
            country: "Portugal",
            bedrooms: 2,
            images: ["https://photos.test/a.jpg", "https://photos.test/b.jpg"],
            facilities: ["WiFi", "AirConditioning"],
            price: "120.5",
            currency: "USD")));

        var document = await factory.CreateClient().GetDocumentAsync("/search");

        var card = Assert.Single(document.Cards());
        Assert.Equal($"/accommodations/{id}", card.Link("Sea View Suite").GetAttribute("href"));
        var text = card.VisibleText();
        Assert.Contains("Harbour Hotel", text);
        Assert.Contains("Lisbon, Portugal", text);
        Assert.Contains("2 bedrooms", text);
        Assert.Contains("$120.50", text);
        // The photo is decorative (alt="", inside a link hidden from assistive technology), so it has no accessible handle.
        Assert.Equal("https://photos.test/a.jpg", card.QuerySelector("img")!.GetAttribute("src"));
        Assert.Equal(["WiFi", "Air conditioning"], card.GetByRole("list", "Facilities").QueryAllByRole("listitem").Select(item => item.VisibleText()));
    }

    [Fact]
    public async Task Result_without_photos_or_bedrooms_still_renders()
    {
        factory.Search.RespondWithJson(SearchJson.Page(1, SearchJson.Accommodation(bedrooms: null, images: [])));

        var document = await factory.CreateClient().GetDocumentAsync("/search");

        var card = Assert.Single(document.Cards());
        Assert.NotNull(card.Link("Sea View Suite"));
        Assert.Null(card.QuerySelector("img"));
        Assert.DoesNotContain("bedroom", card.VisibleText());
    }

    [Fact]
    public async Task Results_page_is_complete_HTML_with_no_interactive_circuit()
    {
        factory.Search.RespondWithJson(SearchJson.Page(1, SearchJson.Accommodation(name: "Sea View Suite")));

        var html = await factory.CreateClient().GetStringAsync("/search", TestContext.Current.CancellationToken);

        Assert.Contains("Sea View Suite", html);
        Assert.DoesNotContain("<!--Blazor:", html);
    }

    [Fact]
    public async Task A_full_page_links_to_the_next_page_and_keeps_every_filter()
    {
        factory.Search.RespondWithJson(SearchJson.Page(1, [.. Enumerable.Range(0, 10).Select(i => SearchJson.Accommodation(name: $"Room {i}"))]));

        var document = await factory.CreateClient().GetDocumentAsync("/search?q=pool&country=Croatia&facilities=Pool&facilities=WiFi");

        Assert.Equal(10, document.Cards().Count);
        var pager = document.Region("Pages");
        Assert.Null(pager.QueryLink("Previous", exact: false));
        var next = pager.Link("Next", exact: false);
        Assert.Equal("next", next.GetAttribute("rel"));
        Assert.Equal("/search?q=pool&country=Croatia&facilities=Pool&facilities=WiFi&page=2", next.GetAttribute("href"));
    }

    [Fact]
    public async Task A_later_page_links_back_and_a_short_page_has_no_next()
    {
        factory.Search.RespondWithJson(SearchJson.Page(2, SearchJson.Accommodation()));

        var document = await factory.CreateClient().GetDocumentAsync("/search?q=pool&page=2");

        var pager = document.Region("Pages");
        var previous = pager.Link("Previous", exact: false);
        Assert.Equal("prev", previous.GetAttribute("rel"));
        Assert.Equal("/search?q=pool", previous.GetAttribute("href"));
        Assert.Null(pager.QueryLink("Next", exact: false));
        Assert.Contains("Page 2", pager.VisibleText());
    }

    [Fact]
    public async Task No_results_shows_the_no_results_state_with_a_way_to_clear_filters()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var document = await factory.CreateClient().GetDocumentAsync("/search?q=castle&city=Oslo");

        Assert.Empty(document.Cards());
        var empty = document.Status();
        Assert.NotNull(empty.Heading("No stays match your search"));
        Assert.Equal("/search", empty.Link("Clear all filters").GetAttribute("href"));
    }

    [Fact]
    public async Task Results_page_keeps_the_current_filters_in_its_form_fields()
    {
        factory.Search.RespondWithJson(SearchJson.EmptyPage());

        var document = await factory.CreateClient().GetDocumentAsync("/search?q=pool&city=Split&country=Croatia&bedrooms=3&facilities=Pool&facilities=Gym");

        // The field names, hidden fields and GET method are the form's contract with the next request.
        var filters = document.Region("Filters");
        Assert.Equal("get", filters.GetAttribute("method"), ignoreCase: true);
        var country = filters.Input("Country");
        Assert.Equal(("country", "Croatia"), (country.GetAttribute("name"), country.GetAttribute("value")));
        var bedrooms = filters.Input("Bedrooms");
        Assert.Equal("bedrooms", bedrooms.GetAttribute("name"));
        Assert.Equal("3", bedrooms.QuerySelector("option[selected]")!.GetAttribute("value"));
        var facilities = filters.Region("Facilities").QueryAllByRole("checkbox");
        Assert.Equal(8, facilities.Count);
        Assert.All(facilities, checkbox => Assert.Equal("facilities", checkbox.GetAttribute("name")));
        Assert.Equal(["Pool", "Gym"], facilities.Where(checkbox => checkbox.HasAttribute("checked")).Select(checkbox => checkbox.GetAttribute("value")));
        Assert.Equal("pool", filters.QuerySelector("input[type='hidden'][name='q']")!.GetAttribute("value"));
        Assert.Equal("Split", filters.QuerySelector("input[type='hidden'][name='city']")!.GetAttribute("value"));

        var header = document.GetByRole("banner").GetByRole("search");
        var keywords = header.Input("Search stays");
        Assert.Equal(("q", "pool"), (keywords.GetAttribute("name"), keywords.GetAttribute("value")));
        Assert.Equal("Croatia", header.QuerySelector("input[type='hidden'][name='country']")!.GetAttribute("value"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Anonymous_Search_rejections_do_not_request_another_user_sign_in(HttpStatusCode status)
    {
        factory.Search.RespondWith(status);

        var result = await factory.Services.GetRequiredService<SearchClient>().SearchAsync(new SearchFilters(), TestContext.Current.CancellationToken);

        Assert.True(result.IsFailure);
        Assert.Equal((int)status, result.Error.StatusCode());
        Assert.False(result.Error.RequiresSignIn());
        Assert.Null(factory.Search.LastRequest.Headers.Authorization);
    }

    [Fact]
    public async Task Search_failure_shows_an_error_message_with_500()
    {
        factory.Search.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateClient().GetAsync("/search?q=pool", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("temporarily unavailable", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
