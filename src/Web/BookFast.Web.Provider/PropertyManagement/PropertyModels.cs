namespace BookFast.Web.Provider.PropertyManagement;

public sealed class PropertyPage
{
    public int? PageNumber { get; set; }

    public int? TotalPages { get; set; }

    public int? TotalRecords { get; set; }

    public List<Property> Records { get; set; } = [];
}

public sealed class Property
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public Address Address { get; set; } = new();

    public Location? Location { get; set; }

    public string[] Images { get; set; } = [];

    public string[] Facilities { get; set; } = [];

    public bool IsActive { get; set; }
}

public sealed class Address
{
    public string Country { get; set; } = "";

    public string State { get; set; } = "";

    public string City { get; set; } = "";

    public string Street { get; set; } = "";

    public string ZipCode { get; set; } = "";
}

public sealed class Location
{
    public double? Latitude { get; set; }

    public double? Longitude { get; set; }
}

public sealed class PropertyInput
{
    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public Address Address { get; set; } = new();

    public Location? Location { get; set; }

    public string[] Images { get; set; } = [];

    public string[] Facilities { get; set; } = [];
}

public sealed class UploadToken
{
    public string Url { get; set; } = "";
}
