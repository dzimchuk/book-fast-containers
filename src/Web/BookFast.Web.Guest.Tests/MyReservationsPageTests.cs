using System.Net;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components.Pages;
using BookFast.Web.Guest.Search;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BookFast.Web.Guest.Tests;

public class MyReservationsPageTests : BunitContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2030-01-01T10:00:00+00:00");

    private readonly FakeServiceHandler booking = new();
    private readonly FakeServiceHandler search = new();
    private readonly FakeTimeProvider time = new(Start);
    private readonly Guid accommodationId = Guid.NewGuid();
    private readonly Dictionary<Guid, (string Status, string CheckOut)> stored = [];
    private readonly Dictionary<Guid, DateTimeOffset> expiries = [];

    public MyReservationsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddComponentSession();
        Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => booking);
        Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
            .ConfigurePrimaryHttpMessageHandler(() => search);
        Services.AddScoped<AccommodationNames>();
        Services.AddSingleton<TimeProvider>(time);
        AddBunitPersistentComponentState();

        search.Responder = _ => SearchHttp.Found(SearchJson.Accommodation(id: accommodationId));
        booking.Responder = request => request.Method == HttpMethod.Get ? List() : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("Confirmed", "2030-03-04", true)]
    [InlineData("Confirmed", "2030-01-02", true)]
    [InlineData("Confirmed", "2030-01-01", false)]
    [InlineData("Confirmed", "2029-12-20", false)]
    [InlineData("Pending", "2030-03-04", false)]
    [InlineData("Cancelled", "2030-03-04", false)]
    [InlineData("Expired", "2030-03-04", false)]
    [InlineData("Completed", "2029-12-20", false)]
    public void Cancel_is_offered_only_for_a_Confirmed_Reservation_whose_Stay_has_not_ended(string status, string checkOut, bool offered)
    {
        var id = Add(status, checkOut);

        var page = RenderPage();

        Assert.NotNull(Card(page, id));
        Assert.Equal(offered ? 1 : 0, page.QueryAllByRole("button", "Cancel reservation").Count);
    }

    [Fact]
    public void Cancel_asks_for_confirmation_first_and_sends_nothing_until_it_is_given()
    {
        var id = Add("Confirmed", "2030-03-04");
        var page = RenderPage();

        page.Button("Cancel reservation").Click();

        Assert.Equal("Cancel this reservation?", page.Dialog().AccessibleName());
        Assert.DoesNotContain(booking.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal("Confirmed", StatusOf(Card(page, id)));
    }

    [Fact]
    public void Backing_out_of_the_dialog_keeps_the_Reservation_and_sends_nothing()
    {
        var id = Add("Confirmed", "2030-03-04");
        var page = RenderPage();
        page.Button("Cancel reservation").Click();

        page.Dialog().Button("Keep reservation").Click();

        Assert.Null(page.QueryDialog());
        Assert.DoesNotContain(booking.Requests, r => r.Method == HttpMethod.Post);
        Assert.Equal("Confirmed", StatusOf(Card(page, id)));
        Assert.NotNull(page.Button("Cancel reservation"));
    }

    [Fact]
    public void Confirming_cancels_the_Reservation_and_the_status_shows_Cancelled_without_the_Cancel_action()
    {
        var id = Add("Confirmed", "2030-03-04");
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post
            ? CancelsTo(id, "Cancelled")
            : List();
        page.Button("Cancel reservation").Click();

        page.Dialog().Button("Cancel reservation").Click();

        var post = booking.Requests.Single(r => r.Method == HttpMethod.Post);
        Assert.Equal($"/api/reservations/{id}/cancel", post.RequestUri!.AbsolutePath);
        Assert.Equal("Cancelled", StatusOf(Card(page, id)));
        Assert.Null(page.QueryButton("Cancel reservation"));
        Assert.Null(page.QueryDialog());
        Assert.Empty(page.Alerts());
    }

    [Fact]
    public void A_Reservation_that_can_no_longer_be_cancelled_reloads_and_shows_its_current_state_not_an_error()
    {
        var id = Add("Confirmed", "2030-03-04");
        var page = RenderPage();
        stored[id] = ("Cancelled", "2030-03-04");
        booking.Responder = request => request.Method == HttpMethod.Post
            ? BookingJson.Problem(HttpStatusCode.Conflict, BookingErrors.ReservationNotCancellable)
            : Get(request);
        page.Button("Cancel reservation").Click();

        page.Dialog().Button("Cancel reservation").Click();

        Assert.Equal("Cancelled", StatusOf(Card(page, id)));
        Assert.Null(page.QueryButton("Cancel reservation"));
        Assert.Empty(page.Alerts());
    }

    [Fact]
    public void Cancel_failing_because_Booking_is_down_says_so_and_keeps_the_Reservation_cancellable()
    {
        var id = Add("Confirmed", "2030-03-04");
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : List();
        page.Button("Cancel reservation").Click();

        page.Dialog().Button("Cancel reservation").Click();

        Assert.Contains("try again", page.Alert().TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Confirmed", StatusOf(Card(page, id)));
        Assert.NotNull(page.Button("Cancel reservation"));
    }

    [Fact]
    public void Cancelling_one_Reservation_leaves_the_others_alone()
    {
        var first = Add("Confirmed", "2030-03-04");
        var second = Add("Confirmed", "2030-05-04");
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? CancelsTo(second, "Cancelled") : List();

        Card(page, second).Button("Cancel reservation").Click();
        page.Dialog().Button("Cancel reservation").Click();

        Assert.Equal("Confirmed", StatusOf(Card(page, first)));
        Assert.Equal("Cancelled", StatusOf(Card(page, second)));
    }

    [Fact]
    public void A_Pending_Reservation_past_its_ExpiresAt_that_Booking_has_not_swept_yet_shows_as_Expired()
    {
        var id = Add("Pending", "2030-03-04", expiresAt: Start.AddMinutes(-1));

        var page = RenderPage();

        Assert.Equal("Expired", StatusOf(Card(page, id)));
    }

    [Fact]
    public void A_Guest_whose_session_has_ended_is_sent_to_sign_in_and_back_to_My_reservations()
    {
        booking.Responder = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);

        RenderPage();

        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains("/authentication/login?returnUrl=", uri);
        Assert.Contains(Uri.EscapeDataString(GuestRoutes.MyReservations), uri);
    }

    private Guid Add(string status, string checkOut, DateTimeOffset? expiresAt = null)
    {
        var id = Guid.NewGuid();
        stored[id] = (status, checkOut);
        expiries[id] = expiresAt ?? Start.AddDays(30);
        return id;
    }

    private HttpResponseMessage List() =>
        BookingJson.List([.. stored.Select(pair => Reservation(pair.Key, pair.Value.Status, pair.Value.CheckOut))]);

    private HttpResponseMessage Get(HttpRequestMessage request) =>
        Guid.TryParse(request.RequestUri!.Segments[^1], out var id)
            ? BookingJson.Json(HttpStatusCode.OK, Reservation(id, stored[id].Status, stored[id].CheckOut))
            : List();

    private HttpResponseMessage CancelsTo(Guid id, string status)
    {
        stored[id] = (status, stored[id].CheckOut);
        return BookingJson.Json(HttpStatusCode.OK, Reservation(id, status, stored[id].CheckOut));
    }

    private System.Text.Json.Nodes.JsonObject Reservation(Guid id, string status, string checkOut) =>
        BookingJson.Reservation(id: id, accommodationId: accommodationId, checkIn: "2029-12-01", checkOut: checkOut, status: status, expiresAt: expiries[id]);

    private IRenderedComponent<MyReservations> RenderPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(GuestRoutes.MyReservations);
        return Render<MyReservations>();
    }

    private static AngleSharp.Dom.IElement Card(IRenderedComponent<MyReservations> page, Guid id) =>
        page.QueryAllByRole("article").Single(card => card.Link("View").GetAttribute("href") == GuestRoutes.Reservation(id));

    private static string StatusOf(AngleSharp.Dom.IElement card) => card.DefinitionOf("Status").TextContent.Trim();
}
