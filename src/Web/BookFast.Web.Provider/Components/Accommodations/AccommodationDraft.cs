using BookFast.Web.Provider.PropertyManagement;

namespace BookFast.Web.Provider.Components.Accommodations;

/// <summary>
/// The Accommodation form's edit model. It is kept in persistent component state, so an open form with unsaved input
/// survives a paused circuit; that is why it is a plain serialisable class.
/// </summary>
public sealed class AccommodationDraft
{
    public const string DefaultCurrency = "EUR";

    /// <summary>Null while creating a new Accommodation.</summary>
    public Guid? Id { get; set; }

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public int? Bedrooms { get; set; }

    public int? Quantity { get; set; } = 1;

    public decimal? MinPrice { get; set; }

    public decimal? MaxPrice { get; set; }

    /// <summary>One currency for both bounds: PropertyManagement requires them to match.</summary>
    public string Currency { get; set; } = DefaultCurrency;

    public List<string> Facilities { get; set; } = [];

    /// <summary>The photo gallery saves changes to these straight away (not with the form); an update replaces them, so the form's save carries them along.</summary>
    public string[] Images { get; set; } = [];

    public static AccommodationDraft From(Accommodation accommodation) => new()
    {
        Id = accommodation.Id,
        Name = accommodation.Name,
        Description = accommodation.Description ?? "",
        Bedrooms = accommodation.Bedrooms,
        Quantity = accommodation.Quantity,
        MinPrice = accommodation.PriceRange?.MinPrice?.Amount,
        MaxPrice = accommodation.PriceRange?.MaxPrice?.Amount,
        Currency = accommodation.PriceRange?.MinPrice?.Currency ?? accommodation.PriceRange?.MaxPrice?.Currency ?? DefaultCurrency,
        Facilities = [.. accommodation.Facilities],
        Images = accommodation.Images,
    };

    public AccommodationInput ToInput()
    {
        var currency = Currency.Trim().ToUpperInvariant();

        return new AccommodationInput
        {
            Name = Name.Trim(),
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Bedrooms = Bedrooms,
            Quantity = Quantity ?? 0,
            PriceRange = MinPrice is null && MaxPrice is null
                ? null
                : new PriceRange
                {
                    MinPrice = MinPrice is { } min ? new Money { Amount = min, Currency = currency } : null,
                    MaxPrice = MaxPrice is { } max ? new Money { Amount = max, Currency = currency } : null,
                },
            Images = Images,
            Facilities = [.. Facilities],
        };
    }

    public void SetFacility(string name, bool on)
    {
        Facilities.Remove(name);
        if (on)
        {
            Facilities.Add(name);
        }
    }
}
