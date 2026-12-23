namespace BookFast.Web.Provider.PropertyManagement;

public static class Facilities
{
    private static readonly (string Name, string Label)[] ForProperty =
    [
        ("WiFi", "WiFi"),
        ("AirConditioning", "Air conditioning"),
        ("Parking", "Parking"),
        ("Pool", "Pool"),
        ("Restaurant", "Restaurant"),
        ("Gym", "Gym"),
    ];

    public static IReadOnlyList<string> PropertyNames { get; } = [.. ForProperty.Select(f => f.Name)];

    private static readonly (string Name, string Label)[] ForAccommodation =
    [
        ("WiFi", "WiFi"),
        ("AirConditioning", "Air conditioning"),
        ("Refrigerator", "Refrigerator"),
        ("Kitchenette", "Kitchenette"),
    ];

    public static IReadOnlyList<string> AccommodationNames { get; } = [.. ForAccommodation.Select(f => f.Name)];

    public static string Label(string name) =>
        ForProperty.Concat(ForAccommodation).FirstOrDefault(f => f.Name == name).Label ?? name;
}
