namespace BookFast.Web.Provider.Booking;

public sealed class ProviderReservation
{
    public Guid Id { get; set; }

    public Guid AccommodationId { get; set; }

    public DateOnly CheckIn { get; set; }

    public DateOnly CheckOut { get; set; }

    public int Units { get; set; }

    public Money Price { get; set; } = new();

    public string Status { get; set; } = "";
}

public sealed class Money
{
    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";
}
