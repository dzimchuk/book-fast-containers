using BookFast.Web.Provider.PropertyManagement;

namespace BookFast.Web.Provider.Components.Properties;

/// <summary>
/// The Property form's edit model. It is kept in persistent component state, so an open form with unsaved input
/// survives a paused circuit; that is why it is a plain serialisable class.
/// </summary>
public sealed class PropertyDraft
{
    /// <summary>Null while creating a new Property.</summary>
    public Guid? Id { get; set; }

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public string Country { get; set; } = "";

    public string State { get; set; } = "";

    public string City { get; set; } = "";

    public string Street { get; set; } = "";

    public string ZipCode { get; set; } = "";

    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    public List<string> Facilities { get; set; } = [];

    /// <summary>The photo gallery saves changes to these straight away (not with the form); an update replaces them, so the form's save carries them along.</summary>
    public string[] Images { get; set; } = [];

    public static PropertyDraft From(Property property) => new()
    {
        Id = property.Id,
        Name = property.Name,
        Description = property.Description ?? "",
        Country = property.Address.Country,
        State = property.Address.State,
        City = property.Address.City,
        Street = property.Address.Street,
        ZipCode = property.Address.ZipCode,
        Latitude = property.Location?.Latitude,
        Longitude = property.Location?.Longitude,
        Facilities = [.. property.Facilities],
        Images = property.Images,
    };

    public PropertyInput ToInput() => new()
    {
        Name = Name.Trim(),
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        Address = new Address
        {
            Country = Country.Trim(),
            State = State.Trim(),
            City = City.Trim(),
            Street = Street.Trim(),
            ZipCode = ZipCode.Trim(),
        },
        Location = Latitude is null && Longitude is null ? null : new Location { Latitude = Latitude, Longitude = Longitude },
        Images = Images,
        Facilities = [.. Facilities],
    };

    public void SetFacility(string name, bool on)
    {
        Facilities.Remove(name);
        if (on)
        {
            Facilities.Add(name);
        }
    }
}
