namespace BookFast.Web.Guest.Search;

internal static class Facilities
{
    private static readonly (string Name, string Label)[] All =
    [
        ("WiFi", "WiFi"),
        ("AirConditioning", "Air conditioning"),
        ("Parking", "Parking"),
        ("Pool", "Pool"),
        ("Restaurant", "Restaurant"),
        ("Gym", "Gym"),
        ("Refrigerator", "Refrigerator"),
        ("Kitchenette", "Kitchenette"),
    ];

    public static IReadOnlyList<string> Names { get; } = [.. All.Select(f => f.Name)];

    public static string Label(string name) =>
        All.FirstOrDefault(f => f.Name == name).Label ?? name;
}
