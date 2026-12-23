using System.Text.Json;
using BookFast.Web.Common.Http;
using BookFast.Web.Guest.Search;

namespace BookFast.Web.Guest.Booking;

public sealed class GuestReservation
{
    public Guid Id { get; init; }

    public Guid AccommodationId { get; init; }

    public DateOnly CheckIn { get; init; }

    public DateOnly CheckOut { get; init; }

    public int Units { get; init; }

    /// <summary>The nightly Rate frozen when the Reservation was made.</summary>
    public Money Rate { get; init; } = new(0, "");

    /// <summary>The total the Guest is charged, frozen at creation.</summary>
    public Money Price { get; init; } = new(0, "");

    /// <summary>One of <see cref="ReservationStatus"/>.</summary>
    public string Status { get; init; } = "";

    /// <summary>When an unpaid Hold ends: an absolute time, so a countdown never depends on how long a page has been open.</summary>
    public DateTimeOffset ExpiresAt { get; init; }

    public int Nights => CheckOut.DayNumber - CheckIn.DayNumber;

    /// <summary>The status to show: a Pending Reservation past <see cref="ExpiresAt"/> is Expired already, even if Booking hasn't released it yet.</summary>
    public string StatusAt(DateTimeOffset now) => Status == ReservationStatus.Pending && now >= ExpiresAt ? ReservationStatus.Expired : Status;

    /// <summary>Only a Confirmed Reservation whose Stay hasn't ended can be cancelled (Booking reports a Stay that has ended as Completed).</summary>
    public bool CanBeCancelled(DateOnly today) => Status == ReservationStatus.Confirmed && CheckOut > today;
}

public static class ReservationStatus
{
    public const string Pending = "Pending";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
    public const string Expired = "Expired";
    public const string Completed = "Completed";
}

public enum PaymentOutcome
{
    Settle,
    Decline,
}

public static class BookingErrors
{
    public const string InsufficientAvailability = "Reservations.InsufficientAvailability";
    public const string AccommodationNotBookable = "Reservations.AccommodationNotBookable";
    public const string ReservationNotFound = "Reservations.ReservationNotFound";
    public const string ReservationNotPending = "Reservations.ReservationNotPending";
    public const string PaymentAlreadyInProgress = "Reservations.PaymentAlreadyInProgress";
    public const string ReservationNotCancellable = "Reservations.ReservationNotCancellable";
}

public sealed record BookingProblem : HttpError
{
    public BookingProblem(int status, string code, string? detail) : base(code, detail ?? "Booking rejected the request.", status) => Detail = detail;

    public string? Detail { get; }

    public static async Task<BookingProblem> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;

        try
        {
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            var root = body.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new BookingProblem(status, "Unknown", null);
            }

            return new BookingProblem(
                status,
                root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString()! : "Unknown",
                root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String ? detail.GetString() : null);
        }
        catch (JsonException)
        {
            return new BookingProblem(status, "Unknown", null);
        }
    }
}
