using BookFast.Web.Common.Authentication;
using System.Net;
using AngleSharp.Dom;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components.Pages;
using BookFast.Web.Guest.Search;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BookFast.Web.Guest.Tests;

public class ReviewPageComponentTests : BunitContext
{
    private static readonly Guid AccommodationId = Guid.Parse("0f8b5c1e-2a43-4d7e-9a61-6b0d3c2e8f11");

    private readonly FakeServiceHandler search = new();

    public ReviewPageComponentTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddComponentSession();
        Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
            .ConfigurePrimaryHttpMessageHandler(() => search);
        Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>();
        AddBunitPersistentComponentState();
    }

    [Fact]
    public void Shows_the_Stay_nights_units_nightly_price_and_the_estimated_total()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-04", units: "2", price: "100");

        Assert.NotNull(page.Heading("Sea View Suite", level: 2));
        Assert.Contains("Harbour Hotel", page.GetByText("Harbour Hotel", exact: false).TextContent);
        Assert.Equal("1 Mar 2030 – 4 Mar 2030", Summary(page, "Stay"));
        Assert.Equal("3", Summary(page, "Nights"));
        Assert.Equal("2", Summary(page, "Units"));
        Assert.Equal("$100", Summary(page, "Nightly price"));
        Assert.Equal("$600", Summary(page, "Estimated total"));
        Assert.Equal(AccommodationId, Guid.Parse(search.LastRequest.RequestUri!.Segments.Last()));
    }

    [Fact]
    public void The_form_starts_with_the_dates_and_units_that_were_chosen()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-04", units: "2");

        Assert.Equal("2030-03-01", page.Input("Check-in").GetAttribute("value"));
        Assert.Equal("2030-03-04", page.Input("Check-out").GetAttribute("value"));
        Assert.Equal("2", page.Input("Units").GetAttribute("value"));
    }

    [Fact]
    public void The_total_follows_the_check_out_date()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-04", units: "2", price: "100");

        page.Input("Check-out").Change("2030-03-08");

        Assert.Equal("7", Summary(page, "Nights"));
        Assert.Equal("$1,400", Summary(page, "Estimated total"));
    }

    [Fact]
    public void The_total_follows_the_check_in_date()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-04", units: "1", price: "100");

        page.Input("Check-in").Change("2030-03-03");

        Assert.Equal("1", Summary(page, "Nights"));
        Assert.Equal("$100", Summary(page, "Estimated total"));
    }

    [Fact]
    public void The_total_follows_the_number_of_units()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-03", units: "1", price: "45.25");
        Assert.Equal("$90.50", Summary(page, "Estimated total"));

        page.Input("Units").Change("3");

        Assert.Equal("$271.50", Summary(page, "Estimated total"));
    }

    [Fact]
    public void A_nightly_price_in_another_currency_keeps_its_currency()
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-03", units: "1", price: "80", currency: "CHF");

        Assert.Equal("160 CHF", Summary(page, "Estimated total"));
    }

    [Theory]
    [InlineData("2030-03-01", "2030-03-01")]
    [InlineData("2030-03-05", "2030-03-01")]
    public void A_Stay_that_does_not_end_after_it_starts_is_rejected_with_a_message_and_no_total(string checkIn, string checkOut)
    {
        var page = RenderReview(checkIn: checkIn, checkOut: checkOut, units: "1");

        Assert.Contains("Check-out must be after check-in", page.Alert().TextContent);
        Assert.Null(EstimatedTotal(page));
    }

    [Fact]
    public void Correcting_the_dates_clears_the_message()
    {
        var page = RenderReview(checkIn: "2030-03-05", checkOut: "2030-03-01", units: "1", price: "100");

        page.Input("Check-out").Change("2030-03-07");

        Assert.Empty(page.Alerts());
        Assert.Equal("$200", Summary(page, "Estimated total"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-2")]
    public void Fewer_than_one_unit_is_rejected(string units)
    {
        var page = RenderReview(checkIn: "2030-03-01", checkOut: "2030-03-04", units: "2");

        page.Input("Units").Change(units);

        Assert.Contains("at least 1", page.Alert().TextContent);
        Assert.Null(EstimatedTotal(page));
    }

    [Fact]
    public void Dates_that_are_missing_from_the_URL_are_asked_for()
    {
        var page = RenderReview(checkIn: null, checkOut: null, units: null, price: "100");

        Assert.Contains("Choose a check-in and a check-out date", page.Alert().TextContent);
        Assert.Equal("1", page.Input("Units").GetAttribute("value"));

        page.Input("Check-in").Change("2030-03-01");
        page.Input("Check-out").Change("2030-03-03");

        Assert.Equal("$200", Summary(page, "Estimated total"));
    }

    [Fact]
    public void Garbage_in_the_URL_is_met_with_messages_not_an_error()
    {
        var page = RenderReview(checkIn: "tomorrow", checkOut: "2030-02-30", units: "lots");

        var messages = page.Alert().TextContent;
        Assert.Contains("Choose a check-in and a check-out date", messages);
        Assert.Contains("at least 1", messages);
        Assert.Null(EstimatedTotal(page));
    }

    [Fact]
    public void An_accommodation_that_Search_does_not_know_is_not_found()
    {
        search.RespondWith(HttpStatusCode.NotFound);
        NavigateTo($"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=1");

        var page = Render<Review>();

        Assert.NotNull(page.Heading("We couldn't find that stay"));
        Assert.Null(page.QueryRegion("Price summary"));
    }

    [Fact]
    public void Search_being_down_shows_an_unavailable_message_with_a_way_to_retry()
    {
        search.RespondWith(HttpStatusCode.InternalServerError);
        NavigateTo($"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=1");

        var page = Render<Review>();

        Assert.NotNull(page.Heading("This stay is temporarily unavailable"));
        Assert.Equal($"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut=2030-03-04&units=1", page.Link("Try again").GetAttribute("href"));
    }

    [Fact]
    public void A_URL_without_a_valid_accommodation_is_not_found()
    {
        NavigateTo("/book?accommodation=not-a-guid&checkIn=2030-03-01&checkOut=2030-03-04&units=1");

        var page = Render<Review>();

        Assert.NotNull(page.Heading("We couldn't find that stay"));
        Assert.Empty(search.Requests);
    }

    private IRenderedComponent<Review> RenderReview(string? checkIn, string? checkOut, string? units, string price = "100", string currency = "USD")
    {
        search.RespondWithJson(SearchJson.Accommodation(id: AccommodationId, price: price, currency: currency).ToJsonString());

        var query = new List<string> { $"accommodation={AccommodationId}" };
        if (checkIn is not null) { query.Add($"checkIn={checkIn}"); }
        if (checkOut is not null) { query.Add($"checkOut={checkOut}"); }
        if (units is not null) { query.Add($"units={units}"); }
        NavigateTo("/book?" + string.Join('&', query));

        return Render<Review>();
    }

    private void NavigateTo(string url) => Services.GetRequiredService<NavigationManager>().NavigateTo(url);

    private static string Summary(IRenderedComponent<Review> page, string term) =>
        page.Region("Price summary").DefinitionOf(term).TextContent.Trim();

    private static IElement? EstimatedTotal(IRenderedComponent<Review> page)
    {
        Assert.NotNull(page.Region("Price summary").QueryDefinitionOf("Nightly price"));
        return page.Region("Price summary").QueryDefinitionOf("Estimated total");
    }
}
