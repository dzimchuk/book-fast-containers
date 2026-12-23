namespace BookFast.Web.Guest.Search;

public sealed class SearchResultPage
{
    public int? PageNumber { get; init; }

    public List<SearchResultItem> Records { get; init; } = [];
}

public sealed class SearchResultItem
{
    public Guid AccommodationId { get; init; }

    public string Name { get; init; } = "";

    public string? Description { get; init; }

    public string? PropertyName { get; init; }

    public string? PropertyDescription { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    public double? Latitude { get; init; }

    public double? Longitude { get; init; }

    public int? Bedrooms { get; init; }

    public string[] Images { get; init; } = [];

    public string[] Facilities { get; init; } = [];

    public Money? Price { get; init; }
}

public sealed record Money(decimal Amount, string Currency);
