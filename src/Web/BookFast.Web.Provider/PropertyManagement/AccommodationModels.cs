namespace BookFast.Web.Provider.PropertyManagement;

public sealed class AccommodationPage
{
    public int? PageNumber { get; set; }

    public int? TotalPages { get; set; }

    public int? TotalRecords { get; set; }

    public List<Accommodation> Records { get; set; } = [];
}

public sealed class Accommodation
{
    public Guid Id { get; set; }

    public Guid PropertyId { get; set; }

    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public int? Bedrooms { get; set; }

    public string[] Images { get; set; } = [];

    public int Quantity { get; set; }

    public PriceRange? PriceRange { get; set; }

    public string[] Facilities { get; set; } = [];

    public bool IsActive { get; set; }
}

public sealed class PriceRange
{
    public Money? MinPrice { get; set; }

    public Money? MaxPrice { get; set; }
}

public sealed record Money
{
    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";
}

public sealed class AccommodationInput
{
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public int? Bedrooms { get; set; }

    public string[] Images { get; set; } = [];

    public int Quantity { get; set; }

    public PriceRange? PriceRange { get; set; }

    public string[] Facilities { get; set; } = [];
}
