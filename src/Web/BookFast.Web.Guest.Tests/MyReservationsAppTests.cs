using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using AngleSharp.Dom;

namespace BookFast.Web.Guest.Tests;

public class MyReservationsAppTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    private readonly Guid harbour = Guid.NewGuid();
    private readonly Guid cottage = Guid.NewGuid();

    [Fact]
    public async Task A_Guest_sees_their_Reservations_with_names_photo_Stay_units_Price_and_status_and_Booking_is_called_with_their_token()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        factory.Booking.Responder = _ => BookingJson.List(
            BookingJson.Reservation(id: first, accommodationId: harbour, checkIn: "2030-03-01", checkOut: "2030-03-04", units: 2, price: "600.00", status: "Confirmed"),
            BookingJson.Reservation(id: second, accommodationId: cottage, checkIn: "2029-08-10", checkOut: "2029-08-12", units: 1, price: "240.00", status: "Cancelled"));
        factory.Search.Responder = request => request.RequestUri!.AbsolutePath.EndsWith(harbour.ToString())
            ? SearchHttp.Found(SearchJson.Accommodation(id: harbour, name: "Sea View Suite", propertyName: "Harbour Hotel", city: "Lisbon", images: ["https://img.test/sea.jpg", "https://img.test/other.jpg"]))
            : SearchHttp.Found(SearchJson.Accommodation(id: cottage, name: "Stone Cottage", propertyName: "Hill Farm", city: "Porto", images: []));

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync("/reservations");

        var cards = document.QueryAllByRole("article");
        Assert.Equal(2, cards.Count);
        var card = cards[0];
        Assert.NotNull(card.GetByText("Sea View Suite"));
        Assert.NotNull(card.GetByText("Harbour Hotel"));
        Assert.NotNull(card.GetByText("Lisbon"));
        Assert.Equal("https://img.test/sea.jpg", Photo(card)!.GetAttribute("src"));
        Assert.Equal("1 Mar 2030 – 4 Mar 2030", Fact(card, "Stay"));
        Assert.Equal("2 units", Fact(card, "Units"));
        Assert.Equal("$600", Fact(card, "Price"));
        Assert.Equal("Confirmed", Fact(card, "Status"));
        Assert.Equal(GuestRoutes.Reservation(first), card.Link("View").GetAttribute("href"));
        Assert.NotNull(cards[1].GetByText("Stone Cottage"));
        Assert.Null(Photo(cards[1]));
        Assert.Equal("Cancelled", Fact(cards[1], "Status"));
        Assert.Equal(GuestRoutes.Reservation(second), cards[1].Link("View").GetAttribute("href"));

        var request = factory.Booking.Requests.Last(r => r.RequestUri!.AbsolutePath.EndsWith("/reservations"));
        Assert.Equal("http://booking.test/api/reservations", request.RequestUri!.ToString());
        Assert.Equal(new AuthenticationHeaderValue("Bearer", GuestAppFactory.AccessToken), request.Headers.Authorization);
    }

    [Fact]
    public async Task Each_accommodation_is_looked_up_once_however_many_of_the_Guests_Reservations_are_for_it()
    {
        factory.Booking.Responder = _ => BookingJson.List(
            BookingJson.Reservation(accommodationId: harbour),
            BookingJson.Reservation(accommodationId: harbour),
            BookingJson.Reservation(accommodationId: cottage));
        factory.Search.Responder = _ => SearchHttp.Found(SearchJson.Accommodation());
        var before = factory.Search.Requests.Count;

        await factory.CreateSignedInClient("customer").GetDocumentAsync("/reservations");

        var lookups = factory.Search.Requests.Skip(before).Select(r => r.RequestUri!.AbsolutePath).ToList();
        Assert.Equal(2, lookups.Count);
        Assert.Contains($"/api/search/{harbour}", lookups);
        Assert.Contains($"/api/search/{cottage}", lookups);
    }

    [Fact]
    public async Task A_Reservation_whose_accommodation_Search_no_longer_returns_says_so_and_keeps_its_Stay_units_Price_and_status()
    {
        factory.Booking.Responder = _ => BookingJson.List(
            BookingJson.Reservation(accommodationId: harbour, checkIn: "2030-03-01", checkOut: "2030-03-04", units: 3, price: "900.00", status: "Confirmed"));
        factory.Search.RespondWith(HttpStatusCode.NotFound);

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync("/reservations");

        var card = Assert.Single(document.QueryAllByRole("article"));
        Assert.NotNull(card.GetByText("Accommodation no longer listed"));
        Assert.Null(card.QueryByText("Sea View Suite"));
        Assert.Null(Photo(card));
        Assert.Equal("1 Mar 2030 – 4 Mar 2030", Fact(card, "Stay"));
        Assert.Equal("3 units", Fact(card, "Units"));
        Assert.Equal("$900", Fact(card, "Price"));
        Assert.Equal("Confirmed", Fact(card, "Status"));
    }

    [Fact]
    public async Task One_accommodation_missing_from_Search_does_not_affect_the_other_entries()
    {
        factory.Booking.Responder = _ => BookingJson.List(
            BookingJson.Reservation(accommodationId: harbour),
            BookingJson.Reservation(accommodationId: cottage));
        factory.Search.Responder = request => request.RequestUri!.AbsolutePath.EndsWith(harbour.ToString())
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : SearchHttp.Found(SearchJson.Accommodation(id: cottage, name: "Stone Cottage"));

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync("/reservations");

        var cards = document.QueryAllByRole("article");
        Assert.NotNull(cards[0].GetByText("Accommodation no longer listed"));
        Assert.NotNull(cards[1].GetByText("Stone Cottage"));
    }

    [Fact]
    public async Task Search_being_down_still_lists_the_Reservations_without_names()
    {
        factory.Booking.Responder = _ => BookingJson.List(BookingJson.Reservation(accommodationId: harbour, status: "Confirmed", price: "600.00"));
        factory.Search.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateSignedInClient("customer").GetAsync("/reservations", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = new AngleSharp.Html.Parser.HtmlParser().ParseDocument(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var card = Assert.Single(document.QueryAllByRole("article"));
        Assert.Equal("$600", Fact(card, "Price"));
        Assert.NotNull(card.GetByText("details unavailable", exact: false));
        Assert.Null(card.QueryByText("no longer listed", exact: false));
    }

    [Fact]
    public async Task A_Guest_with_no_Reservations_is_invited_to_browse_stays()
    {
        factory.Booking.Responder = _ => BookingJson.List();

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync("/reservations");

        Assert.Empty(document.QueryAllByRole("article"));
        Assert.Equal(GuestRoutes.Search, document.Status().Link("Browse stays").GetAttribute("href"));
    }

    [Fact]
    public async Task Booking_failure_is_a_500_with_a_message_and_a_way_to_retry()
    {
        factory.Booking.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateSignedInClient("customer").GetAsync("/reservations", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("temporarily unavailable", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_anonymous_visitor_is_sent_to_sign_in_and_Booking_is_not_called()
    {
        var before = factory.Booking.Requests.Count;

        var response = await factory.CreateAnonymousClient().GetAsync("/reservations", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://identity.test/connect/authorize", response.Headers.Location!.OriginalString);
        Assert.Equal(before, factory.Booking.Requests.Count);
    }

    [Fact]
    public async Task A_signed_in_user_who_is_not_a_Guest_is_sent_to_use_a_guest_account_and_Booking_is_not_called()
    {
        var before = factory.Booking.Requests.Count;

        var response = await factory.CreateSignedInClient("tenant_admin").GetAsync("/reservations", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(GuestRoutes.UseAGuestAccount, response.Headers.Location!.AbsolutePath);
        Assert.Equal(before, factory.Booking.Requests.Count);
    }

    [Fact]
    public async Task The_Reservation_page_fills_in_the_accommodation_names_the_same_way()
    {
        var id = Guid.NewGuid();
        factory.Booking.Responder = _ => BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: id, accommodationId: harbour, status: "Confirmed"));
        factory.Search.Responder = _ => SearchHttp.Found(SearchJson.Accommodation(id: harbour, name: "Sea View Suite", propertyName: "Harbour Hotel", city: "Lisbon", images: ["https://img.test/sea.jpg"]));

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync($"/reservations/{id}");

        var stay = document.Region("Accommodation");
        Assert.NotNull(stay.GetByText("Sea View Suite"));
        Assert.NotNull(stay.GetByText("Harbour Hotel"));
        Assert.NotNull(stay.GetByText("Lisbon"));
        Assert.Equal("https://img.test/sea.jpg", Photo(stay)!.GetAttribute("src"));
    }

    [Fact]
    public async Task The_Reservation_page_for_an_accommodation_Search_no_longer_returns_says_so_and_still_shows_the_Price()
    {
        var id = Guid.NewGuid();
        factory.Booking.Responder = _ => BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: id, accommodationId: harbour, status: "Confirmed"));
        factory.Search.RespondWith(HttpStatusCode.NotFound);

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync($"/reservations/{id}");

        Assert.NotNull(document.Region("Accommodation").GetByText("Accommodation no longer listed"));
        Assert.Equal("$600", Fact(document.Region("Reservation summary"), "Price"));
        Assert.NotNull(document.GetByText("Confirmed"));
    }

    [Fact]
    public async Task Another_Guests_Reservation_is_not_found_and_Search_is_not_asked_about_it()
    {
        factory.Booking.Responder = _ => BookingJson.Problem(HttpStatusCode.NotFound, "Reservations.ReservationNotFound");
        var before = factory.Search.Requests.Count;

        var response = await factory.CreateSignedInClient("customer").GetAsync($"/reservations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(before, factory.Search.Requests.Count);
    }

    /// <summary>The value next to <paramref name="term"/> in the facts of a card or summary.</summary>
    private static string Fact(IElement scope, string term) => scope.DefinitionOf(term).TextContent.Trim();

    // The accommodation photo is decorative (alt=""), so it has no accessible handle.
    private static IElement? Photo(IElement scope) => scope.QuerySelector("img");
}

internal static class SearchHttp
{
    public static HttpResponseMessage Found(JsonObject accommodation) =>
        new(HttpStatusCode.OK) { Content = new StringContent(accommodation.ToJsonString(), System.Text.Encoding.UTF8, "application/json") };
}
