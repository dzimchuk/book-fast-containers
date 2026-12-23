using BookFast.Web.Common.Authentication;
using Bunit;
using BookFast.Web.Provider.Booking;
using BookFast.Web.Provider.Components.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Provider.Tests;

public class ReservationsComponentTests : ProviderComponentTests
{
    private readonly FakeServiceHandler booking = new();

    public ReservationsComponentTests()
    {
        Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => booking);
        Services.AddHttpClient<CatalogueNamesClient>(client => client.BaseAddress = new Uri("http://property-management.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => PropertyManagement);
    }

    [Fact]
    public async Task Names_come_from_one_request_per_property_whatever_the_number_of_reservations()
    {
        var seaView = Guid.NewGuid();
        var loft = Guid.NewGuid();
        booking.RespondWithJson(ReservationsJson.List(
            ReservationsJson.Reservation(seaView, "2026-07-01", "2026-07-03"),
            ReservationsJson.Reservation(seaView, "2026-08-01", "2026-08-03"),
            ReservationsJson.Reservation(loft, "2026-09-01", "2026-09-03")));
        var miramar = Guid.NewGuid();
        var alfama = Guid.NewGuid();
        PropertyManagement.ServeCatalogue(
            new CataloguedProperty(miramar, "Miramar Suites", new CataloguedAccommodation(seaView, "Sea View Suite")),
            new CataloguedProperty(alfama, "Alfama Lofts", new CataloguedAccommodation(loft, "Courtyard Loft")));

        var page = Render<Reservations>();

        await page.WaitForAssertionAsync(() => Assert.NotNull(page.Row("Courtyard Loft")));
        Assert.Equal(3, page.Rows().Count);
        Assert.Equal(2, page.Rows().Count(row => row.VisibleText().Contains("Sea View Suite")));
        Assert.Single(booking.Requests);
        Assert.Equal(
            new[] { "/api/properties", $"/api/properties/{miramar}/accommodations", $"/api/properties/{alfama}/accommodations" }.Order(),
            PropertyManagement.Requests.Select(r => r.RequestUri!.AbsolutePath).Order());
    }
}
