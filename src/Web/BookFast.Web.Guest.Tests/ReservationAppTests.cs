using System.Net;
using System.Net.Http.Headers;

namespace BookFast.Web.Guest.Tests;

public class ReservationAppTests(GuestAppFactory factory) : IClassFixture<GuestAppFactory>
{
    [Fact]
    public async Task A_Guest_gets_their_Reservation_rendered_with_the_frozen_Price_and_a_countdown_and_Booking_is_called_with_their_token()
    {
        var id = Guid.NewGuid();
        factory.Booking.Responder = _ => BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: id, expiresAt: DateTimeOffset.UtcNow.AddMinutes(10)));

        var document = await factory.CreateSignedInClient("customer").GetDocumentAsync($"/reservations/{id}");

        Assert.Equal("$600", document.Region("Reservation summary").DefinitionOf("Price").TextContent.Trim());
        Assert.NotNull(document.GetByRole("timer", "Time left to pay"));
        Assert.NotNull(document.Button("Pay $600"));
        var request = factory.Booking.Requests.Last(r => r.RequestUri!.AbsolutePath.EndsWith(id.ToString()));
        Assert.Equal("http://booking.test/api/reservations/" + id, request.RequestUri!.ToString());
        Assert.Equal(new AuthenticationHeaderValue("Bearer", GuestAppFactory.AccessToken), request.Headers.Authorization);
    }

    [Fact]
    public async Task Another_Guests_Reservation_is_a_404_that_looks_like_it_does_not_exist()
    {
        factory.Booking.Responder = _ => BookingJson.Problem(HttpStatusCode.NotFound, "Reservations.ReservationNotFound");

        var response = await factory.CreateSignedInClient("customer").GetAsync($"/reservations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("couldn&#x27;t find", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Booking_failure_is_a_500_with_a_message()
    {
        factory.Booking.RespondWith(HttpStatusCode.InternalServerError);

        var response = await factory.CreateSignedInClient("customer").GetAsync($"/reservations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("temporarily unavailable", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_anonymous_visitor_is_sent_to_sign_in_and_Booking_is_not_called()
    {
        var before = factory.Booking.Requests.Count;

        var response = await factory.CreateAnonymousClient().GetAsync($"/reservations/{Guid.NewGuid()}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(before, factory.Booking.Requests.Count);
    }

    [Fact]
    public async Task No_access_or_refresh_token_reaches_the_browser_with_the_Reservation_page()
    {
        var id = Guid.NewGuid();
        factory.Booking.Responder = _ => BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: id));

        var response = await factory.CreateSignedInClient("customer").GetAsync($"/reservations/{id}", TestContext.Current.CancellationToken);
        var everything = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
            + string.Join('\n', response.Headers.Select(h => $"{h.Key}: {string.Join(',', h.Value)}"));

        Assert.DoesNotContain(GuestAppFactory.AccessToken, everything);
        Assert.DoesNotContain(GuestAppFactory.RefreshToken, everything);
    }
}
