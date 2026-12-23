using BookFast.Common.SeedWork;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.Booking;

public sealed class ReservationListing
{
    public List<ReservationRow> Rows { get; set; } = [];

    public bool NamesUnavailable { get; set; }

    public static async Task<Result<ReservationListing>> LoadAsync(
        BookingClient booking,
        CatalogueNamesClient catalogue,
        CancellationToken cancellationToken = default)
    {
        var reservations = await booking.ListReservationsAsync(cancellationToken);
        if (reservations.IsFailure)
        {
            return reservations.Error;
        }

        if (reservations.Value.Count == 0)
        {
            return new ReservationListing();
        }

        IReadOnlyDictionary<Guid, AccommodationName> names = new Dictionary<Guid, AccommodationName>();
        var namesUnavailable = false;
        var found = await catalogue.ListAccommodationNamesAsync(cancellationToken);
        if (found.IsFailure)
        {
            if (found.Error.RequiresSignIn())
            {
                return found.Error;
            }

            namesUnavailable = true;
        }
        else
        {
            names = found.Value;
        }

        return new ReservationListing
        {
            NamesUnavailable = namesUnavailable,
            Rows = reservations.Value.Select(reservation => names.TryGetValue(reservation.AccommodationId, out var name)
                ? new ReservationRow { Reservation = reservation, AccommodationName = name.Accommodation, PropertyName = name.Property }
                : new ReservationRow { Reservation = reservation }).ToList(),
        };
    }
}

public sealed class ReservationRow
{
    public ProviderReservation Reservation { get; set; } = new();

    public string? AccommodationName { get; set; }

    public string? PropertyName { get; set; }

    public bool IsListed => AccommodationName is not null;
}
