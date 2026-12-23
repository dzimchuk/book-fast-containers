namespace BookFast.Web.Provider;

internal static class ProviderRoutes
{
    public const string Home = "/";
    public const string Properties = "/properties";
    public const string Reservations = "/reservations";

    public static string Property(Guid id) => $"{Properties}/{id}";
}
