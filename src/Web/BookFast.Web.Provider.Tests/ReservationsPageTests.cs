using System.Net;
using System.Text.Json;
using AngleSharp.Dom;

namespace BookFast.Web.Provider.Tests;

public class ReservationsPageTests(ProviderAppFactory factory) : IClassFixture<ProviderAppFactory>
{
    private static readonly Guid MiramarId = Guid.Parse("a1000000-0000-4000-8000-000000000001");
    private static readonly Guid AlfamaId = Guid.Parse("a1000000-0000-4000-8000-000000000002");
    private static readonly Guid SeaViewId = Guid.Parse("b2000000-0000-4000-8000-000000000001");
    private static readonly Guid LoftId = Guid.Parse("b2000000-0000-4000-8000-000000000002");
    private static readonly Guid GoneId = Guid.Parse("b2000000-0000-4000-8000-0000000000ff");

    private static readonly CataloguedProperty[] Catalogue =
    [
        new(MiramarId, "Miramar Suites", new CataloguedAccommodation(SeaViewId, "Sea View Suite")),
        new(AlfamaId, "Alfama Lofts", new CataloguedAccommodation(LoftId, "Courtyard Loft")),
    ];

    private async Task<IDocument> OpenReservationsAsync(string role = "tenant_admin")
    {
        var response = await factory.CreateSignedInClient(role).GetAsync("/reservations", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadDocumentAsync();
    }

    [Theory]
    [InlineData("tenant_admin")]
    [InlineData("tenant_user")]
    public async Task A_tenant_user_sees_each_reservation_with_its_names_stay_units_price_and_status(string role)
    {
        factory.Booking.RespondWithJson(ReservationsJson.List(
            ReservationsJson.Reservation(SeaViewId, "2026-07-01", "2026-07-03", units: 2, price: "480.00", status: "Confirmed"),
            ReservationsJson.Reservation(LoftId, "2026-06-10", "2026-06-11", price: "95.50", status: "Pending")));
        factory.PropertyManagement.ServeCatalogue(Catalogue);

        var page = await OpenReservationsAsync(role);

        var rows = Rows(page);
        Assert.Equal(2, rows.Length);
        Assert.Contains("Sea View Suite", rows[0]);
        Assert.Contains("Miramar Suites", rows[0]);
        Assert.Contains("1 Jul 2026", rows[0]);
        Assert.Contains("3 Jul 2026", rows[0]);
        Assert.Contains("€480", rows[0]);
        Assert.Contains("Confirmed", rows[0]);
        Assert.Contains("Courtyard Loft", rows[1]);
        Assert.Contains("Alfama Lofts", rows[1]);
        Assert.Contains("10 Jun 2026", rows[1]);
        Assert.Contains("€95.50", rows[1]);
        Assert.Contains("Pending", rows[1]);
        Assert.Equal("2", page.Rows()[0].Cell("Units").VisibleText());
    }

    [Fact]
    public async Task The_providers_access_token_goes_to_Booking_and_only_the_returned_reservations_are_shown()
    {
        factory.Booking.RespondWithJson(ReservationsJson.List(ReservationsJson.Reservation(SeaViewId, "2026-07-01", "2026-07-03")));
        factory.PropertyManagement.ServeCatalogue(Catalogue);

        var page = await OpenReservationsAsync();

        var request = factory.Booking.LastRequest;
        Assert.Equal("http://booking.test/api/reservations/provider", request.RequestUri!.ToString());
        Assert.Equal($"Bearer {ProviderAppFactory.AccessToken}", request.Headers.Authorization!.ToString());
        Assert.Single(Rows(page));
    }

    [Fact]
    public async Task A_reservation_whose_accommodation_is_gone_says_so_and_keeps_its_other_details()
    {
        factory.Booking.RespondWithJson(ReservationsJson.List(
            ReservationsJson.Reservation(GoneId, "2026-08-14", "2026-08-16", units: 3, price: "900.00", status: "Completed"),
            ReservationsJson.Reservation(SeaViewId, "2026-07-01", "2026-07-03")));
        factory.PropertyManagement.ServeCatalogue(Catalogue);

        var page = await OpenReservationsAsync();

        var rows = Rows(page);
        Assert.Contains("accommodation no longer listed", rows[0]);
        Assert.Contains("14 Aug 2026", rows[0]);
        Assert.Contains("16 Aug 2026", rows[0]);
        Assert.Contains("€900", rows[0]);
        Assert.Contains("Completed", rows[0]);
        Assert.DoesNotContain("no longer listed", rows[1]);
        Assert.Contains("Sea View Suite", rows[1]);
    }

    [Fact]
    public async Task The_page_is_read_only_and_shows_no_guest_identity()
    {
        var guestId = "7b2c1f0e-guest-0000-0000-000000000042";
        factory.Booking.RespondWithJson(JsonSerializer.Serialize(new[]
        {
            new
            {
                id = Guid.NewGuid(), accommodationId = SeaViewId, userId = guestId, checkIn = "2026-07-01", checkOut = "2026-07-03",
                units = 1, rate = new { amount = "120", currency = "EUR" }, price = new { amount = "240", currency = "EUR" },
                status = "Confirmed", expiresAt = "2026-07-01T10:15:00+00:00",
            },
        }));
        factory.PropertyManagement.ServeCatalogue(Catalogue);

        var page = await OpenReservationsAsync();

        var main = page.GetByRole("main");
        foreach (var control in new[] { "button", "link", "textbox", "searchbox", "checkbox", "radio", "combobox", "listbox", "spinbutton" })
        {
            Assert.Empty(main.QueryAllByRole(control));
        }
        Assert.Single(main.Rows());
        Assert.DoesNotContain(guestId, page.Body!.InnerHtml);
        Assert.DoesNotContain("Guest", main.GetByRole("table").VisibleText());
    }

    [Fact]
    public async Task Reservations_are_not_looked_up_in_PropertyManagement_when_there_are_none()
    {
        factory.Booking.RespondWithJson(ReservationsJson.List());
        var before = factory.PropertyManagement.Requests.Count;

        var page = await OpenReservationsAsync();

        Assert.NotNull(page.Heading("No reservations yet"));
        Assert.Equal(before, factory.PropertyManagement.Requests.Count);
    }

    [Fact]
    public async Task When_names_cannot_be_loaded_the_reservations_are_still_shown()
    {
        factory.Booking.RespondWithJson(ReservationsJson.List(ReservationsJson.Reservation(SeaViewId, "2026-07-01", "2026-07-03")));
        factory.PropertyManagement.RespondWith(HttpStatusCode.InternalServerError);

        var page = await OpenReservationsAsync();

        var rows = Rows(page);
        Assert.Single(rows);
        Assert.Contains("1 Jul 2026", rows[0]);
        Assert.DoesNotContain("no longer listed", rows[0]);
        Assert.NotNull(page.GetByText("names aren't available", exact: false));
    }

    [Fact]
    public async Task An_unreachable_Booking_shows_a_friendly_message_instead_of_an_error_page()
    {
        factory.Booking.RespondWith(HttpStatusCode.InternalServerError);

        using var client = factory.CreateSignedInClient("tenant_admin");
        using var response = await client.GetAsync("/reservations", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var page = await response.ReadDocumentAsync();

        Assert.NotNull(page.GetByText("Reservations aren't available right now", exact: false));
    }

    [Fact]
    public async Task The_navigation_links_to_reservations()
    {
        factory.Booking.RespondWithJson(ReservationsJson.List());

        var page = await OpenReservationsAsync();

        Assert.Equal("/reservations", page.Region("Main").Link("Reservations").GetAttribute("href"));
    }

    [Fact]
    public async Task Anonymous_visitors_are_sent_to_sign_in()
    {
        var response = await factory.CreateAnonymousClient().GetAsync("/reservations", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static string[] Rows(IDocument page) =>
        page.Rows().Select(row => row.VisibleText()).ToArray();
}
